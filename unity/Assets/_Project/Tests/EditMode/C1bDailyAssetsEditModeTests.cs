using System;
using ContextIsles.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Tests.EditMode
{
    /// <summary>
    /// Lightweight EditMode gate for C1b daily-life assets staged under Assets/AssetsFree/:
    /// - 15 Quaternius UAL 1 & 2 Humanoid daily FBX clips (valid Avatar, HumanMotion, loop flag, curves)
    /// - Curated Kenney RpgAudio & ImpactSounds foley clips
    /// - Procedural MIT stereo observatory breeze ambience loop
    /// </summary>
    [TestFixture]
    public sealed class C1bDailyAssetsEditModeTests
    {
        private static readonly string[] ExpectedRpgFoley =
        {
            "bookOpen.ogg", "bookClose.ogg",
            "bookFlip1.ogg", "bookFlip2.ogg", "bookFlip3.ogg",
            "bookPlace1.ogg", "bookPlace2.ogg",
            "cloth1.ogg", "cloth2.ogg", "cloth3.ogg"
        };

        private static readonly string[] ExpectedFootsteps =
        {
            "footstep_grass_000.ogg", "footstep_grass_001.ogg", "footstep_grass_002.ogg",
            "footstep_grass_003.ogg", "footstep_grass_004.ogg",
            "footstep_concrete_000.ogg", "footstep_concrete_001.ogg", "footstep_concrete_002.ogg",
            "footstep_concrete_003.ogg", "footstep_concrete_004.ogg"
        };

        [Test]
        public void QuaterniusDailyAnimations_AllFifteen_LoadAsValidHumanoidClips()
        {
            Assert.That(QuaterniusDailyAnimSetupTool.DailyClips.Length, Is.EqualTo(15));

            for (int i = 0; i < QuaterniusDailyAnimSetupTool.DailyClips.Length; i++)
            {
                var spec = QuaterniusDailyAnimSetupTool.DailyClips[i];
                string assetPath = QuaterniusDailyAnimSetupTool.AnimationsDir + "/" + spec.FileName;
                UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);

                Avatar avatar = null;
                AnimationClip clip = null;
                for (int a = 0; a < assets.Length; a++)
                {
                    if (assets[a] is Avatar av) avatar = av;
                    if (assets[a] is AnimationClip cl && !cl.name.StartsWith("__preview__", StringComparison.Ordinal))
                    {
                        clip = cl;
                    }
                }

                Assert.That(avatar, Is.Not.Null, $"Missing Avatar in '{assetPath}'.");
                Assert.That(avatar.isValid && avatar.isHuman, Is.True, $"Avatar invalid/non-human in '{assetPath}'.");
                Assert.That(clip, Is.Not.Null, $"Missing AnimationClip in '{assetPath}'.");
                Assert.That(clip.isHumanMotion, Is.True, $"Clip is not HumanMotion: '{assetPath}'.");
                Assert.That(clip.length, Is.GreaterThan(0.2f), $"Clip too short: '{assetPath}'.");
                Assert.That(clip.isLooping, Is.EqualTo(spec.Loop), $"Unexpected loop flag on '{assetPath}'.");

                EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
                Assert.That(bindings.Length, Is.GreaterThanOrEqualTo(20), $"Too few animation curves on '{assetPath}'.");
            }
        }

        [Test]
        public void DailyFoleyAndAmbientAudio_LoadWithValidLengthAndChannels()
        {
            for (int i = 0; i < ExpectedRpgFoley.Length; i++)
            {
                string path = QuaterniusDailyAnimSetupTool.RpgAudioDir + "/" + ExpectedRpgFoley[i];
                AssertValidAudioClip(path, minLength: 0.05f, expectedChannels: 1);
            }

            for (int i = 0; i < ExpectedFootsteps.Length; i++)
            {
                string path = QuaterniusDailyAnimSetupTool.ImpactSoundsDir + "/" + ExpectedFootsteps[i];
                AssertValidAudioClip(path, minLength: 0.05f, expectedChannels: 1);
            }

            AssertValidAudioClip(QuaterniusDailyAnimSetupTool.AmbientAudioPath, minLength: 20.0f, expectedChannels: 2);
        }

        private static void AssertValidAudioClip(string assetPath, float minLength, int expectedChannels)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            Assert.That(clip, Is.Not.Null, $"Missing AudioClip at '{assetPath}'.");
            Assert.That(clip.length, Is.GreaterThanOrEqualTo(minLength), $"Clip too short at '{assetPath}' ({clip.length:F2}s).");
            Assert.That(clip.samples, Is.GreaterThan(0), $"Clip has zero samples at '{assetPath}'.");
            Assert.That(clip.channels, Is.EqualTo(expectedChannels), $"Unexpected channel count at '{assetPath}'.");
        }
    }
}
