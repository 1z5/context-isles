using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Configures local rigged community FBX character models (strictly inside gitignored AssetsRestricted/)
    /// as Unity Humanoid Avatars and builds face-safe URP 17 lilToon Prefab Variants.
    /// </summary>
    public static class LocalCommunityFbxSetupTool
    {
        public const string LocalClaudeCommunityFbxPath =
            "Assets/AssetsRestricted/CommunityNC/ClaudeOfficial/ClaudeOfficial_CCBY.fbx";
        public const string ClaudeOfficialLilToonVariantPath =
            LocalVrmLilToonMigrationTool.VariantsRootDir + "/ClaudeOfficial_LilToon.prefab";

        [MenuItem("ContextIsles/M3/Import & Migrate Local Community FBX Characters")]
        public static void ImportAndMigrateCommunityFbxMenu()
        {
            AssetDatabase.Refresh();
            LocalVrmLilToonMigrationTool.MigrateLocalVrmsToLilToon();
        }

        public static GameObject ConfigureAndBuildVariant(
            string charKey,
            string fbxPath,
            string variantPath,
            Shader lilOpaque)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
                importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            }

            if (importer == null)
            {
                Debug.LogError($"[ContextIsles M3] ModelImporter unavailable for '{fbxPath}'.");
                return null;
            }

            bool needsReimport = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                needsReimport = true;
            }

            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                needsReimport = true;
            }

            if (importer.importAnimation)
            {
                importer.importAnimation = false;
                needsReimport = true;
            }

            if (!importer.isReadable)
            {
                importer.isReadable = true;
                needsReimport = true;
            }

            if (!importer.importBlendShapes)
            {
                importer.importBlendShapes = true;
                needsReimport = true;
            }

            if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                needsReimport = true;
            }

            if (needsReimport)
            {
                importer.SaveAndReimport();
            }

            string fbxDir = Path.GetDirectoryName(fbxPath)?.Replace('\\', '/');
            string texExtractDir = $"{fbxDir}/Textures";
            Texture2D siblingAlbedo = FindSiblingAlbedoTexture(fbxDir);
            if (siblingAlbedo == null)
            {
                EnsureFolder(texExtractDir);
                importer.ExtractTextures(texExtractDir);
                AssetDatabase.Refresh();
                siblingAlbedo = FindSiblingAlbedoTexture(fbxDir) ?? FindSiblingAlbedoTexture(texExtractDir);
            }

            // Ensure crisp 4K anime albedo texture import settings (sRGB, maxSize 4096, trilinear).
            if (siblingAlbedo != null)
            {
                string texPath = AssetDatabase.GetAssetPath(siblingAlbedo);
                if (AssetImporter.GetAtPath(texPath) is TextureImporter texImp)
                {
                    bool texDirty = false;
                    if (texImp.maxTextureSize < 4096) { texImp.maxTextureSize = 4096; texDirty = true; }
                    if (!texImp.sRGBTexture) { texImp.sRGBTexture = true; texDirty = true; }
                    if (texImp.filterMode != FilterMode.Trilinear) { texImp.filterMode = FilterMode.Trilinear; texDirty = true; }
                    if (texDirty) texImp.SaveAndReimport();
                }
            }

            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (sourcePrefab == null)
            {
                Debug.LogError($"[ContextIsles M3] Failed to load FBX prefab at '{fbxPath}'.");
                return null;
            }

            Animator srcAnimator = sourcePrefab.GetComponentInChildren<Animator>(true);
            if (srcAnimator == null || !srcAnimator.isHuman)
            {
                Debug.LogError($"[ContextIsles M3] Imported FBX '{fbxPath}' failed Humanoid Avatar mapping (isHuman={srcAnimator != null && srcAnimator.isHuman}).");
                return null;
            }

            string matDir = $"{LocalVrmLilToonMigrationTool.VariantsRootDir}/Materials/{charKey}";
            EnsureFolder(matDir);

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
            try
            {
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                int convertedCount = 0;
                for (int r = 0; r < renderers.Length; r++)
                {
                    Material[] srcMats = renderers[r].sharedMaterials;
                    if (srcMats == null || srcMats.Length == 0)
                    {
                        srcMats = new Material[1];
                    }

                    Material[] dstMats = new Material[srcMats.Length];
                    for (int m = 0; m < srcMats.Length; m++)
                    {
                        dstMats[m] = BuildSingleAtlasLilToonMaterial(
                            srcMats[m], r, m, matDir, siblingAlbedo, lilOpaque);
                        convertedCount++;
                    }

                    renderers[r].sharedMaterials = dstMats;
                }

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, variantPath);
                Debug.Log($"[ContextIsles M3] Built community FBX lilToon variant '{variantPath}' ({convertedCount} material slots, isHuman={srcAnimator.isHuman}, albedo={(siblingAlbedo != null ? siblingAlbedo.name : "NONE")}).");
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static Material BuildSingleAtlasLilToonMaterial(
            Material src,
            int rendererIndex,
            int matIndex,
            string matDir,
            Texture2D fallbackAlbedo,
            Shader lilOpaque)
        {
            string rawName = src != null && !string.IsNullOrEmpty(src.name) ? src.name : $"Body_{rendererIndex}_{matIndex}";
            string safeName = SanitizeFileName(rawName);
            string matPath = $"{matDir}/{safeName}_lilToon.mat";

            Material dst = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (dst == null)
            {
                dst = new Material(lilOpaque);
                AssetDatabase.CreateAsset(dst, matPath);
            }
            else
            {
                dst.shader = lilOpaque;
            }

            Texture mainTex = src != null ? GetTex(src, "_MainTex", "_BaseMap") : null;
            if (mainTex == null) mainTex = fallbackAlbedo;

            SetTex(dst, "_MainTex", mainTex);
            SetColor(dst, "_Color", Color.white);
            SetFloat(dst, "_Cull", 2f);

            // Soft anime cel-shading tuned for baked multi-region anime atlases (warm skin-friendly shadows, crisp rim).
            SetFloat(dst, "_UseShadow", 1f);
            SetColor(dst, "_ShadowColor", new Color(0.90f, 0.83f, 0.87f, 1f));
            SetFloat(dst, "_ShadowBorder", 0.44f);
            SetFloat(dst, "_ShadowBlur", 0.22f);
            SetFloat(dst, "_ShadowReceive", 0.50f);

            // Subtle warm sky rim light so Claude harmonizes with DeepSeek & MainIsland aurora lighting.
            SetFloat(dst, "_UseRim", 1f);
            SetColor(dst, "_RimColor", new Color(1.0f, 0.94f, 0.88f, 0.48f));
            SetFloat(dst, "_RimBorder", 0.50f);
            SetFloat(dst, "_RimBlur", 0.52f);
            SetFloat(dst, "_RimFresnelPower", 3.6f);
            SetFloat(dst, "_RimEnableLighting", 0.70f);

            // Keep brightness balanced with DeepSeek-chan (avoid crushed shadow face or blown-out white dress).
            SetFloat(dst, "_LightMinLimit", 0.28f);
            SetFloat(dst, "_LightMaxLimit", 1.15f);
            SetFloat(dst, "_AsUnlit", 0.16f);

            EditorUtility.SetDirty(dst);
            return dst;
        }

        private static Texture2D FindSiblingAlbedoTexture(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder) || !AssetDatabase.IsValidFolder(assetFolder)) return null;
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { assetFolder });
            Texture2D fallback = null;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                string lower = Path.GetFileName(path).ToLowerInvariant();
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex == null) continue;
                if (lower.Contains("albedo") || lower.Contains("basecolor") || lower.Contains("diffuse") || lower.Contains("color"))
                {
                    return tex;
                }

                if (fallback == null && !lower.Contains("normal") && !lower.Contains("rough") && !lower.Contains("metal"))
                {
                    fallback = tex;
                }
            }

            return fallback;
        }

        private static Texture GetTex(Material m, string a, string b)
            => m.HasProperty(a) && m.GetTexture(a) != null ? m.GetTexture(a) : (m.HasProperty(b) ? m.GetTexture(b) : null);

        private static void SetTex(Material m, string prop, Texture tex) { if (tex != null && m.HasProperty(prop)) m.SetTexture(prop, tex); }
        private static void SetColor(Material m, string prop, Color c) { if (m.HasProperty(prop)) m.SetColor(prop, c); }
        private static void SetFloat(Material m, string prop, float v) { if (m.HasProperty(prop)) m.SetFloat(prop, v); }

        private static string SanitizeFileName(string raw)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            string s = string.IsNullOrEmpty(raw) ? "Material" : raw;
            for (int i = 0; i < bad.Length; i++) s = s.Replace(bad[i], '_');
            return s.Replace(' ', '_').Replace('/', '_').Replace('\\', '_');
        }

        private static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
