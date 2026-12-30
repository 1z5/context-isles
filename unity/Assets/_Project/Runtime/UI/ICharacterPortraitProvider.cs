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
            Texture2D tex = portrait.texture;
            Rect tr = portrait.textureRect;
            Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
            GUI.DrawTextureWithTexCoords(inner, tex, uv, alphaBlend: true);
            GUI.color = prev;
        }
    }
}
