using System;
using System.IO;
using ContextIsles.Runtime.Characters;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// M3a local VRM -> lilToon Prefab Variant migration tool (strictly inside gitignored AssetsRestricted/).
    /// Preserves VRM 1.0 meshes, blendshapes, Humanoid rig, textures, and VRM10SpringBone physics while
    /// upgrading all MToon10 materials to native URP 17 lilToon (cel ramp, soft rim light, clean anime outlines),
    /// eliminating all MToon10 Metal shader deprecation warnings in LocalDev builds.
    /// </summary>
    public static class LocalVrmLilToonMigrationTool
    {
        public const string VariantsRootDir = "Assets/AssetsRestricted/CommunityNC/LilToonVariants";
        public const string DeepSeekLilToonVariantPath = VariantsRootDir + "/DeepSeek-chan_LilToon.prefab";
        public const string ClaudeLilToonVariantPath = VariantsRootDir + "/ClaudePlaceholder_LilToon.prefab";
        public const string LocalClaudeCommunityFbxPath = LocalCommunityFbxSetupTool.LocalClaudeCommunityFbxPath;
        public const string ClaudeOfficialLilToonVariantPath = LocalCommunityFbxSetupTool.ClaudeOfficialLilToonVariantPath;

        [MenuItem("ContextIsles/M3/Migrate Local VRMs to lilToon")]
        public static void MigrateLocalVrmsToLilToon()
        {
            EnsureFolder(VariantsRootDir);
            EnsureFolder(VariantsRootDir + "/Materials");

            Shader lilOpaque = Shader.Find("lilToon");
            Shader lilOpaqueOutline = Shader.Find("Hidden/lilToonOutline") ?? lilOpaque;
            Shader lilCutout = Shader.Find("Hidden/lilToonCutout") ?? lilOpaque;
            Shader lilCutoutOutline = Shader.Find("Hidden/lilToonCutoutOutline") ?? lilCutout;
            Shader lilTransparent = Shader.Find("Hidden/lilToonOnePassTransparent") ?? lilCutout;

            if (lilOpaque == null)
            {
                throw new InvalidOperationException("lilToon shader not found! Verify jp.lilxyzw.liltoon is installed.");
            }

            CharacterOverrideRegistrySO registry = AssetDatabase.LoadAssetAtPath<CharacterOverrideRegistrySO>(
                CharacterAvatarSpawner.LocalOverridesAssetPath);
            if (registry == null)
            {
                throw new InvalidOperationException("LocalCharacterOverrides.asset not found.");
            }

            if (File.Exists(M0SceneSetupTool.LocalDeepSeekVrmPath))
            {
                GameObject variant = BuildLilToonVariant(
                    "deepseek", M0SceneSetupTool.LocalDeepSeekVrmPath, DeepSeekLilToonVariantPath,
                    lilOpaque, lilOpaqueOutline, lilCutout, lilCutoutOutline, lilTransparent);
                if (variant != null) registry.SetOverrideForEditor("deepseek", variant);
            }

            bool boundOfficialClaude = false;
            if (File.Exists(LocalClaudeCommunityFbxPath))
            {
                GameObject officialVariant = LocalCommunityFbxSetupTool.ConfigureAndBuildVariant(
                    "claude_official", LocalClaudeCommunityFbxPath, ClaudeOfficialLilToonVariantPath, lilOpaque);
                if (officialVariant != null)
                {
                    registry.SetOverrideForEditor("claude", officialVariant);
                    boundOfficialClaude = true;
                }
            }

            if (!boundOfficialClaude && File.Exists(M0SceneSetupTool.LocalClaudeVrmPath))
            {
                GameObject variant = BuildLilToonVariant(
                    "claude", M0SceneSetupTool.LocalClaudeVrmPath, ClaudeLilToonVariantPath,
                    lilOpaque, lilOpaqueOutline, lilCutout, lilCutoutOutline, lilTransparent);
                if (variant != null) registry.SetOverrideForEditor("claude", variant);
            }

            EditorUtility.SetDirty(registry);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ContextIsles M3] Local characters migrated to lilToon Prefab Variants and bound in LocalCharacterOverrides.");
        }

        private static GameObject BuildLilToonVariant(
            string charId,
            string sourceVrmPath,
            string variantPath,
            Shader lilOpaque,
            Shader lilOpaqueOutline,
            Shader lilCutout,
            Shader lilCutoutOutline,
            Shader lilTransparent)
        {
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sourceVrmPath);
            if (sourcePrefab == null)
            {
                Debug.LogWarning($"[ContextIsles M3] Source VRM null at {sourceVrmPath}");
                return null;
            }

            string matDir = $"{VariantsRootDir}/Materials/{charId}";
            EnsureFolder(matDir);

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
            try
            {
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                int convertedCount = 0;
                for (int r = 0; r < renderers.Length; r++)
                {
                    Material[] srcMats = renderers[r].sharedMaterials;
                    Material[] dstMats = new Material[srcMats.Length];
                    for (int m = 0; m < srcMats.Length; m++)
                    {
                        Material src = srcMats[m];
                        if (src == null) continue;
                        dstMats[m] = ConvertMaterialToLilToon(
                            src, matDir, lilOpaque, lilOpaqueOutline, lilCutout, lilCutoutOutline, lilTransparent);
                        convertedCount++;
                    }

                    renderers[r].sharedMaterials = dstMats;
                }

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, variantPath);
                Debug.Log($"[ContextIsles M3] Built lilToon variant '{variantPath}' ({convertedCount} material slots upgraded).");
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static Material ConvertMaterialToLilToon(
            Material src,
            string matDir,
            Shader lilOpaque,
            Shader lilOpaqueOutline,
            Shader lilCutout,
            Shader lilCutoutOutline,
            Shader lilTransparent)
        {
            string safeName = SanitizeFileName(src.name);
            string matPath = $"{matDir}/{safeName}_lilToon.mat";
            string lower = safeName.ToLowerInvariant();

            int alphaMode = src.HasProperty("_AlphaMode") ? Mathf.RoundToInt(src.GetFloat("_AlphaMode")) : 0;
            bool isFaceOrEye = ContainsAny(lower, "face", "skin", "eye", "iris", "highlight", "brow", "eyelash", "lash", "mouth", "teeth", "tongue", "blush", "cheek", "tear");
            bool isTransparent = alphaMode == 2 || ContainsAny(lower, "highlight", "glass", "transparent", "tear", "eyeline");
            bool isCutout = !isTransparent && (alphaMode == 1 || ContainsAny(lower, "eyelash", "lash", "brow", "hair", "lace", "ribbon", "alpha"));

            Shader targetShader;
            bool useOutline;
            if (isTransparent)
            {
                targetShader = lilTransparent;
                useOutline = false;
            }
            else if (isCutout)
            {
                useOutline = !isFaceOrEye;
                targetShader = useOutline ? lilCutoutOutline : lilCutout;
            }
            else
            {
                useOutline = !isFaceOrEye;
                targetShader = useOutline ? lilOpaqueOutline : lilOpaque;
            }

            Material dst = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (dst == null)
            {
                dst = new Material(targetShader);
                AssetDatabase.CreateAsset(dst, matPath);
            }
            else
            {
                dst.shader = targetShader;
            }

            // Core albedo & shade textures/colors from MToon10.
            Texture mainTex = GetTex(src, "_MainTex", "_BaseMap");
            Color mainCol = GetColor(src, "_Color", "_BaseColor", Color.white);
            Texture shadeTex = GetTex(src, "_ShadeTex", "_ShadeTexture");
            Color shadeCol = GetColor(src, "_ShadeColor", "_1st_ShadeColor", new Color(0.80f, 0.78f, 0.86f, 1f));
            Texture bumpTex = GetTex(src, "_BumpMap", "_NormalMap");
            Texture emissionTex = GetTex(src, "_EmissionMap", "_EmissiveTex");
            Color emissionCol = GetColor(src, "_EmissionColor", "_EmissiveColor", Color.black);
            float cutoff = src.HasProperty("_Cutoff") ? src.GetFloat("_Cutoff") : 0.45f;
            float cull = src.HasProperty("_M_CullMode") ? src.GetFloat("_M_CullMode") : (src.HasProperty("_CullMode") ? src.GetFloat("_CullMode") : 2f);

            SetTex(dst, "_MainTex", mainTex);
            SetColor(dst, "_Color", mainCol);
            SetFloat(dst, "_Cutoff", Mathf.Clamp(cutoff, 0.1f, 0.9f));
            SetFloat(dst, "_Cull", isFaceOrEye ? 2f : cull);

            // Crisp anime cel-shading ramp (softer on face/skin, crisper on hair & outfit).
            SetFloat(dst, "_UseShadow", 1f);
            SetColor(dst, "_ShadowColor", isFaceOrEye ? Color.Lerp(shadeCol, new Color(0.95f, 0.84f, 0.84f, 1f), 0.45f) : shadeCol);
            if (shadeTex != null && shadeTex != mainTex) SetTex(dst, "_ShadowColorTex", shadeTex);
            SetFloat(dst, "_ShadowBorder", isFaceOrEye ? 0.44f : 0.50f);
            SetFloat(dst, "_ShadowBlur", isFaceOrEye ? 0.24f : 0.11f);
            SetFloat(dst, "_ShadowReceive", isFaceOrEye ? 0.35f : 0.85f);

            // Preserve normal map & emission if present.
            if (bumpTex != null)
            {
                SetFloat(dst, "_UseBumpMap", 1f);
                SetTex(dst, "_BumpMap", bumpTex);
                SetFloat(dst, "_BumpScale", 0.65f);
            }

            if (emissionTex != null || emissionCol.maxColorComponent > 0.02f)
            {
                SetFloat(dst, "_UseEmission", 1f);
                SetTex(dst, "_EmissionMap", emissionTex);
                SetColor(dst, "_EmissionColor", emissionCol);
            }

            // Soft anime sky rim light (subtle on hair & clothing for crisp silhouette against sky/aurora).
            if (!isTransparent)
            {
                SetFloat(dst, "_UseRim", 1f);
                SetColor(dst, "_RimColor", isFaceOrEye ? new Color(1.0f, 0.95f, 0.92f, 0.35f) : new Color(0.84f, 0.93f, 1.0f, 0.72f));
                SetFloat(dst, "_RimBorder", 0.48f);
                SetFloat(dst, "_RimBlur", 0.52f);
                SetFloat(dst, "_RimFresnelPower", 3.4f);
                SetFloat(dst, "_RimEnableLighting", 0.65f);
            }

            // Clean color-tinted anime outline (strictly off on face/eyes/transparent).
            if (useOutline)
            {
                Color outlineCol = new Color(mainCol.r * 0.28f, mainCol.g * 0.24f, mainCol.b * 0.34f, 1f);
                SetColor(dst, "_OutlineColor", outlineCol);
                SetFloat(dst, "_OutlineWidth", 0.045f);
                SetFloat(dst, "_OutlineTexHSVG", 0f);
                SetFloat(dst, "_OutlineLitColor", 0.35f);
                SetFloat(dst, "_OutlineEnableLighting", 0.65f);
            }

            // Light floor so characters never turn pitch black in shadow.
            SetFloat(dst, "_LightMinLimit", 0.22f);
            SetFloat(dst, "_LightMaxLimit", 1.25f);
            SetFloat(dst, "_AsUnlit", isFaceOrEye ? 0.14f : 0.04f);

            EditorUtility.SetDirty(dst);
            return dst;
        }

        private static Texture GetTex(Material m, string a, string b)
            => m.HasProperty(a) && m.GetTexture(a) != null ? m.GetTexture(a) : (m.HasProperty(b) ? m.GetTexture(b) : null);

        private static Color GetColor(Material m, string a, string b, Color fallback)
            => m.HasProperty(a) ? m.GetColor(a) : (m.HasProperty(b) ? m.GetColor(b) : fallback);

        private static void SetTex(Material m, string prop, Texture tex) { if (tex != null && m.HasProperty(prop)) m.SetTexture(prop, tex); }
        private static void SetColor(Material m, string prop, Color c) { if (m.HasProperty(prop)) m.SetColor(prop, c); }
        private static void SetFloat(Material m, string prop, float v) { if (m.HasProperty(prop)) m.SetFloat(prop, v); }

        private static bool ContainsAny(string text, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++) if (text.IndexOf(keys[i], StringComparison.Ordinal) >= 0) return true;
            return false;
        }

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
