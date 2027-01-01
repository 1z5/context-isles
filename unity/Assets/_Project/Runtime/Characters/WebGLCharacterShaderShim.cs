using System;
using System.Collections.Generic;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Runtime shader shim exclusively for WebGL 2.0 players:
    /// lilToon's UsePass references a #pragma target 4.5 SubShader that WebGL 2.0 (OpenGL ES 3.0 / SM 3.5)
    /// drops to URP Unlit (blank white silhouettes). On WebGL only, swap lilToon materials onto our
    /// MIT SM 3.0 ContextIsles/WebGLAnimeToon shader while preserving textures, HSVG hair tint, cel ramp,
    /// rim light, cutout alpha, double-sided culling, and subtle outlines. Zero effect on Desktop/Editor.
    /// </summary>
    public static class WebGLCharacterShaderShim
    {
        public static void ApplyIfNeeded(GameObject modelRoot, List<Material> ownedMaterialsOut = null)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            return;
#else
            if (modelRoot == null) return;
            Shader toonShader = StylizedVisualLibrarySO.Active != null
                ? StylizedVisualLibrarySO.Active.WebGLAnimeToonShader
                : null;
            if (toonShader == null) toonShader = Shader.Find("ContextIsles/WebGLAnimeToon");
            if (toonShader == null)
            {
                Debug.LogWarning("[ContextIsles WebGL] ContextIsles/WebGLAnimeToon shader not found.");
                return;
            }

            Renderer[] renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
            var cache = new Dictionary<Material, Material>();
            int convertedSlots = 0;

            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] srcMats = renderers[r].sharedMaterials;
                if (srcMats == null || srcMats.Length == 0) continue;

                bool changed = false;
                var dstMats = new Material[srcMats.Length];
                for (int m = 0; m < srcMats.Length; m++)
                {
                    Material src = srcMats[m];
                    if (src == null || src.shader == null
                        || src.shader.name.IndexOf("lilToon", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        dstMats[m] = src;
                        continue;
                    }

                    if (!cache.TryGetValue(src, out Material converted))
                    {
                        converted = ConvertMaterial(src, toonShader);
                        cache[src] = converted;
                        if (ownedMaterialsOut != null) ownedMaterialsOut.Add(converted);
                    }

                    dstMats[m] = converted;
                    changed = true;
                    convertedSlots++;
                }

                if (changed) renderers[r].sharedMaterials = dstMats;
            }

            if (convertedSlots > 0)
            {
                Debug.Log($"[ContextIsles WebGL] Converted {convertedSlots} lilToon material slots ({cache.Count} unique) to {toonShader.name}.");
            }
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private static Material ConvertMaterial(Material src, Shader toonShader)
        {
            var dst = new Material(toonShader) { name = src.name + "_WebGL" };
            string shaderName = src.shader != null ? src.shader.name : string.Empty;
            bool isCutout = shaderName.IndexOf("Cutout", StringComparison.OrdinalIgnoreCase) >= 0;
            bool hasOutline = shaderName.IndexOf("Outline", StringComparison.OrdinalIgnoreCase) >= 0;

            CopyTex(src, dst, "_MainTex");
            CopyColor(src, dst, "_Color");
            CopyVector(src, dst, "_MainTexHSVG");
            CopyFloat(src, dst, "_Cutoff");
            CopyFloat(src, dst, "_Cull");
            dst.SetFloat("_UseCutout", isCutout ? 1f : 0f);

            CopyFloat(src, dst, "_UseShadow");
            CopyColor(src, dst, "_ShadowColor");
            CopyFloat(src, dst, "_ShadowBorder");
            CopyFloat(src, dst, "_ShadowBlur");
            CopyFloat(src, dst, "_ShadowReceive");

            CopyFloat(src, dst, "_UseRim");
            CopyColor(src, dst, "_RimColor");
            CopyFloat(src, dst, "_RimBorder");
            CopyFloat(src, dst, "_RimBlur");
            CopyFloat(src, dst, "_RimFresnelPower");

            CopyFloat(src, dst, "_UseEmission");
            CopyTex(src, dst, "_EmissionMap");
            CopyColor(src, dst, "_EmissionColor");

            CopyFloat(src, dst, "_LightMinLimit");
            CopyFloat(src, dst, "_LightMaxLimit");
            CopyFloat(src, dst, "_AsUnlit");

            CopyColor(src, dst, "_OutlineColor");
            float outlineWidth = hasOutline && src.HasProperty("_OutlineWidth") ? src.GetFloat("_OutlineWidth") : 0f;
            dst.SetFloat("_OutlineWidth", outlineWidth);
            return dst;
        }

        private static void CopyTex(Material src, Material dst, string prop)
        {
            if (src.HasProperty(prop) && dst.HasProperty(prop))
            {
                dst.SetTexture(prop, src.GetTexture(prop));
                dst.SetTextureScale(prop, src.GetTextureScale(prop));
                dst.SetTextureOffset(prop, src.GetTextureOffset(prop));
            }
        }

        private static void CopyColor(Material src, Material dst, string prop)
        {
            if (src.HasProperty(prop) && dst.HasProperty(prop)) dst.SetColor(prop, src.GetColor(prop));
        }

        private static void CopyVector(Material src, Material dst, string prop)
        {
            if (src.HasProperty(prop) && dst.HasProperty(prop)) dst.SetVector(prop, src.GetVector(prop));
        }

        private static void CopyFloat(Material src, Material dst, string prop)
        {
            if (src.HasProperty(prop) && dst.HasProperty(prop)) dst.SetFloat(prop, src.GetFloat(prop));
        }
#endif
    }
}
