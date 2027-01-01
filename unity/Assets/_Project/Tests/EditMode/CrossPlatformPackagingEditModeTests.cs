using System;
using System.IO;
using ContextIsles.Runtime.UI;
using NUnit.Framework;
using UnityEngine;

namespace ContextIsles.Tests.EditMode
{
    [TestFixture]
    public sealed class CrossPlatformPackagingEditModeTests
    {
        [Test]
        public void BundledOflCjkFont_LoadsWithoutOwnership_AndExistsInAssetsFreeResources()
        {
            string fontPath = Path.Combine(Application.dataPath, "AssetsFree", "Resources", "Fonts", "NotoSansSC-Medium.otf");
            string licensePath = Path.Combine(Application.dataPath, "AssetsFree", "Fonts", "NotoSansSC-LICENSE.txt");
            Assert.That(File.Exists(fontPath), Is.True, $"Missing bundled OFL font at '{fontPath}'.");
            Assert.That(File.Exists(licensePath), Is.True, $"Missing font license at '{licensePath}'.");

            RuntimeUiFontProvider.ResetCacheForTest();
            Font font = RuntimeUiFontProvider.AcquireFont(22, out bool ownsFont);
            try
            {
                Assert.That(font, Is.Not.Null);
                Assert.That(ownsFont, Is.False, "Bundled Resources font must not be destroyed by callers.");
                Assert.That(font.name, Does.Contain("NotoSansSC-Medium"));
            }
            finally
            {
                RuntimeUiFontProvider.ReleaseIfOwned(ref font, ref ownsFont);
            }
        }

        [Test]
        public void RuntimeScripts_OnlyUseOsFontFallbackInsideRuntimeUiFontProvider()
        {
            string runtimeRoot = Path.Combine(Application.dataPath, "_Project", "Runtime");
            string[] csFiles = Directory.GetFiles(runtimeRoot, "*.cs", SearchOption.AllDirectories);
            Assert.That(csFiles.Length, Is.GreaterThan(0));

            for (int i = 0; i < csFiles.Length; i++)
            {
                string fileName = Path.GetFileName(csFiles[i]);
                if (string.Equals(fileName, "RuntimeUiFontProvider.cs", StringComparison.Ordinal)) continue;

                string src = File.ReadAllText(csFiles[i]);
                Assert.That(
                    src.IndexOf("CreateDynamicFontFromOSFont", StringComparison.Ordinal),
                    Is.LessThan(0),
                    $"Direct CreateDynamicFontFromOSFont call found in '{fileName}'; use RuntimeUiFontProvider instead.");
            }
        }

        [Test]
        public void WebGLBridgeAndTemplate_ExistWithZeroPersonalPaths()
        {
            string jslibPath = Path.Combine(Application.dataPath, "_Project", "Plugins", "WebGL", "ContextIslesWebGLBridge.jslib");
            string bridgePath = Path.Combine(Application.dataPath, "_Project", "Runtime", "Platform", "WebGLPlatformBridge.cs");
            string templatePath = Path.Combine(Application.dataPath, "WebGLTemplates", "ContextIsles", "index.html");

            string[] paths = { jslibPath, bridgePath, templatePath };
            for (int i = 0; i < paths.Length; i++)
            {
                Assert.That(File.Exists(paths[i]), Is.True, $"Missing WebGL artifact '{paths[i]}'.");
                string text = File.ReadAllText(paths[i]);
                Assert.That(text.IndexOf("/Users/", StringComparison.OrdinalIgnoreCase), Is.LessThan(0), $"Personal path leaked in '{paths[i]}'.");
                Assert.That(text.IndexOf(".gemini/", StringComparison.OrdinalIgnoreCase), Is.LessThan(0), $"Personal path leaked in '{paths[i]}'.");
            }
        }

        [Test]
        public void AssetsFreeResources_ContainsOnlyAllowedPublicAssets()
        {
            string freeResourcesRoot = Path.Combine(Application.dataPath, "AssetsFree", "Resources");
            Assert.That(Directory.Exists(freeResourcesRoot), Is.True);

            string[] files = Directory.GetFiles(freeResourcesRoot, "*", SearchOption.AllDirectories);
            Assert.That(files.Length, Is.GreaterThan(0));
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i].Replace('\\', '/');
                if (f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                Assert.That(f, Does.Contain("/Fonts/"), $"Unexpected asset in AssetsFree/Resources/: '{f}'.");
                Assert.That(f, Does.Not.Contain("AssetsRestricted"), $"Restricted asset leaked into AssetsFree/Resources/: '{f}'.");
            }
        }
    }
}
