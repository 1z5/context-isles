using System;
using ContextIsles.Editor;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Tests.EditMode
{
    [TestFixture]
    public sealed class M39StylizedAssetsEditModeTests
    {
        [Test]
        public void StylizedVisualLibrary_PopulatesAllHeroVfxAndEnemyMeshesAndShaders()
        {
            StylizedVisualLibrarySO lib = AssetDatabase.LoadAssetAtPath<StylizedVisualLibrarySO>(M39StylizedAssetBinder.VisualLibraryAssetPath);
            Assert.That(lib, Is.Not.Null, "M39StylizedVisualLibrary.asset must exist.");
            Assert.That(lib.AbyssalWhaleMesh, Is.Not.Null);
            Assert.That(lib.SlashArcMesh, Is.Not.Null);
            Assert.That(lib.AbyssalWhaleShader, Is.Not.Null);
            Assert.That(lib.AnimeSlashShader, Is.Not.Null);
            Assert.That(lib.SlimeBodyMesh, Is.Not.Null);
            Assert.That(lib.DroneBodyMesh, Is.Not.Null);
            Assert.That(lib.EliteBodyMesh, Is.Not.Null);
            Assert.That(lib.BossCoreMesh, Is.Not.Null);
            Assert.That(lib.BossRingMesh, Is.Not.Null);
            Assert.That(lib.BossShardMesh, Is.Not.Null);
            Assert.That(lib.ClaudeRapierHiltMesh, Is.Not.Null);
            Assert.That(lib.ClaudeRapierBladeMesh, Is.Not.Null);
            Assert.That(lib.EnemyToonShader, Is.Not.Null, "StylizedEnemyToon shader must be registered in visual library.");
            Assert.That(lib.EnemyToonShader.name, Is.EqualTo("ContextIsles/StylizedEnemyToon"));
            Assert.That(lib.SkillVfxShader, Is.Not.Null, "StylizedSkillVfx shader must be registered in visual library.");
            Assert.That(lib.SkillVfxShader.name, Is.EqualTo("ContextIsles/StylizedSkillVfx"));

            string[] deps = AssetDatabase.GetDependencies(M39StylizedAssetBinder.VisualLibraryAssetPath, true);
            for (int i = 0; i < deps.Length; i++)
            {
                Assert.That(deps[i].IndexOf("AssetsRestricted", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                    "Visual library must never depend on AssetsRestricted: " + deps[i]);
            }
        }

        [Test]
        public void PublicCharacterFallbacks_UseMitStylizedFigurinesWithCleanUrpMaterials()
        {
            CharacterBaseSO deepSeek = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.DeepSeekAssetPath);
            CharacterBaseSO claude = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.ClaudeAssetPath);
            Assert.That(deepSeek != null && deepSeek.PlaceholderPrefab != null, Is.True);
            Assert.That(claude != null && claude.PlaceholderPrefab != null, Is.True);

            VerifyPublicPrefab(deepSeek.PlaceholderPrefab, "DeepSeek");
            VerifyPublicPrefab(claude.PlaceholderPrefab, "Claude");
        }

        private static void VerifyPublicPrefab(GameObject prefab, string label)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            string[] deps = AssetDatabase.GetDependencies(path, true);
            for (int i = 0; i < deps.Length; i++)
            {
                Assert.That(deps[i].IndexOf("AssetsRestricted", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                    $"{label} public fallback must never reference AssetsRestricted: {deps[i]}");
            }

            MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(4), $"{label} figurine expected multi-part stylized meshes.");
            for (int i = 0; i < renderers.Length; i++)
            {
                Material mat = renderers[i].sharedMaterial;
                Assert.That(mat != null && mat.shader != null, Is.True, $"{label} part {renderers[i].name} missing shader.");
                Assert.That(mat.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase), Is.LessThan(0));
            }
        }
    }
}
