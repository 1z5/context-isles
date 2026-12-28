using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Mesh-vertex vertical span and bounds helpers used for exact VRM/placeholder height normalization
    /// and ground contact without inflated SkinnedMeshRenderer AABB padding.
    /// </summary>
    public static class CharacterVisualMetrics
    {
        public static void NormalizeInstanceToHeight(GameObject instance, float targetHeightMeters)
        {
            if (instance == null || targetHeightMeters <= 0.05f)
            {
                return;
            }

            float minY;
            float maxY;
            if (!TryMeasureExactMeshVerticalSpan(instance, out minY, out maxY))
            {
                if (!TryMeasureBounds(instance, out Bounds fallbackBounds))
                {
                    return;
                }

                minY = fallbackBounds.min.y;
                maxY = fallbackBounds.max.y;
            }

            float rootY = instance.transform.position.y;
            float rawSoleOffset = minY - rootY;
            float currentHeight = maxY - minY;
            float ratio = 1f;
            if (currentHeight > 0.05f)
            {
                ratio = targetHeightMeters / currentHeight;
                if (Mathf.Abs(ratio - 1f) > 0.005f)
                {
                    instance.transform.localScale *= ratio;
                }
                else
                {
                    ratio = 1f;
                }
            }

            instance.transform.localPosition += new Vector3(0f, -rawSoleOffset * ratio, 0f);
        }

        public static bool TryMeasureExactMeshVerticalSpan(GameObject root, out float minY, out float maxY)
        {
            minY = float.PositiveInfinity;
            maxY = float.NegativeInfinity;
            bool foundVertex = false;

            if (root == null)
            {
                return false;
            }

            SkinnedMeshRenderer[] skinnedRenderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            if (skinnedRenderers != null && skinnedRenderers.Length > 0)
            {
                Mesh baked = new Mesh();
                try
                {
                    for (int i = 0; i < skinnedRenderers.Length; i++)
                    {
                        SkinnedMeshRenderer smr = skinnedRenderers[i];
                        if (smr == null || !smr.enabled || smr.sharedMesh == null)
                        {
                            continue;
                        }

                        baked.Clear();
                        // Bake unscaled local-space skinned vertices (useScale: true) and transform via localToWorldMatrix
                        // so ancestor height-normalization scale (e.g. 1.0m -> 1.65m) is applied exactly once.
                        smr.BakeMesh(baked, true);
                        Vector3[] vertices = baked.vertices;
                        if (vertices == null || vertices.Length == 0)
                        {
                            continue;
                        }

                        Matrix4x4 l2w = smr.transform.localToWorldMatrix;
                        for (int v = 0; v < vertices.Length; v++)
                        {
                            Vector3 p = vertices[v];
                            float y = l2w.m10 * p.x + l2w.m11 * p.y + l2w.m12 * p.z + l2w.m13;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }

                        foundVertex = true;
                    }
                }
                finally
                {
                    if (Application.isPlaying)
                    {
                        Object.Destroy(baked);
                    }
                    else
                    {
                        Object.DestroyImmediate(baked);
                    }
                }
            }

            MeshFilter[] meshFilters = root.GetComponentsInChildren<MeshFilter>(false);
            if (meshFilters != null && meshFilters.Length > 0)
            {
                for (int i = 0; i < meshFilters.Length; i++)
                {
                    MeshFilter mf = meshFilters[i];
                    if (mf == null || mf.sharedMesh == null)
                    {
                        continue;
                    }

                    MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled)
                    {
                        continue;
                    }

                    Vector3[] vertices = mf.sharedMesh.vertices;
                    if (vertices == null || vertices.Length == 0)
                    {
                        continue;
                    }

                    Transform tr = mf.transform;
                    for (int v = 0; v < vertices.Length; v++)
                    {
                        float y = tr.TransformPoint(vertices[v]).y;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }

                    foundVertex = true;
                }
            }

            return foundVertex && maxY > minY;
        }

        public static bool TryMeasureBounds(GameObject root, out Bounds bounds)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                bounds = default;
                return false;
            }

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            return true;
        }
    }
}
