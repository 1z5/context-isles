using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// End-to-end M2 v0.0.5 MainIsland PlayMode verification:
    /// 1. CampCasual mode shows the idle partner AI-girl NPC; switching 1/2 swaps NPC; StartTide hides NPC & spawns enemies.
    /// 2. Full expedition loop: Meadow 404 Slimes (DeepSeek Q FieldZone -> Claude R ZoneCollapse) -> Mod #1 ->
    ///    Ruins Elite repairs Broken Bridge permanently -> Mod #2 -> Tower Shrine -> Mod #3 -> Summit Boss Victory ->
    ///    atomic idempotent save.json + Return to Camp with Monument & Repaired Bridge visible.
    /// 3. Prompt Mods (WideGoldenWindow, DoubleBreakpoint) visibly alter live combat rules in PlayMode.
    /// </summary>
    public sealed class M2MainIslandPlayModeTests
    {
        private float _origStep;
        private string _tempSaveDir;
        private string _tempSavePath;
        private MainIslandExpeditionController _expedition;
        private CombatEncounterController _encounter;
        private PartyCharacterSwitcher _switcher;
        private ThirdPersonMover _mover;
        private IslandResidentRegistry _registry;
        private DailyPossessionController _possession;
        private TimeScaleManager _timeScale;

        private static T FindComp<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        private static List<T> FindAllComps<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToList();

        [UnitySetUp]
        public IEnumerator LoadMainIsland()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _tempSaveDir = Path.Combine(Path.GetTempPath(), "contextisles_m2_playmode_" + Guid.NewGuid().ToString("N"));
            _tempSavePath = Path.Combine(_tempSaveDir, "save.json");

            yield return SceneManager.LoadSceneAsync("MainIsland");
            for (int i = 0; i < 12; i++) yield return null;

            _expedition = FindComp<MainIslandExpeditionController>();
            _encounter = FindComp<CombatEncounterController>();
            _switcher = _expedition.CombatSwitcher;
            _mover = _expedition.CombatMover;
            _registry = FindComp<IslandResidentRegistry>();
            _possession = FindComp<DailyPossessionController>();
            _timeScale = FindComp<TimeScaleManager>();
            _expedition.OverrideSavePathForTest(_tempSavePath);
            yield return null;
        }

        [TearDown]
        public void Cleanup()
        {
            if (_timeScale != null) _timeScale.ResetAll();
            Time.captureDeltaTime = _origStep;
            if (!string.IsNullOrEmpty(_tempSaveDir) && Directory.Exists(_tempSaveDir))
            {
                Directory.Delete(_tempSaveDir, true);
            }
        }

        [UnityTest]
        public IEnumerator CampCasual_ShowsPartnerNpc_AndStartComputeTideTransitionsCleanly()
        {
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
            IslandCharacterActor dsActor = _registry.FindById(CharacterIds.DeepSeek);
            IslandCharacterActor clActor = _registry.FindById(CharacterIds.Claude);
            Assert.That(dsActor != null && clActor != null, Is.True);
            Assert.That(dsActor.gameObject.activeInHierarchy && clActor.gameObject.activeInHierarchy, Is.True);
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.DeepSeek));

            CharacterLocomotionAnimator npcLoco = clActor.Locomotion;
            CharacterAvatarSpawner npcSpawner = clActor.Spawner;
            Assert.That(npcLoco, Is.Not.Null, "Resident Claude must have CharacterLocomotionAnimator so she idles instead of T-posing.");
            if (npcSpawner != null && npcSpawner.IsUsingLocalOverride)
            {
                Assert.That(npcLoco.BoundAnimator, Is.Not.Null, "Local VRM Resident Claude must bind Humanoid Idle Animator.");
            }

            Assert.That(_possession.SwitchToCharacterId(CharacterIds.Claude), Is.True);
            yield return null;
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(dsActor.gameObject.activeInHierarchy, Is.True, "DeepSeek remains independently present in Camp after switch.");

            _expedition.StartComputeTide("exp_test_camp");
            yield return null;
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
            Assert.That(dsActor.gameObject.activeInHierarchy, Is.False);
            Assert.That(clActor.gameObject.activeInHierarchy, Is.False);
            Assert.That(_expedition.ActiveEnemies.Count, Is.EqualTo(7), "Expected 4 Meadow Slimes + 1 Ruins Elite + 2 Drones.");
        }

        [UnityTest]
        public IEnumerator FullExpeditionLoop_Mods_ZoneCollapse_PermanentBridge_BossVictory_AndAtomicSave()
        {
            _expedition.StartComputeTide("exp_m2_full_loop");
            yield return null;

            // 1. Meadow 404 Slimes: move into Meadow and clear with DeepSeek Q -> Mod Draft #1.
            _mover.TeleportTo(new Vector3(0f, 0.1f, -2f), Vector3.forward);
            _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            _encounter.BurstCinematic.CancelImmediate();
            _timeScale.ResetAll();

            // Finish any remaining Meadow Slimes to trigger Mod Draft #1.
            for (int i = 0; i < _expedition.ActiveEnemies.Count; i++)
            {
                IslandEnemyAgent e = _expedition.ActiveEnemies[i];
                if (e.Kind == IslandEnemyKind.Slime404 && e.IsAlive) e.ApplyDamage(9999, 0f, false);
            }

            yield return null;
            Assert.That(_expedition.IsModDraftOpen, Is.True);
            Assert.That(_expedition.PendingModChoices.Count, Is.EqualTo(3));
            Assert.That(_expedition.SelectPromptMod(0), Is.True);
            Assert.That(_expedition.RunState.Mods.Count, Is.EqualTo(1));

            // 2. Ruins Elite + Drift Drones: test REAL living-target FieldZone -> R ZoneCollapse, then clear -> permanently repairs Bridge + Mod Draft #2.
            Assert.That(_expedition.SaveData.BridgeRepaired, Is.False);
            IslandEnemyAgent elite = _expedition.ActiveEnemies.First(e => e.Kind == IslandEnemyKind.RuinElite && e.IsAlive);
            _mover.TeleportTo(elite.Position + Vector3.back * 3.0f + Vector3.up * 0.1f, Vector3.forward);
            yield return null;
            _encounter.SoftResetCombatState();
            _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            _encounter.BurstCinematic.CancelImmediate();
            _timeScale.ResetAll();
            ContextPayload zone = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(zone, Is.Not.Null);
            Assert.That(zone.Type, Is.EqualTo(PayloadType.FieldZone));
            Assert.That(_encounter.GetCollapsibleFieldZoneTargetCount(zone), Is.GreaterThanOrEqualTo(1));

            int eliteHpBeforeCollapse = elite.CurrentHp;
            HandoffResult collapse = _encounter.ExecuteHandoffR();
            Assert.That(collapse.Succeeded && collapse.ActionType == HandoffActionType.ZoneCollapse, Is.True);
            Assert.That(elite.CurrentHp, Is.LessThan(eliteHpBeforeCollapse), "Living-target ZoneCollapse must damage Ruins Elite.");
            _timeScale.ResetAll();

            for (int i = 0; i < _expedition.ActiveEnemies.Count; i++)
            {
                IslandEnemyAgent e = _expedition.ActiveEnemies[i];
                if (e.Kind != IslandEnemyKind.Slime404 && e.IsAlive) e.ApplyDamage(9999, 0f, false);
            }

            yield return null;
            Assert.That(_expedition.SaveData.BridgeRepaired, Is.True, "Clearing Ruins Elite must permanently repair the Bridge.");
            Assert.That(_expedition.IsModDraftOpen, Is.True);
            Assert.That(_expedition.SelectPromptMod(0), Is.True);
            Assert.That(_expedition.RunState.Mods.Count, Is.EqualTo(2));

            // 3. Tower Shrine -> guaranteed 3rd Prompt Mod.
            IslandWorldInteractable shrine = FindAllComps<IslandWorldInteractable>().Single(x => x.Kind == WorldInteractableKind.TowerModShrine);
            _expedition.TriggerInteractable(shrine);
            yield return null;
            Assert.That(_expedition.IsModDraftOpen, Is.True);
            Assert.That(_expedition.SelectPromptMod(0), Is.True);
            Assert.That(_expedition.RunState.Mods.Count, Is.EqualTo(3));

            // 4. Summit Boss -> engage & defeat -> Settlement + atomic save.json + Monument unlocked.
            _mover.TeleportTo(_encounter.Boss.transform.position - Vector3.forward * 5f + Vector3.up * 0.1f, Vector3.forward);
            yield return null;
            Assert.That(_expedition.BossEngaged, Is.True);

            _encounter.Boss.ApplyDamage(99999, 0f, false);
            yield return null;

            Assert.That(_expedition.IsSettlementOpen, Is.True);
            Assert.That(_expedition.SaveData.TotalCrystals, Is.EqualTo(200)); // 30 + 50 + 20 + 100
            Assert.That(_expedition.SaveData.BossMonumentUnlocked, Is.True);
            Assert.That(File.Exists(_tempSavePath), Is.True);
            Assert.That(File.Exists(_tempSavePath + ".tmp"), Is.False);

            // Idempotency check on reloaded save file.
            SaveData reloaded = SaveService.LoadOrCreate(_tempSavePath);
            Assert.That(reloaded.TotalCrystals, Is.EqualTo(200));
            Assert.That(reloaded.BridgeRepaired, Is.True);
            Assert.That(SaveService.TrySettleExpedition(reloaded, _expedition.RunState.LastSettlement), Is.False);

            // 5. Return to Camp -> Daily residents restored cleanly, Monument & Repaired Bridge active.
            _expedition.ConfirmSettlementAndReturnToCamp();
            yield return null;
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
            Assert.That(_possession.IsDailyActive, Is.True);
            Assert.That(_registry.FindById(CharacterIds.DeepSeek).gameObject.activeInHierarchy, Is.True);
            Assert.That(_registry.FindById(CharacterIds.Claude).gameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator PromptMods_WideGoldenWindowAndDoubleBreakpoint_ApplyLiveInCombat()
        {
            _expedition.StartComputeTide("exp_m2_mods");
            _expedition.RunState.Mods.AddMod(PromptModIds.WideGoldenWindow);
            _expedition.RunState.Mods.AddMod(PromptModIds.DoubleBreakpoint);
            yield return null;

            // Move to Meadow Slime and test WideGoldenWindow (50%-95% + extra +10 hit refund).
            IslandEnemyAgent target = _expedition.ActiveEnemies[0];
            _mover.TeleportTo(target.Position - Vector3.forward * 3.0f + Vector3.up * 0.1f, Vector3.forward);
            yield return null;

            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True); // 50 -> 35 Token
            // Advance ~1.38s (~55% maturity): normally NOT golden (<65%), MUST be golden with WideGoldenWindow (>=50%)!
            for (int i = 0; i < 83; i++) yield return null;

            HandoffResult r = _encounter.ExecuteHandoffR();
            Assert.That(r.Succeeded && r.IsGolden, Is.True, "WideGoldenWindow must turn 55% maturity into Golden Handoff.");
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(55), "35 + 10 (base golden) + 10 (WideGoldenWindow hit refund) = 55.");
            _timeScale.ResetAll();

            // Test DoubleBreakpoint: Claude E creates mark with max 10 stacks!
            IslandEnemyAgent elite = _expedition.ActiveEnemies.First(e => e.IsElite);
            _mover.TeleportTo(elite.Position - Vector3.forward * 2.5f + Vector3.up * 0.1f, Vector3.forward);
            yield return null;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            ContextPayload mark = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(mark, Is.Not.Null);
            Assert.That(mark.MaxRecordedHits, Is.EqualTo(10));
        }
    }
}
