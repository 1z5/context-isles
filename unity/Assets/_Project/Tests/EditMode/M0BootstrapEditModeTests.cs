using System;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Editor;
using ContextIsles.Runtime.Characters;
using NUnit.Framework;
using UniVRM10;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Tests.EditMode
{
    [TestFixture]
    public sealed class M0BootstrapEditModeTests
    {
        [Test]
        public void DomainAssembly_RunsInsideUnity67()
        {
            var pool = new TokenPool();
            Assert.That(pool.TryGainFromPerfectDodge(1), Is.True);
            Assert.That(pool.TrySpend(CombatBalanceDefaults.DeepSeekMedium.TokenCost), Is.True);

            var manager = new CombatContextManager();
            manager.RegisterPayload(new ContextPayload(
                1,
                PayloadType.ChargeOrb,
                "deepseek",
                "deepseek_r1",
                EffortTier.Medium,
                CombatBalanceDefaults.DeepSeekMedium.PostReleaseDetonationSeconds,
                targetEntityIds: new[] { 10 }));
            manager.Tick(2.1f);

            HandoffResult handoff = manager.TryExecuteHandoff("deepseek", "claude", pool, bossInGoldTelegraph: true);
            Assert.That(handoff.Succeeded && handoff.IsGolden && handoff.InterruptedBoss, Is.True);
            Assert.That(pool.Current, Is.EqualTo(CombatBalanceDefaults.BurstQTokenCost));
        }

        [Test]
        public void PublicCharacterSOs_ExistAndHaveNoRestrictedReferences()
        {
            CharacterBaseSO deepSeek = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.DeepSeekAssetPath);
            CharacterBaseSO claude = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.ClaudeAssetPath);

            Assert.That(deepSeek, Is.Not.Null);
            Assert.That(claude, Is.Not.Null);
            Assert.That(deepSeek.TargetHeightMeters, Is.EqualTo(1.56f).Within(0.001f));
            Assert.That(claude.TargetHeightMeters, Is.EqualTo(1.65f).Within(0.001f));

            AssertNoRestrictedDependencies(M0SceneSetupTool.DeepSeekAssetPath);
            AssertNoRestrictedDependencies(M0SceneSetupTool.ClaudeAssetPath);
        }

        [Test]
        public void VisualResolver_FallsBackToPlaceholder_WhenOverrideMissingOrEmpty()
        {
            CharacterBaseSO baseSo = ScriptableObject.CreateInstance<CharacterBaseSO>();
            CharacterOverrideRegistrySO emptyRegistry = ScriptableObject.CreateInstance<CharacterOverrideRegistrySO>();
            GameObject placeholder = new GameObject("TempPlaceholder");
            try
            {
                baseSo.ConfigureForEditor("deepseek", "DeepSeek", 1.56f, Color.blue, placeholder);

                // Null registry -> placeholder.
                Assert.That(CharacterVisualResolver.ResolveModelPrefab(baseSo, null), Is.SameAs(placeholder));

                // Missing character ID -> placeholder.
                Assert.That(CharacterVisualResolver.ResolveModelPrefab(baseSo, emptyRegistry), Is.SameAs(placeholder));

                // Explicit null prefab entry -> placeholder.
                emptyRegistry.SetOverrideForEditor("deepseek", null);
                Assert.That(CharacterVisualResolver.ResolveModelPrefab(baseSo, emptyRegistry), Is.SameAs(placeholder));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(placeholder);
                UnityEngine.Object.DestroyImmediate(emptyRegistry);
                UnityEngine.Object.DestroyImmediate(baseSo);
            }
        }

        [TestCase(M0SceneSetupTool.CalibrationScenePath)]
        [TestCase(M0SceneSetupTool.PlaygroundScenePath)]
        [TestCase(M1CombatSandboxSetupTool.CombatSandboxScenePath)]
        [TestCase(M2MainIslandSetupTool.MainIslandScenePath)]
        public void PublicScenes_HaveNoMissingScriptsOrRestrictedDependencies(string scenePath)
        {
            AssertNoRestrictedDependencies(scenePath);

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Assert.That(scene.IsValid() && scene.isLoaded, Is.True);

            GameObject[] roots = scene.GetRootGameObjects();
            Assert.That(roots.Length, Is.GreaterThan(0));

            int missingScripts = 0;
            for (int i = 0; i < roots.Length; i++)
            {
                Transform[] transforms = roots[i].GetComponentsInChildren<Transform>(true);
                for (int t = 0; t < transforms.Length; t++)
                {
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transforms[t].gameObject);
                }
            }

            Assert.That(missingScripts, Is.Zero, "Scene contains missing script references: " + scenePath);
        }

        [Test]
        public void RestrictedDirectory_HasNoLeftoverResourcesFolder()
        {
            string restrictedRoot = Path.Combine(Application.dataPath, "AssetsRestricted");
            if (!Directory.Exists(restrictedRoot))
            {
                Assert.Pass("AssetsRestricted not present on clean clone.");
                return;
            }

            string[] resourceDirs = Directory.GetDirectories(restrictedRoot, "Resources", SearchOption.AllDirectories);
            Assert.That(resourceDirs, Is.Empty, "Found leftover Resources directory inside AssetsRestricted: " + string.Join(", ", resourceDirs));
        }

        [Test]
        public void LilToonCheckMaterial_UsesValidLilToonShaderWithoutErrors()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(M0SceneSetupTool.LilToonCheckMaterialPath);
            Assert.That(mat, Is.Not.Null, "Missing M0_LilToonCheck.mat.");
            Assert.That(mat.shader, Is.Not.Null);
            Assert.That(mat.shader.name, Is.EqualTo("lilToon"));
            Assert.That(mat.shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"));
            AssertNoRestrictedDependencies(M0SceneSetupTool.LilToonCheckMaterialPath);
        }

        [Test]
        public void LocalDeepSeekVrm_WhenPresent_HasVrm10SpringBoneComponents()
        {
            if (!File.Exists(M0SceneSetupTool.LocalDeepSeekVrmPath))
            {
                Assert.Pass("Restricted DeepSeek-chan.vrm not present on this machine (clean-clone pass).");
                return;
            }

            Assert.That(
                LocalVrmIntegrityGuard.IsImportedVrmHealthy(M0SceneSetupTool.LocalDeepSeekVrmPath, out string reason, requireSpringBones: true),
                Is.True,
                "DeepSeek-chan.vrm integrity check failed: " + reason);

            CharacterOverrideRegistrySO registry = AssetDatabase.LoadAssetAtPath<CharacterOverrideRegistrySO>(
                CharacterAvatarSpawner.LocalOverridesAssetPath);
            Assert.That(registry, Is.Not.Null, "LocalCharacterOverrides.asset missing while DeepSeek-chan.vrm exists.");
            Assert.That(registry.FindModelPrefab("deepseek"), Is.Not.Null, "LocalCharacterOverrides.asset missing 'deepseek' prefab binding.");
        }

        [Test]
        public void LocalClaudeVrm_WhenPresent_IsHealthyAndBound()
        {
            bool hasV3 = File.Exists(M0SceneSetupTool.LocalClaudeV3VrmPath);
            bool hasLegacy = File.Exists(M0SceneSetupTool.LocalClaudeVrmPath);
            if (!hasV3 && !hasLegacy)
            {
                Assert.Pass("No restricted local Claude VRM present yet (clean-clone pass).");
                return;
            }

            if (hasV3)
            {
                Assert.That(
                    LocalVrmIntegrityGuard.IsImportedVrmHealthy(M0SceneSetupTool.LocalClaudeV3VrmPath, out string v3Reason, requireSpringBones: false),
                    Is.True,
                    "ClaudeV3/model.vrm integrity check failed: " + v3Reason);
            }

            if (hasLegacy)
            {
                Assert.That(
                    LocalVrmIntegrityGuard.IsImportedVrmHealthy(M0SceneSetupTool.LocalClaudeVrmPath, out string reason, requireSpringBones: true),
                    Is.True,
                    "ClaudePlaceholder.vrm integrity check failed: " + reason);
            }

            CharacterOverrideRegistrySO registry = AssetDatabase.LoadAssetAtPath<CharacterOverrideRegistrySO>(
                CharacterAvatarSpawner.LocalOverridesAssetPath);
            Assert.That(registry, Is.Not.Null, "LocalCharacterOverrides.asset missing while local Claude VRM exists.");
            Assert.That(registry.FindModelPrefab("claude"), Is.Not.Null, "LocalCharacterOverrides.asset missing 'claude' prefab binding.");
        }

        [Test]
        public void BurstTimelineAssets_ExistAndHaveNoRestrictedDependencies()
        {
            var deepSeekTl = AssetDatabase.LoadAssetAtPath<UnityEngine.Timeline.TimelineAsset>(M3bBurstCinematicSetupTool.DeepSeekTimelinePath);
            var claudeTl = AssetDatabase.LoadAssetAtPath<UnityEngine.Timeline.TimelineAsset>(M3bBurstCinematicSetupTool.ClaudeTimelinePath);

            Assert.That(deepSeekTl, Is.Not.Null, "Missing DeepSeek_BurstQ.playable");
            Assert.That(claudeTl, Is.Not.Null, "Missing Claude_BurstQ.playable");
            Assert.That(deepSeekTl.duration, Is.GreaterThan(0.5d));
            Assert.That(claudeTl.duration, Is.GreaterThan(0.5d));
            AssertNoRestrictedDependencies(M3bBurstCinematicSetupTool.DeepSeekTimelinePath);
            AssertNoRestrictedDependencies(M3bBurstCinematicSetupTool.ClaudeTimelinePath);
        }

        private static void AssertNoRestrictedDependencies(string assetPath)
        {
            string[] deps = AssetDatabase.GetDependencies(assetPath, true);
            for (int i = 0; i < deps.Length; i++)
            {
                bool isRestricted = deps[i].StartsWith("Assets/AssetsRestricted/", StringComparison.OrdinalIgnoreCase);
                Assert.That(isRestricted, Is.False, $"Public asset '{assetPath}' illegally depends on restricted asset '{deps[i]}'.");
            }
        }
    }
}
