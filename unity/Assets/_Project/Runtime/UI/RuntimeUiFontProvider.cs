using UnityEngine;

namespace ContextIsles.Runtime.UI
{
    /// <summary>
    /// Cross-platform UI font provider loading the bundled SIL OFL 1.1 NotoSansSC-Medium
    /// font from AssetsFree/Resources/Fonts/ so macOS, Windows, Linux, and WebGL render
    /// identical crisp Simplified Chinese glyphs without relying on OS-installed fonts.
    /// </summary>
    public static class RuntimeUiFontProvider
    {
        public const string BundledFontResourcePath = "Fonts/NotoSansSC-Medium";

        private static readonly string[] OsFallbackCandidates =
        {
            "PingFang SC",
            "Microsoft YaHei",
            "Noto Sans CJK SC",
            "Hiragino Sans GB",
            "Heiti SC",
            "SimHei",
            "Arial"
        };

        private static Font _cachedBundledFont;
        private static bool _bundledLookupAttempted;

        public static Font AcquireFont(int fallbackOsFontSize, out bool ownsFont)
        {
            if (!_bundledLookupAttempted)
            {
                _bundledLookupAttempted = true;
                _cachedBundledFont = Resources.Load<Font>(BundledFontResourcePath);
            }

            if (_cachedBundledFont != null)
            {
                ownsFont = false;
                return _cachedBundledFont;
            }

#if !UNITY_WEBGL
            Font osFont = Font.CreateDynamicFontFromOSFont(OsFallbackCandidates, Mathf.Max(12, fallbackOsFontSize));
            if (osFont != null)
            {
                ownsFont = true;
                return osFont;
            }
#endif

            ownsFont = false;
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public static void ReleaseIfOwned(ref Font font, ref bool ownsFont)
        {
            if (ownsFont && font != null)
            {
                Object.Destroy(font);
            }

            font = null;
            ownsFont = false;
        }

        public static void ResetCacheForTest()
        {
            _cachedBundledFont = null;
            _bundledLookupAttempted = false;
        }
    }
}
