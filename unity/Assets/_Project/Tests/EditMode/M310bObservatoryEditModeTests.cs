using System;
using System.Collections.Generic;
using System.IO;
using ContextIsles.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Tests.EditMode
{
    /// <summary>
    /// M3.10b Stage 1 ("Whale-Tide Observatory") EditMode geometry, ramp clearance, and public-asset isolation checks.
    /// </summary>
    [TestFixture]
    public sealed class M310bObservatoryEditModeTests
    {
        private const string M310bModelsFolder = "Assets/AssetsFree/Models/M310b";
        private const string QuaterniusFolder = "Assets/AssetsFree/ThirdParty/Quaternius";

        // Ramp_CampToMeadow: center x=9, width 5.6 (x=6.2..11.8), z=-23 (y=8.0) -> z=-7 (y=0.0).
        private const float RampStartZ = -23.0f;
        private const float RampEndZ = -7.0f;
        private const float RampStartY = 8.0f;
        private const float RampEndY = 0.0f;
        private const float GateArchExemptMaxZ = -22.5f;

        [Test]
        public void MainIslandAndObservatoryAssets_HaveZeroAssetsRestrictedDependencies()
        {
            AssertNoRestrictedDependencies(M2MainIslandSetupTool.MainIslandScenePath);
            AssertNoRestrictedDependencies(M39StylizedAssetBinder.VisualLibraryAssetPath);

            AssertFolderAssetsFreeOfRestrictedDeps(M310bModelsFolder, requireNonEmpty: true);
            AssertFolderAssetsFreeOfRestrictedDeps(QuaterniusFolder, requireNonEmpty: false);
        }

        [Test]
        public void RampCampToMeadow_WalkableClearanceCorridor_HasNoObstructingPropsOrTreeCanopies()
        {
            Scene scene = EditorSceneManager.OpenScene(M2MainIslandSetupTool.MainIslandScenePath, OpenSceneMode.Single);
            Assert.That(scene.IsValid() && scene.isLoaded, Is.True);

            var violations = new List<string>();
            GameObject[] roots = scene.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                Renderer[] renderers = roots[r].GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer rend = renderers[i];
                    if (rend == null || !rend.enabled || !rend.gameObject.activeInHierarchy) continue;
                    if (IsExemptFromRampCorridor(rend.transform)) continue;

                    // Quick AABB reject against full ramp envelope (x in [6.0, 12.0], z in [-22.5, -7.0], y in [0.15, 11.2]).
                    Bounds wb = rend.bounds;
                    if (wb.max.x < 6.0f || wb.min.x > 12.0f) continue;
                    if (wb.max.z < GateArchExemptMaxZ || wb.min.z > RampEndZ) continue;
                    if (wb.max.y < 0.15f || wb.min.y > RampStartY + 3.2f) continue;

                    if (IntersectsRampClearance(rend, out Vector3 hitPoint, out float rampY))
                    {
                        violations.Add(
                            $"{GetHierarchyPath(rend.transform)} at {hitPoint:F2} (rampY={rampY:F2}, bounds={wb.min:F2}..{wb.max:F2})");
                    }
                }
            }

            Assert.That(violations, Is.Empty,
                "Found prop/tree renderer(s) obstructing Ramp_CampToMeadow walkable clearance corridor:\n- "
                + string.Join("\n- ", violations));
        }

        private static bool IntersectsRampClearance(Renderer rend, out Vector3 hitPoint, out float hitRampY)
        {
            hitPoint = Vector3.zero;
            hitRampY = 0f;
            bool isRoadCurbLike = IsLowRoadCurbHierarchy(rend.transform);

            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Mesh mesh = mf.sharedMesh;
                Transform tr = rend.transform;
                if (mesh.isReadable)
                {
                    Vector3[] verts = mesh.vertices;
                    int stride = Mathf.Max(1, verts.Length / 256);
                    for (int i = 0; i < verts.Length; i += stride)
                    {
                        Vector3 wp = tr.TransformPoint(verts[i]);
                        if (IsPointInsideClearance(wp, isRoadCurbLike, out float ry))
                        {
                            hitPoint = wp;
                            hitRampY = ry;
                            return true;
                        }
                    }

                    return false;
                }

                // Non-readable mesh fallback: sample transformed oriented bounding box (8 corners + edge/face samples)
                // so sloped curbs/flagstones follow the ramp cleanly without giant vertical AABB false positives.
                Bounds lb = mesh.bounds;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                for (int ix = -1; ix <= 1; ix++)
                {
                    for (int iy = -1; iy <= 1; iy++)
                    {
                        for (int iz = -1; iz <= 1; iz++)
                        {
                            Vector3 lp = c + new Vector3(ix * e.x, iy * e.y, iz * e.z);
                            Vector3 wp = tr.TransformPoint(lp);
                            if (IsPointInsideClearance(wp, isRoadCurbLike, out float ry))
                            {
                                hitPoint = wp;
                                hitRampY = ry;
                                return true;
                            }
                        }
                    }
                }

                return false;
            }

            // Non-MeshRenderer fallback: sample Z slices along the ramp slope against world bounds.
            Bounds wb = rend.bounds;
            float zMin = Mathf.Max(GateArchExemptMaxZ + 0.05f, wb.min.z);
            float zMax = Mathf.Min(RampEndZ, wb.max.z);
            float laneMinX = isRoadCurbLike ? 6.4f : 6.0f;
            float laneMaxX = isRoadCurbLike ? 11.6f : 12.0f;
            if (wb.max.x < laneMinX || wb.min.x > laneMaxX) return false;

            for (float z = zMin; z <= zMax; z += 0.4f)
            {
                float ry = ComputeRampSurfaceY(z);
                float minY = ry + 0.15f;
                float maxY = ry + 3.2f;
                if (wb.max.y > minY && wb.min.y < maxY)
                {
                    hitPoint = new Vector3(Mathf.Clamp(wb.center.x, laneMinX, laneMaxX), Mathf.Clamp(wb.center.y, minY, maxY), z);
                    hitRampY = ry;
                    return true;
                }
            }

            return false;
        }

        private static bool IsPointInsideClearance(Vector3 wp, bool isRoadCurbLike, out float rampY)
        {
            rampY = 0f;
            if (wp.z <= GateArchExemptMaxZ || wp.z > RampEndZ) return false;
            if (wp.x < 6.0f || wp.x > 12.0f) return false;

            rampY = ComputeRampSurfaceY(wp.z);
            if (wp.y <= rampY + 0.15f || wp.y >= rampY + 3.2f) return false;

            // Low road curbs hugging x in [6.0..6.4] or [11.6..12.0] outside the inner walkable lane are allowed.
            bool inInnerWalkableLane = wp.x >= 6.4f && wp.x <= 11.6f;
            if (!inInnerWalkableLane && isRoadCurbLike && wp.y <= rampY + 0.90f)
            {
                return false;
            }

            return true;
        }

        private static float ComputeRampSurfaceY(float z)
            => Mathf.Lerp(RampStartY, RampEndY, Mathf.InverseLerp(RampStartZ, RampEndZ, z));

        private static bool IsExemptFromRampCorridor(Transform tr)
        {
            Transform cur = tr;
            while (cur != null)
            {
                string n = cur.name;
                if (string.Equals(n, "Ramp_CampToMeadow", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n, "PlayerRoot", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(n, "CampPartnerNpc", StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith("Resident_", StringComparison.OrdinalIgnoreCase)
                    || n.IndexOf("SkyDome", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("SkyMote", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Cloud", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                cur = cur.parent;
            }

            return false;
        }

        private static bool IsLowRoadCurbHierarchy(Transform tr)
        {
            Transform cur = tr;
            while (cur != null)
            {
                string n = cur.name;
                if (n.IndexOf("Curb", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Retaining", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Balustrade", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Parapet", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Buttress", StringComparison.OrdinalIgnoreCase) >= 0
                    || n.IndexOf("Rail", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                cur = cur.parent;
            }

            return false;
        }

        private static void AssertFolderAssetsFreeOfRestrictedDeps(string folderAssetPath, bool requireNonEmpty)
        {
            if (!AssetDatabase.IsValidFolder(folderAssetPath))
            {
                if (requireNonEmpty)
                {
                    Assert.Fail($"Expected public asset folder '{folderAssetPath}' to exist.");
                }
                return;
            }

            string[] guids = AssetDatabase.FindAssets(string.Empty, new[] { folderAssetPath });
            int checkedCount = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(p) || AssetDatabase.IsValidFolder(p)) continue;
                AssertNoRestrictedDependencies(p);
                checkedCount++;
            }

            if (requireNonEmpty)
            {
                Assert.That(checkedCount, Is.GreaterThan(0), $"Expected curated public assets inside '{folderAssetPath}'.");
            }
        }

        private static void AssertNoRestrictedDependencies(string assetPath)
        {
            string[] deps = AssetDatabase.GetDependencies(assetPath, true);
            for (int i = 0; i < deps.Length; i++)
            {
                Assert.That(
                    deps[i].IndexOf("AssetsRestricted", StringComparison.OrdinalIgnoreCase),
                    Is.LessThan(0),
                    $"Public asset '{assetPath}' illegally depends on restricted asset '{deps[i]}'.");
            }
        }

        private static string GetHierarchyPath(Transform tr)
        {
            string path = tr.name;
            Transform p = tr.parent;
            while (p != null)
            {
                path = p.name + "/" + path;
                p = p.parent;
            }

            return path;
        }
    }
}
