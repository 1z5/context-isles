using System;
using System.Collections.Generic;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using UnityEngine;

namespace ContextIsles.Runtime.UI
{
    /// <summary>
    /// Dual-track 2D portrait lookup boundary. Returns false (portrait == null) whenever no
    /// 2D art is registered so dialogue bubbles and settlement cards stay cleanly 3D-only.
    /// </summary>
    public interface ICharacterPortraitProvider
    {
        bool TryResolvePortrait(string characterId, CharacterEmotion emotion, out Sprite portrait, out Color accentColor);
    }

    /// <summary>
    /// Default resolver supporting:
    /// 1. Optional pure-data external community pack PNG hook (manifest.json + PNG, zero DLL/AssetBundle).
    /// 2. Optional gitignored local override asset (Assets/AssetsRestricted/CommunityNC/LocalPortraitOverrides.asset).
    /// 3. Public CharacterPortraitSetSO list (MIT/CC0 or empty in Public repo).
    /// </summary>
    public sealed class DefaultCharacterPortraitProvider : ICharacterPortraitProvider
    {
        public const string LocalOverridesAssetPath = "Assets/AssetsRestricted/CommunityNC/LocalPortraitOverrides.asset";
        public const string RuntimeLocalBuildOverridesResourceName = "LocalPortraitOverrides";

        private readonly List<CharacterPortraitSetSO> _publicSets = new List<CharacterPortraitSetSO>();
        private readonly Func<string, CharacterEmotion, Sprite> _communityPackResolver;
        private readonly bool _allowLocalOverrideProbe;
        private CharacterPortraitSetSO _cachedLocalOverride;
        private bool _localOverrideProbed;

        public DefaultCharacterPortraitProvider(
            IEnumerable<CharacterPortraitSetSO> publicSets = null,
            Func<string, CharacterEmotion, Sprite> communityPackResolver = null,
            bool allowLocalOverrideProbe = true)
        {
            if (publicSets != null)
            {
                foreach (CharacterPortraitSetSO set in publicSets)
                {
                    if (set != null) _publicSets.Add(set);
                }
            }

            _communityPackResolver = communityPackResolver;
            _allowLocalOverrideProbe = allowLocalOverrideProbe;
        }

        public bool TryResolvePortrait(string characterId, CharacterEmotion emotion, out Sprite portrait, out Color accentColor)
        {
            portrait = null;
            accentColor = GetDefaultAccentColor(characterId);
            if (string.IsNullOrEmpty(characterId)) return false;

            if (_communityPackResolver != null)
            {
                Sprite packSprite = _communityPackResolver(characterId, emotion);
                if (packSprite != null)
                {
                    portrait = packSprite;
                    return true;
                }
            }

            CharacterPortraitSetSO localOverride = TryGetLocalOverride();
            if (localOverride != null && localOverride.TryResolveForCharacter(characterId, emotion, out portrait, out accentColor))
            {
                return true;
            }

            for (int i = 0; i < _publicSets.Count; i++)
            {
                CharacterPortraitSetSO set = _publicSets[i];
                if (set != null && set.TryResolveForCharacter(characterId, emotion, out portrait, out accentColor))
                {
                    return true;
                }
            }

            accentColor = GetDefaultAccentColor(characterId);
            portrait = null;
            return false;
        }

        public static Color GetDefaultAccentColor(string characterId)
        {
            return string.Equals(characterId, CharacterIds.Claude, StringComparison.Ordinal)
                ? new Color(0.95f, 0.52f, 0.22f, 1f)
                : new Color(0.22f, 0.66f, 1.0f, 1f);
        }

        public static bool IsSafeRelativePackAssetPath(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return false;
            if (relativePath.Contains("..") || relativePath.Contains(":")) return false;
            string normalized = relativePath.Replace('\\', '/');
            return !normalized.StartsWith("/", StringComparison.Ordinal)
                && normalized.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        }

        private CharacterPortraitSetSO TryGetLocalOverride()
        {
            if (!_allowLocalOverrideProbe) return null;
            if (!_localOverrideProbed)
            {
                _localOverrideProbed = true;
#if UNITY_EDITOR
                _cachedLocalOverride = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterPortraitSetSO>(LocalOverridesAssetPath);
#else
                _cachedLocalOverride = Resources.Load<CharacterPortraitSetSO>(RuntimeLocalBuildOverridesResourceName);
#endif
            }

            return _cachedLocalOverride;
        }
    }

    public static class CharacterPortraitDrawer
    {
        private const float StandingArtAspectThreshold = 0.72f;
        private const float HalfBodyTopMargin = 42f;
        private const float HalfBodyVisibleFraction = 0.73f;
        private const float HalfBodyRightEdgeBleed = 28f;

        private static Material s_linearUiMaterial;

        /// <summary>
        /// Draws a texture in OnGUI without Unity IMGUI's extra Linear->sRGB double-gamma lift
        /// by submitting through UI/Default (always included in GraphicsSettings) on EventType.Repaint.
        /// </summary>
        public static void DrawLinearCorrectTexture(Rect destRect, Texture2D tex, Rect uvRect)
        {
            if (tex == null || destRect.width <= 0f || destRect.height <= 0f) return;
            if (Event.current == null || Event.current.type != EventType.Repaint) return;

            Material mat = GetLinearUiMaterial();
            if (mat != null)
            {
                Graphics.DrawTexture(destRect, tex, uvRect, 0, 0, 0, 0, Color.white, mat);
                return;
            }

            GUI.DrawTextureWithTexCoords(destRect, tex, uvRect, alphaBlend: true);
        }

        private static Material GetLinearUiMaterial()
        {
            if (s_linearUiMaterial == null)
            {
                Shader shader = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    s_linearUiMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    if (s_linearUiMaterial.HasProperty("_Color")) s_linearUiMaterial.SetColor("_Color", Color.white);
                    if (s_linearUiMaterial.HasProperty("_StencilComp")) s_linearUiMaterial.SetInt("_StencilComp", 8);
                    if (s_linearUiMaterial.HasProperty("_ColorMask")) s_linearUiMaterial.SetInt("_ColorMask", 15);
                }
            }

            return s_linearUiMaterial;
        }

        /// <summary>
        /// Computes top-aligned aspect-preserving UV coordinates inside the sprite's textureRect
        /// so tall full-body portraits (e.g. 627x1120) never stretch when drawn in square/bust boxes.
        /// </summary>
        public static Rect ComputeAspectPreservingTopAlignedUv(Sprite portrait, Rect destRect)
        {
            if (portrait == null || portrait.texture == null) return new Rect(0f, 0f, 1f, 1f);
            Texture2D tex = portrait.texture;
            Rect tr = portrait.textureRect;
            if (tex.width <= 0 || tex.height <= 0 || tr.width <= 0f || tr.height <= 0f
                || destRect.width <= 0f || destRect.height <= 0f)
            {
                return new Rect(0f, 0f, 1f, 1f);
            }

            float srcAspect = tr.width / tr.height;
            float dstAspect = destRect.width / destRect.height;
            float cropX = tr.x;
            float cropY = tr.y;
            float cropW = tr.width;
            float cropH = tr.height;

            if (srcAspect < dstAspect)
            {
                // Tall portrait in wider/square box: crop bottom cleanly while keeping full head/crown at top.
                cropH = Mathf.Min(tr.height, tr.width / dstAspect);
                cropY = tr.yMax - cropH;
            }
            else if (srcAspect > dstAspect)
            {
                // Wide portrait in taller box: center horizontally while keeping full height.
                cropW = Mathf.Min(tr.width, tr.height * dstAspect);
                cropX = tr.x + (tr.width - cropW) * 0.5f;
            }

            return new Rect(cropX / tex.width, cropY / tex.height, cropW / tex.width, cropH / tex.height);
        }

        public static void DrawPortrait(Rect rect, Sprite portrait)
        {
            if (portrait == null || portrait.texture == null || rect.width <= 0f || rect.height <= 0f) return;
            Rect uv = ComputeAspectPreservingTopAlignedUv(portrait, rect);
            DrawLinearCorrectTexture(rect, portrait.texture, uv);
        }

        public static void DrawFramedPortrait(Rect rect, Sprite portrait, Color accentColor, Texture2D whiteTex)
        {
            if (portrait == null || portrait.texture == null || whiteTex == null) return;
            Color prev = GUI.color;
            GUI.color = new Color(0.09f, 0.12f, 0.18f, 0.96f);
            GUI.DrawTexture(rect, whiteTex);

            const float b = 2f;
            GUI.color = accentColor;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, b), whiteTex);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - b, rect.width, b), whiteTex);
            GUI.DrawTexture(new Rect(rect.x, rect.y, b, rect.height), whiteTex);
            GUI.DrawTexture(new Rect(rect.xMax - b, rect.y, b, rect.height), whiteTex);

            GUI.color = Color.white;
            Rect inner = new Rect(rect.x + b + 1f, rect.y + b + 1f, rect.width - (b + 1f) * 2f, rect.height - (b + 1f) * 2f);
            DrawPortrait(inner, portrait);
            GUI.color = prev;
        }

        /// <summary>
        /// Computes a uniformly scaled (scale = screenH / 1080), right-anchored screen-pixel Rect
        /// preserving exact native sprite aspect ratio across arbitrary window widths (e.g. 1440/1600/2160x900).
        /// </summary>
        public static Rect ComputeHalfBodyBustScreenRect(float screenW, float screenH, Sprite portrait)
        {
            if (portrait == null || portrait.texture == null || screenW <= 0f || screenH <= 0f) return Rect.zero;
            Rect tr = portrait.textureRect;
            if (tr.width <= 0f || tr.height <= 0f) return Rect.zero;

            float scale = screenH / 1080f;
            float srcAspect = tr.width / tr.height;
            if (srcAspect < StandingArtAspectThreshold)
            {
                float topMargin = HalfBodyTopMargin * scale;
                float visibleHeight = screenH - topMargin;
                float drawH = visibleHeight / HalfBodyVisibleFraction;
                float drawW = drawH * srcAspect;
                float x = screenW - drawW + HalfBodyRightEdgeBleed * scale;
                return new Rect(x, topMargin, drawW, drawH);
            }

            float bustH = Mathf.Min(900f * scale, (700f * scale) / Mathf.Max(0.01f, srcAspect));
            float bustW = bustH * srcAspect;
            return new Rect(screenW - bustW - 8f * scale, screenH - bustH, bustW, bustH);
        }

        public static Rect ComputeHalfBodyBustRect(Sprite portrait, float virtualWidth = 1920f, float virtualHeight = 1080f)
            => ComputeHalfBodyBustScreenRect(virtualWidth, virtualHeight, portrait);

        public static Rect DrawHalfBodyBustScreen(Sprite portrait, float screenW, float screenH)
        {
            if (portrait == null || portrait.texture == null) return Rect.zero;
            Rect drawRect = ComputeHalfBodyBustScreenRect(screenW, screenH, portrait);
            if (drawRect.width <= 0f || drawRect.height <= 0f) return Rect.zero;

            Texture2D tex = portrait.texture;
            Rect tr = portrait.textureRect;
            Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
            DrawLinearCorrectTexture(drawRect, tex, uv);
            return drawRect;
        }

        public static Rect DrawHalfBodyBust(Sprite portrait, float virtualWidth = 1920f, float virtualHeight = 1080f)
            => DrawHalfBodyBustScreen(portrait, virtualWidth, virtualHeight);
    }
}
