using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Editor;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Tests.EditMode
{
    /// <summary>
    /// Verifies Phase C1a MainIsland.unity wiring: zero missing scripts, zero restricted dependencies,
    /// two distinct independent daily residents (DeepSeek + Claude), zero duplicate CampPartnerNpc entity,
    /// and all companion systems present and connected.
    /// </summary>
    [TestFixture]
    public sealed class PhaseCSceneEditModeTests
    {
        [Test]
        public void MainIslandScene_HasTwoIndependentResidents_NoDuplicateCampNpc_AndZeroMissingScripts()
        {
            Scene scene = EditorSceneManager.OpenScene(M2MainIslandSetupTool.MainIslandScenePath, OpenSceneMode.Single);
            Assert.That(scene.IsValid() && scene.isLoaded, Is.True);

            GameObject[] roots = scene.GetRootGameObjects();
            int missingScripts = 0;
            for (int r = 0; r < roots.Length; r++)
            {
                Transform[] transforms = roots[r].GetComponentsInChildren<Transform>(true);
                for (int t = 0; t < transforms.Length; t++)
                {
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transforms[t].gameObject);
                }
            }

            Assert.That(missingScripts, Is.Zero, "MainIsland.unity must have zero missing MonoBehaviour scripts.");

            string[] deps = AssetDatabase.GetDependencies(M2MainIslandSetupTool.MainIslandScenePath, true);
            for (int i = 0; i < deps.Length; i++)
            {
                Assert.That(
                    deps[i].IndexOf("AssetsRestricted", System.StringComparison.OrdinalIgnoreCase),
                    Is.LessThan(0),
                    $"Public MainIsland.unity illegally depends on restricted asset '{deps[i]}'.");
            }

            CampPartnerNpc[] legacyNpcs = roots.SelectMany(g => g.GetComponentsInChildren<CampPartnerNpc>(true)).ToArray();
            Assert.That(legacyNpcs.Length, Is.Zero, "Legacy duplicate CampPartnerNpc GameObject must be removed from MainIsland.unity.");

            IslandResidentRegistry registry = roots.SelectMany(g => g.GetComponentsInChildren<IslandResidentRegistry>(true)).SingleOrDefault();
            Assert.That(registry, Is.Not.Null, "MainIsland.unity must contain IslandResidentRegistry.");
            Assert.That(registry.Residents.Count, Is.EqualTo(2));
            Assert.That(registry.FindById(CharacterIds.DeepSeek), Is.Not.Null);
            Assert.That(registry.FindById(CharacterIds.Claude), Is.Not.Null);
            Assert.That(registry.FindById(CharacterIds.DeepSeek), Is.Not.SameAs(registry.FindById(CharacterIds.Claude)));

            Assert.That(roots.SelectMany(g => g.GetComponentsInChildren<DailyPossessionController>(true)).Count(), Is.EqualTo(1));
            Assert.That(roots.SelectMany(g => g.GetComponentsInChildren<DailyModeCoordinator>(true)).Count(), Is.EqualTo(1));
            Assert.That(roots.SelectMany(g => g.GetComponentsInChildren<DailyCompanionHudOverlay>(true)).Count(), Is.EqualTo(1));
            Assert.That(registry.FindById(CharacterIds.Claude).SupportsDeskReading, Is.True);
            Assert.That(registry.FindById(CharacterIds.DeepSeek).SupportsDeskReading, Is.False);
        }
    }
}
