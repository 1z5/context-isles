using System;
using System.Collections.Generic;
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
        public const string ClaudeV3LilToonVariantPath = VariantsRootDir + "/ClaudeV3_LilToon.prefab";
        public const string ClaudeLilToonVariantPath = VariantsRootDir + "/ClaudePlaceholder_LilToon.prefab";
        public const string LocalClaudeCommunityFbxPath = LocalCommunityFbxSetupTool.LocalClaudeCommunityFbxPath;
        public const string ClaudeOfficialLilToonVariantPath = LocalCommunityFbxSetupTool.ClaudeOfficialLilToonVariantPath;

        [MenuItem("ContextIsles/M3/Migrate Local VRMs to lilToon")]
        public static void MigrateLocalVrmsToLilToon() => MigrateLocalVrmToLilToonBatch();

        public static void MigrateLocalVrmToLilToonBatch()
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

            // Claude priority: VA-models ClaudeV3 VRM 1.0 > community FBX (ClaudeOfficial) > legacy VRoid placeholder.
            bool boundClaude = false;
            if (File.Exists(M0SceneSetupTool.LocalClaudeV3VrmPath))
            {
                GameObject v3Variant = BuildLilToonVariant(
                    "claude_v3", M0SceneSetupTool.LocalClaudeV3VrmPath, ClaudeV3LilToonVariantPath,
                    lilOpaque, lilOpaqueOutline, lilCutout, lilCutoutOutline, lilTransparent,
                    forceFaceSafeSingleAtlas: true);
                if (v3Variant != null)
                {
                    registry.SetOverrideForEditor("claude", v3Variant);
                    boundClaude = true;
                }
            }

            if (!boundClaude && File.Exists(LocalClaudeCommunityFbxPath))
            {
                GameObject officialVariant = LocalCommunityFbxSetupTool.ConfigureAndBuildVariant(
                    "claude_official", LocalClaudeCommunityFbxPath, ClaudeOfficialLilToonVariantPath, lilOpaque);
                if (officialVariant != null)
                {
                    registry.SetOverrideForEditor("claude", officialVariant);
                    boundClaude = true;
                }
            }

            if (!boundClaude && File.Exists(M0SceneSetupTool.LocalClaudeVrmPath))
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
            Shader lilTransparent,
            bool forceFaceSafeSingleAtlas = false)
        {
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sourceVrmPath);
            if (sourcePrefab == null)
            {
                Debug.LogWarning($"[ContextIsles M3] Source VRM null at {sourceVrmPath}");
                return null;
            }

            string matDir = $"{VariantsRootDir}/Materials/{charId}";
            string texDir = $"{VariantsRootDir}/Textures/{charId}";
            EnsureFolder(matDir);
            EnsureFolder(texDir);
            var extractedCache = new Dictionary<Texture, Texture2D>();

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
                        if (forceFaceSafeSingleAtlas)
                        {
                            int srcAlpha = src.HasProperty("_AlphaMode") ? Mathf.RoundToInt(src.GetFloat("_AlphaMode")) : 0;
                            Texture srcTex = GetTex(src, "_MainTex", "_BaseMap");
                            Texture srcEmissive = GetTex(src, "_EmissionMap", "_EmissiveTex");
                            Color srcBaseCol = GetColor(src, "_Color", "_BaseColor", Color.white);
                            Color srcEmCol = GetColor(src, "_EmissionColor", "_EmissiveColor", Color.black);
                            float srcCull = src.HasProperty("_Cull") ? src.GetFloat("_Cull") : -1f;
                            string srcShaderName = src.shader != null ? src.shader.name : "NULL";
                            Debug.Log($"[ContextIsles M3] [{charId}] Source mat [{r}:{m}] name='{src.name}' shader='{srcShaderName}' alphaMode={srcAlpha} cull={srcCull} mainTex='{(srcTex != null ? srcTex.name : "NONE")}' emissiveTex='{(srcEmissive != null ? srcEmissive.name : "NONE")}' baseCol={srcBaseCol} emCol={srcEmCol}");
                        }

                        dstMats[m] = ConvertMaterialToLilToon(
                            src, matDir, texDir, extractedCache,
                            lilOpaque, lilOpaqueOutline, lilCutout, lilCutoutOutline, lilTransparent,
                            forceFaceSafeSingleAtlas);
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
            string texDir,
            Dictionary<Texture, Texture2D> extractedCache,
            Shader lilOpaque,
            Shader lilOpaqueOutline,
            Shader lilCutout,
            Shader lilCutoutOutline,
            Shader lilTransparent,
            bool forceFaceSafeSingleAtlas = false)
        {
            string safeName = SanitizeFileName(src.name);
            string matPath = $"{matDir}/{safeName}_lilToon.mat";
            string lower = safeName.ToLowerInvariant();

            int alphaMode = src.HasProperty("_AlphaMode") ? Mathf.RoundToInt(src.GetFloat("_AlphaMode")) : 0;
            bool isFaceOrEye = ContainsAny(lower, "face", "head", "skin", "eye", "iris", "highlight", "brow", "eyelash", "lash", "mouth", "teeth", "tongue", "blush", "cheek", "tear");
            bool isHeadOrFace = ContainsAny(lower, "head", "face");
            bool isMouthInterior = ContainsAny(lower, "mouth", "teeth", "tongue");
            bool isHair = !isFaceOrEye && ContainsAny(lower, "hair");
            bool isTransparent = alphaMode == 2 || (!forceFaceSafeSingleAtlas && ContainsAny(lower, "highlight", "glass", "transparent", "tear", "eyeline"));
            bool isCutout = !isTransparent && (alphaMode == 1 || (!forceFaceSafeSingleAtlas && ContainsAny(lower, "eyelash", "lash", "brow", "hair", "lace", "ribbon", "alpha")));
            bool treatAsFaceSafe = isFaceOrEye || (forceFaceSafeSingleAtlas && !isTransparent && !isCutout);

            Shader targetShader;
            bool useOutline;
            if (isTransparent)
            {
                targetShader = lilTransparent;
                useOutline = false;
            }
            else if (isCutout)
            {
                useOutline = !isFaceOrEye && !forceFaceSafeSingleAtlas;
                targetShader = useOutline ? lilCutoutOutline : lilCutout;
            }
            else
            {
                useOutline = !treatAsFaceSafe;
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

            // Core albedo & shade textures/colors from MToon10 / URP Lit.
            Texture mainTex = GetTex(src, "_MainTex", "_BaseMap");
            Color mainCol = GetColor(src, "_Color", "_BaseColor", Color.white);
            Texture shadeTex = GetTex(src, "_ShadeTex", "_ShadeTexture");
            Color shadeCol = GetColor(src, "_ShadeColor", "_1st_ShadeColor", new Color(0.80f, 0.78f, 0.86f, 1f));
            Texture bumpTex = GetTex(src, "_BumpMap", "_NormalMap");
            Texture emissionTex = GetTex(src, "_EmissionMap", "_EmissiveTex");
            Color emissionCol = GetColor(src, "_EmissionColor", "_EmissiveColor", Color.black);
            float cutoff = src.HasProperty("_Cutoff") ? src.GetFloat("_Cutoff") : 0.45f;
            float cull = src.HasProperty("_M_CullMode")
                ? src.GetFloat("_M_CullMode")
                : (src.HasProperty("_CullMode")
                    ? src.GetFloat("_CullMode")
                    : (src.HasProperty("_Cull") ? src.GetFloat("_Cull") : 2f));

            bool promotedEmissionToAlbedo = false;
            if (forceFaceSafeSingleAtlas && mainTex == null && emissionTex != null)
            {
                // Some community VRM 1.0 exports (e.g. VA-models 02_Claude_V3) store the painted anime atlas
                // in glTF emissiveTexture with baseColorFactor=[0,0,0,1]. Promote it to lilToon albedo so HDR
                // Bloom does not blow out the character and cel-shading / rim lighting work cleanly.
                mainTex = emissionTex;
                // Warm-balanced single-atlas albedo readable in both sunlit Camp daytime and Compute Tide night.
                mainCol = new Color(0.94f, 0.92f, 0.90f, 1f);
                emissionTex = null;
                emissionCol = Color.black;
                promotedEmissionToAlbedo = true;
                Debug.Log($"[ContextIsles M3] Promoted emissiveTexture '{mainTex.name}' -> _MainTex on '{safeName}'.");
            }
            else if (forceFaceSafeSingleAtlas && mainTex == null && mainCol.maxColorComponent < 0.02f && emissionCol.maxColorComponent > 0.005f)
            {
                mainCol = new Color(emissionCol.r, emissionCol.g, emissionCol.b, 1f);
                emissionCol = Color.black;
                promotedEmissionToAlbedo = true;
                Debug.Log($"[ContextIsles M3] Promoted emissiveColor {mainCol} -> _Color on '{safeName}'.");
            }

            bool isClaudeMouthShadow = forceFaceSafeSingleAtlas && isMouthInterior && mainTex == null;
            if (isClaudeMouthShadow)
            {
                // Soft warm rose-coral anime interior so open talking mouth never reads as a black hole.
                mainCol = new Color(0.62f, 0.28f, 0.30f, 1f);
            }

            mainTex = ExtractCompressedVrmTexture(mainTex, texDir, isNormalMap: false, extractedCache);
            shadeTex = ExtractCompressedVrmTexture(shadeTex, texDir, isNormalMap: false, extractedCache);
            bumpTex = ExtractCompressedVrmTexture(bumpTex, texDir, isNormalMap: true, extractedCache);
            emissionTex = ExtractCompressedVrmTexture(emissionTex, texDir, isNormalMap: false, extractedCache);

            SetTex(dst, "_MainTex", mainTex);
            SetColor(dst, "_Color", mainCol);
            SetFloat(dst, "_Cutoff", Mathf.Clamp(cutoff, 0.1f, 0.9f));
            SetFloat(dst, "_Cull", forceFaceSafeSingleAtlas ? cull : (isFaceOrEye ? 2f : cull));

            // Crisp anime cel-shading ramp tuned per material role (M3.10c day + Compute Tide night balance).
            SetFloat(dst, "_UseShadow", 1f);
            if (forceFaceSafeSingleAtlas && !isTransparent)
            {
                SetColor(dst, "_ShadowColor", isClaudeMouthShadow ? new Color(0.46f, 0.18f, 0.22f, 1f) : new Color(0.84f, 0.74f, 0.76f, 1f));
                SetFloat(dst, "_ShadowBorder", 0.44f);
                SetFloat(dst, "_ShadowBlur", 0.22f);
                SetFloat(dst, "_ShadowReceive", 0.30f);
            }
            else if (isHeadOrFace)
            {
                SetColor(dst, "_ShadowColor", new Color(0.95f, 0.82f, 0.84f, 1f));
                SetFloat(dst, "_ShadowBorder", 0.44f);
                SetFloat(dst, "_ShadowBlur", 0.26f);
                SetFloat(dst, "_ShadowReceive", 0.22f);
            }
            else if (isFaceOrEye)
            {
                SetColor(dst, "_ShadowColor", Color.Lerp(shadeCol, new Color(0.95f, 0.84f, 0.84f, 1f), 0.45f));
                SetFloat(dst, "_ShadowBorder", 0.44f);
                SetFloat(dst, "_ShadowBlur", 0.24f);
                SetFloat(dst, "_ShadowReceive", 0.30f);
            }
            else
            {
                SetColor(dst, "_ShadowColor", shadeCol);
                SetFloat(dst, "_ShadowBorder", 0.50f);
                SetFloat(dst, "_ShadowBlur", 0.12f);
                SetFloat(dst, "_ShadowReceive", 0.80f);
            }
            if (shadeTex != null && shadeTex != mainTex) SetTex(dst, "_ShadowColorTex", shadeTex);

            // Preserve normal map & emission if present.
            if (bumpTex != null)
            {
                SetFloat(dst, "_UseBumpMap", 1f);
                SetTex(dst, "_BumpMap", bumpTex);
                SetFloat(dst, "_BumpScale", 0.65f);
            }

            if (!promotedEmissionToAlbedo && (emissionTex != null || emissionCol.maxColorComponent > 0.02f))
            {
                SetFloat(dst, "_UseEmission", 1f);
                if (dst.HasProperty("_EmissionMap")) dst.SetTexture("_EmissionMap", emissionTex);
                SetColor(dst, "_EmissionColor", emissionCol);
            }
            else
            {
                SetFloat(dst, "_UseEmission", 0f);
                if (dst.HasProperty("_EmissionMap")) dst.SetTexture("_EmissionMap", null);
                SetColor(dst, "_EmissionColor", Color.black);
            }

            // Soft anime sky rim light (restrained on faces & tamed on DeepSeek cyan hair so eyes stay focal).
            if (!isTransparent)
            {
                if (isClaudeMouthShadow || (!forceFaceSafeSingleAtlas && isMouthInterior))
                {
                    SetFloat(dst, "_UseRim", 0f);
                }
                else
                {
                    SetFloat(dst, "_UseRim", 1f);
                    if (forceFaceSafeSingleAtlas)
                    {
                        SetColor(dst, "_RimColor", new Color(1.0f, 0.92f, 0.84f, 0.24f));
                    }
                    else if (isHeadOrFace)
                    {
                        SetColor(dst, "_RimColor", new Color(1.0f, 0.95f, 0.93f, 0.18f));
                    }
                    else if (isFaceOrEye)
                    {
                        SetColor(dst, "_RimColor", new Color(1.0f, 0.95f, 0.92f, 0.22f));
                    }
                    else if (isHair)
                    {
                        SetColor(dst, "_RimColor", new Color(0.76f, 0.88f, 1.0f, 0.22f));
                    }
                    else
                    {
                        SetColor(dst, "_RimColor", new Color(0.84f, 0.93f, 1.0f, 0.42f));
                    }
                    SetFloat(dst, "_RimBorder", 0.48f);
                    SetFloat(dst, "_RimBlur", 0.52f);
                    SetFloat(dst, "_RimFresnelPower", 3.4f);
                    SetFloat(dst, "_RimEnableLighting", 0.65f);
                }
            }

            // Clean color-tinted anime outline (strictly off on face/head/eyes/transparent/single-atlas opaque).
            if (useOutline)
            {
                Color outlineCol = new Color(mainCol.r * 0.28f, mainCol.g * 0.24f, mainCol.b * 0.34f, 1f);
                SetColor(dst, "_OutlineColor", outlineCol);
                SetFloat(dst, "_OutlineWidth", isHair ? 0.032f : 0.040f);
                SetFloat(dst, "_OutlineTexHSVG", 0f);
                SetFloat(dst, "_OutlineLitColor", 0.35f);
                SetFloat(dst, "_OutlineEnableLighting", 0.65f);
            }

            // Balanced light floor & subtle saturation taming for crisp sunlit Camp + non-glowing Tide night.
            if (forceFaceSafeSingleAtlas)
            {
                SetFloat(dst, "_LightMinLimit", isClaudeMouthShadow ? 0.55f : 0.58f);
                SetFloat(dst, "_LightMaxLimit", isClaudeMouthShadow ? 1.00f : 1.06f);
                SetFloat(dst, "_AsUnlit", isClaudeMouthShadow ? 0.45f : 0.28f);
                SetVector(dst, "_MainTexHSVG", isClaudeMouthShadow ? new Vector4(0f, 1f, 1f, 1f) : new Vector4(0f, 0.88f, 1f, 1f));
            }
            else if (isHeadOrFace)
            {
                SetFloat(dst, "_LightMinLimit", 0.55f);
                SetFloat(dst, "_LightMaxLimit", 1.08f);
                SetFloat(dst, "_AsUnlit", 0.22f);
                SetVector(dst, "_MainTexHSVG", new Vector4(0f, 1f, 1f, 1f));
            }
            else if (isFaceOrEye)
            {
                SetFloat(dst, "_LightMinLimit", 0.52f);
                SetFloat(dst, "_LightMaxLimit", 1.08f);
                SetFloat(dst, "_AsUnlit", 0.20f);
                SetVector(dst, "_MainTexHSVG", new Vector4(0f, 1f, 1f, 1f));
            }
            else if (isHair)
            {
                SetFloat(dst, "_LightMinLimit", 0.45f);
                SetFloat(dst, "_LightMaxLimit", 1.04f);
                SetFloat(dst, "_AsUnlit", 0.18f);
                SetVector(dst, "_MainTexHSVG", new Vector4(0.015f, 0.72f, 0.94f, 1f));
            }
            else
            {
                SetFloat(dst, "_LightMinLimit", 0.42f);
                SetFloat(dst, "_LightMaxLimit", 1.08f);
                SetFloat(dst, "_AsUnlit", 0.14f);
                SetVector(dst, "_MainTexHSVG", new Vector4(0f, 0.88f, 1f, 1f));
            }

            EditorUtility.SetDirty(dst);
            return dst;
        }

        private static Texture ExtractCompressedVrmTexture(
            Texture srcTex,
            string texDir,
            bool isNormalMap,
            Dictionary<Texture, Texture2D> extractedCache)
        {
            if (!(srcTex is Texture2D tex2d)) return srcTex;
            return VrmGlbTextureExtractor.ExtractAndImportCompressed(tex2d, texDir, isNormalMap, extractedCache);
        }

        private static Texture GetTex(Material m, string a, string b)
            => m.HasProperty(a) && m.GetTexture(a) != null ? m.GetTexture(a) : (m.HasProperty(b) ? m.GetTexture(b) : null);

        private static Color GetColor(Material m, string a, string b, Color fallback)
            => m.HasProperty(a) ? m.GetColor(a) : (m.HasProperty(b) ? m.GetColor(b) : fallback);

        private static void SetTex(Material m, string prop, Texture tex) { if (tex != null && m.HasProperty(prop)) m.SetTexture(prop, tex); }
        private static void SetColor(Material m, string prop, Color c) { if (m.HasProperty(prop)) m.SetColor(prop, c); }
        private static void SetFloat(Material m, string prop, float v) { if (m.HasProperty(prop)) m.SetFloat(prop, v); }
        private static void SetVector(Material m, string prop, Vector4 v) { if (m.HasProperty(prop)) m.SetVector(prop, v); }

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
