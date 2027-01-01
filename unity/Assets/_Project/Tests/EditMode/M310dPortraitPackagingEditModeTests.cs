using System;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Editor;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Tests.EditMode
{
    /// <summary>
    /// M3.10d.1 EditMode packaging, privacy, and isolation guard:
    /// - Public scenes, prefabs, and ScriptableObjects have ZERO references to AssetsRestricted or LocalPortraitOverrides.
    /// - Zero leftover temporary override assets exist in any Resources/ directory or _TempLocalBuild folder.
    /// - LocalPortraitOverrideSetupTool.cs contains ZERO hardcoded personal paths (/Users/ or .gemini/).
    /// - Clean-clone portrait provider returns false cleanly with zero errors.
    /// - When local Claude portrait override exists on this dev machine, validates native screen-pixel aspect across 1440/1600/2160x900.
    /// </summary>
    [TestFixture]
    public sealed class M310dPortraitPackagingEditModeTests
    {
        private static readonly string[] PublicScenePaths =
        {
            M0SceneSetupTool.CalibrationScenePath,
            M0SceneSetupTool.PlaygroundScenePath,
            M1CombatSandboxSetupTool.CombatSandboxScenePath,
            M2MainIslandSetupTool.MainIslandScenePath
        };

        private static readonly string[] ForbiddenTempResourceNames =
        {
            "LocalPortraitOverrides",
            "ContextIslesLocalPortraitOverrides",
            "LocalAudioOverrides",
            "ContextIslesLocalAudioOverrides",
            "LocalCharacterOverrides"
        };

        [Test]
        public void PublicScenesAndProjectAssets_HaveZeroRestrictedOrPortraitOverrideDependencies()
        {
            for (int i = 0; i < PublicScenePaths.Length; i++)
            {
                AssertNoRestrictedOrPortraitOverrideDeps(PublicScenePaths[i]);
            }

            string[] guids = AssetDatabase.FindAssets("t:Prefab t:ScriptableObject", new[] { "Assets/_Project" });
            Assert.That(guids.Length, Is.GreaterThan(0), "Expected public prefabs/ScriptableObjects under Assets/_Project.");

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;
                AssertNoRestrictedOrPortraitOverrideDeps(path);
            }
        }

        [Test]
        public void ResourcesDirectories_HaveZeroLeftoverTemporaryOverrideAssets()
        {
            string tempLocalBuildDir = Path.Combine(Application.dataPath, "AssetsRestricted", "_TempLocalBuild");
            Assert.That(
                Directory.Exists(tempLocalBuildDir),
                Is.False,
                $"Leftover temporary local build directory found at '{tempLocalBuildDir}'.");

            string[] resourceDirs = Directory.GetDirectories(Application.dataPath, "Resources", SearchOption.AllDirectories);
            for (int i = 0; i < resourceDirs.Length; i++)
            {
                string[] files = Directory.GetFiles(resourceDirs[i], "*", SearchOption.AllDirectories);
                for (int f = 0; f < files.Length; f++)
                {
                    string fileName = Path.GetFileName(files[f]);
                    for (int k = 0; k < ForbiddenTempResourceNames.Length; k++)
                    {
                        bool match = fileName.IndexOf(ForbiddenTempResourceNames[k], StringComparison.OrdinalIgnoreCase) >= 0;
                        Assert.That(
                            match,
                            Is.False,
                            $"Found leftover temporary override asset inside Resources: '{files[f]}'.");
                    }
                }
            }
        }

        [Test]
        public void LocalPortraitOverrideSetupTool_HasZeroHardcodedPersonalPathLiterals()
        {
            string toolPath = Path.Combine(Application.dataPath, "_Project", "Editor", "LocalPortraitOverrideSetupTool.cs");
            Assert.That(File.Exists(toolPath), Is.True, $"Missing expected importer script at '{toolPath}'.");

            string source = File.ReadAllText(toolPath);
            Assert.That(
                source.IndexOf("/Users/", StringComparison.OrdinalIgnoreCase),
                Is.LessThan(0),
                "LocalPortraitOverrideSetupTool.cs must NEVER contain hardcoded '/Users/' personal paths.");
            Assert.That(
                source.IndexOf(".gemini/", StringComparison.OrdinalIgnoreCase),
                Is.LessThan(0),
                "LocalPortraitOverrideSetupTool.cs must NEVER contain hardcoded '.gemini/' session paths.");
        }

        [Test]
        public void DefaultPortraitProvider_CleanPublicFallback_ReturnsFalseWithoutErrors()
        {
            var publicOnlyProvider = new DefaultCharacterPortraitProvider(allowLocalOverrideProbe: false);
            Assert.That(publicOnlyProvider.TryResolvePortrait(CharacterIds.Claude, CharacterEmotion.Happy, out Sprite claudeSprite, out _), Is.False);
            Assert.That(claudeSprite, Is.Null);
            Assert.That(publicOnlyProvider.TryResolvePortrait(CharacterIds.DeepSeek, CharacterEmotion.Happy, out Sprite dsSprite, out _), Is.False);
            Assert.That(dsSprite, Is.Null);
        }

        [Test]
        public void LocalPortraitOverridesAsset_WhenPresent_ResolvesNativeScreenAspectAcrossWidths()
        {
            CharacterPortraitSetSO overrides = AssetDatabase.LoadAssetAtPath<CharacterPortraitSetSO>(
                DefaultCharacterPortraitProvider.LocalOverridesAssetPath);
            if (overrides == null)
            {
                Assert.Pass("Restricted LocalPortraitOverrides.asset absent (clean-clone Public pass).");
                return;
            }

            Assert.That(overrides.TryResolveForCharacter(CharacterIds.Claude, CharacterEmotion.Happy, out Sprite sprite, out _), Is.True);
            Assert.That(sprite, Is.Not.Null);
            Assert.That(sprite.texture, Is.Not.Null);
            Assert.That(sprite.textureRect.width, Is.GreaterThanOrEqualTo(400f));
            Assert.That(sprite.textureRect.height, Is.GreaterThanOrEqualTo(700f));

            float srcAspect = sprite.textureRect.width / sprite.textureRect.height;
            float[] widths = { 1440f, 1600f, 2160f };
            for (int i = 0; i < widths.Length; i++)
            {
                Rect screenRect = CharacterPortraitDrawer.ComputeHalfBodyBustScreenRect(widths[i], 900f, sprite);
                float drawAspect = screenRect.width / screenRect.height;
                Assert.That(screenRect.x, Is.GreaterThan(widths[i] * 0.45f), $"Claude bust must stay right-anchored at {widths[i]}x900.");
                Assert.That(Mathf.Abs(drawAspect - srcAspect), Is.LessThan(0.002f), $"Bust pixel aspect distorted at {widths[i]}x900.");
            }

            if (File.Exists(LocalPortraitOverrideSetupTool.LocalDeepSeekPortraitAssetPath))
            {
                Assert.That(overrides.TryResolveForCharacter(CharacterIds.DeepSeek, CharacterEmotion.Happy, out Sprite dsSprite, out _), Is.True);
                Assert.That(dsSprite, Is.Not.Null);
                Assert.That(dsSprite.texture, Is.Not.Null);
                Assert.That(dsSprite.textureRect.width, Is.GreaterThanOrEqualTo(400f));
                Assert.That(dsSprite.textureRect.height, Is.GreaterThanOrEqualTo(700f));
                float dsAspect = dsSprite.textureRect.width / dsSprite.textureRect.height;
                for (int i = 0; i < widths.Length; i++)
                {
                    Rect dsRect = CharacterPortraitDrawer.ComputeHalfBodyBustScreenRect(widths[i], 900f, dsSprite);
                    float dsDrawAspect = dsRect.width / dsRect.height;
                    Assert.That(dsRect.x, Is.GreaterThan(widths[i] * 0.45f), $"DeepSeek bust must stay right-anchored at {widths[i]}x900.");
                    Assert.That(Mathf.Abs(dsDrawAspect - dsAspect), Is.LessThan(0.002f), $"DeepSeek bust aspect distorted at {widths[i]}x900.");
                }
            }

            if (File.Exists(LocalPortraitOverrideSetupTool.LocalPortraitsDir + "/claude_expr_happy.png"))
            {
                Assert.That(overrides.TryResolveForCharacter(CharacterIds.Claude, CharacterEmotion.Neutral, out Sprite clNeutral, out _), Is.True);
                Assert.That(overrides.TryResolveForCharacter(CharacterIds.Claude, CharacterEmotion.Happy, out Sprite clHappy, out _), Is.True);
                Assert.That(clHappy, Is.Not.SameAs(clNeutral), "Claude Happy expression must resolve to distinct expression sprite.");
            }

            if (File.Exists(LocalPortraitOverrideSetupTool.LocalPortraitsDir + "/deepseek_expr_happy.png"))
            {
                Assert.That(overrides.TryResolveForCharacter(CharacterIds.DeepSeek, CharacterEmotion.Neutral, out Sprite dsNeutral, out _), Is.True);
                Assert.That(overrides.TryResolveForCharacter(CharacterIds.DeepSeek, CharacterEmotion.Happy, out Sprite dsHappy, out _), Is.True);
                Assert.That(dsHappy, Is.Not.SameAs(dsNeutral), "DeepSeek Happy expression must resolve to distinct expression sprite.");
            }
        }

        [Test]
        public void LocalAudioOverrideSetupTool_ZeroPersonalPaths_AndValidOverrideWhenPresent()
        {
            string toolPath = Path.Combine(Application.dataPath, "_Project", "Editor", "LocalAudioOverrideSetupTool.cs");
            Assert.That(File.Exists(toolPath), Is.True, $"Missing expected audio importer script at '{toolPath}'.");
            string source = File.ReadAllText(toolPath);
            Assert.That(source.IndexOf("/Users/", StringComparison.OrdinalIgnoreCase), Is.LessThan(0));
            Assert.That(source.IndexOf(".gemini/", StringComparison.OrdinalIgnoreCase), Is.LessThan(0));

            Assert.That(IslandAudioOverrideSetSO.TryLoadLocalOverrides(allowLocalProbe: false), Is.Null);

            IslandAudioOverrideSetSO overrides = AssetDatabase.LoadAssetAtPath<IslandAudioOverrideSetSO>(
                IslandAudioOverrideSetSO.LocalOverridesAssetPath);
            if (overrides == null)
            {
                Assert.Pass("Restricted LocalAudioOverrides.asset absent (clean-clone Public pass).");
                return;
            }

            Assert.That(overrides.CampBgmClip, Is.Not.Null);
            Assert.That(overrides.CampBgmClip.length, Is.GreaterThan(30f));
            Assert.That(overrides.CampBgmClip.channels, Is.EqualTo(2));
        }

        private static void AssertNoRestrictedOrPortraitOverrideDeps(string assetPath)
        {
            string[] deps = AssetDatabase.GetDependencies(assetPath, true);
            for (int i = 0; i < deps.Length; i++)
            {
                string dep = deps[i];
                bool restricted = dep.StartsWith("Assets/AssetsRestricted/", StringComparison.OrdinalIgnoreCase);
                bool portraitOverride = dep.IndexOf("LocalPortraitOverrides", StringComparison.OrdinalIgnoreCase) >= 0;
                bool audioOverride = dep.IndexOf("LocalAudioOverrides", StringComparison.OrdinalIgnoreCase) >= 0;
                Assert.That(
                    restricted || portraitOverride || audioOverride,
                    Is.False,
                    $"Public asset '{assetPath}' illegally depends on restricted/local override asset '{dep}'.");
            }
        }
    }
}
