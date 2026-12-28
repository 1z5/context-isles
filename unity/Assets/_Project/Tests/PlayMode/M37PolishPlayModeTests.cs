using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Save;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// M3.7 real-input PlayMode regression suite locking down every finding from the 594daf4 deep review:
    /// 1. Continuous walk Meadow -> Ruins + real Key.R must NOT recall ~22m back into an empty Meadow FieldZone.
    /// 2. Living-target FieldZone at Ruins DOES advertise [R] and execute ZoneCollapse with pull & damage.
    /// 3. DeepSeek Q burst cinematic ignores early mid-cutscene Key.R (no Claude photobomb) while smoothly executing
    ///    a Key.R buffered in the final 150ms right after the cinematic ends.
    /// 4. Bridge repair save failure honestly reports disk failure, tracks pending retryable state, and retries cleanly;
    ///    write-protected future saves never offer disk retry and remain byte-identical.
    /// 5. DeepSeek Skill E rejects out-of-range targets (16m) without spending Token and reliably hits stationary Boss at 14m.
    /// 6. MainIsland HUD collapses keybind wall & [F8] badge by default and toggles cleanly via [H].
    /// </summary>
    public sealed class M37PolishPlayModeTests
    {
        private string _tempDir;
        private string _savePath;
        private float _origStep;
        private Keyboard _kb;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;

        private CombatEncounterController _encounter;
        private MainIslandExpeditionController _expedition;
        private CombatHudController _combatHud;
        private CombatEventBus _bus;
        private ThirdPersonMover _mover;
        private BossHallucinationController _boss;
        private TimeScaleManager _timeScale;

        private Vector3 PlayerPos => _mover.transform.position;

        private static T[] FindAll<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();

        private static T FindSingle<T>() where T : Component => FindAll<T>().Single();

        [UnitySetUp]
        public IEnumerator Setup()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _origBg = InputSystem.settings.backgroundBehavior;
            _origEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>();
            _kb.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_m37_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _savePath = Path.Combine(_tempDir, "save.json");

            yield return SceneManager.LoadSceneAsync("MainIsland");
            for (int i = 0; i < 12; i++) yield return null;

            _encounter = FindSingle<CombatEncounterController>();
            _expedition = FindSingle<MainIslandExpeditionController>();
            _combatHud = FindSingle<CombatHudController>();
            _bus = FindSingle<CombatEventBus>();
            _mover = FindSingle<ThirdPersonMover>();
            _boss = _encounter.Boss;
            _timeScale = FindSingle<TimeScaleManager>();
            _expedition.OverrideSavePathForTest(_savePath);
            yield return null;
        }

        [TearDown]
        public void Teardown()
        {
            if (_timeScale != null) _timeScale.ResetAll();
            if (_kb != null && _kb.added) InputSystem.RemoveDevice(_kb);
            InputSystem.settings.backgroundBehavior = _origBg;
            InputSystem.settings.editorInputBehaviorInPlayMode = _origEditorInput;
            Time.captureDeltaTime = _origStep;
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        private void SetKeys(params Key[] keys) => InputSystem.QueueStateEvent(_kb, new KeyboardState(keys));

        private IEnumerator WalkToward(Vector3 goal, int maxFrames = 320, float stopDistance = 0.6f)
        {
            for (int i = 0; i < maxFrames; i++)
            {
                Vector3 delta = goal - PlayerPos;
                delta.y = 0f;
                if (delta.magnitude <= stopDistance) break;

                Vector3 fwd = Camera.main.transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 lat = Vector3.Cross(Vector3.up, fwd);
                Vector2 move = new Vector2(Vector3.Dot(lat, delta), Vector3.Dot(fwd, delta)).normalized;
                _mover.SetExternalInputOverride(true, move);
                yield return null;
            }

            _mover.SetExternalInputOverride(false);
        }

        [UnityTest]
        public IEnumerator RuinsEntryPressR_AfterMeadowQClear_DoesNotRecallToMeadow()
        {
            _expedition.StartComputeTide("exp_m37_recall");
            yield return null;

            // 1. Clear Meadow from west clearing with real Key.Q -> creates 7s FieldZone in Meadow and opens Mod Draft #1.
            _mover.TeleportTo(new Vector3(-4.5f, 0.1f, -3.5f), Vector3.right);
            _encounter.TokenPool.GainFromNormalSwing(3);
            yield return null;
            SetKeys(Key.Q); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.IsModDraftOpen, Is.True);

            float deadline = Time.realtimeSinceStartup + 3.0f;
            while (_expedition.IsBurstCinematicPlaying && Time.realtimeSinceStartup < deadline) yield return null;

            SetKeys(Key.Digit1); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.IsModDraftOpen, Is.False);

            // 2. Continuously walk (no teleport!) from Meadow up the ramp to the Ruins entrance while FieldZone is still alive.
            yield return WalkToward(new Vector3(-16.5f, 0f, -6.5f), maxFrames: 200, stopDistance: 0.8f);
            yield return WalkToward(new Vector3(-16.5f, 4f, 6.2f), maxFrames: 260, stopDistance: 0.8f);
            for (int i = 0; i < 15; i++) yield return null; // settle walking momentum before sampling R displacement
            Assert.That(PlayerPos.y, Is.GreaterThan(3.5f), "Expected player to reach Ruins upper plateau.");

            ContextPayload activeZone = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(activeZone, Is.Not.Null, "Meadow FieldZone should still be active upon reaching Ruins entrance.");
            Assert.That(activeZone.Type, Is.EqualTo(PayloadType.FieldZone));
            Assert.That(_encounter.GetCollapsibleFieldZoneTargetCount(activeZone), Is.Zero);
            Assert.That(CombatHudController.FormatFieldZonePrompt(0), Does.Not.Contain("[R]"));

            // 3. Press real Key.R at Ruins entrance -> must stay at Ruins (no ~22m recall to Meadow) & keep DeepSeek active.
            Vector3 beforeR = PlayerPos;
            string charBeforeR = _encounter.ActiveCharacterId;
            SetKeys(Key.R); yield return null; SetKeys();
            for (int i = 0; i < 6; i++) yield return null;

            Assert.That(Vector3.Distance(PlayerPos, beforeR), Is.LessThan(0.05f),
                $"Pressing R at Ruins entrance recalled player from {beforeR:F2} to {PlayerPos:F2}.");
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(charBeforeR));
        }

        [UnityTest]
        public IEnumerator LivingRuinsFieldZone_AdvertisesCollapse_AndDamagesTargetsOnRealKeyR()
        {
            // Keep scaled deltaTime aligned with real unscaledDeltaTime while waiting out the 0.95s burst cinematic.
            Time.captureDeltaTime = 0f;
            _expedition.StartComputeTide("exp_m37_ruins_collapse");
            IslandEnemyAgent elite = _expedition.ActiveEnemies.First(e => e.IsElite && e.IsAlive);
            _mover.TeleportTo(elite.Position + Vector3.back * 3.5f + Vector3.up * 0.1f, Vector3.forward);
            _encounter.TokenPool.GainFromNormalSwing(3);
            yield return null;

            SetKeys(Key.Q); yield return null; SetKeys(); yield return null;
            float deadline = Time.realtimeSinceStartup + 3.0f;
            while (_expedition.IsBurstCinematicPlaying && Time.realtimeSinceStartup < deadline) yield return null;

            ContextPayload zone = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(zone, Is.Not.Null);
            Assert.That(zone.Type, Is.EqualTo(PayloadType.FieldZone));
            int count = _encounter.GetCollapsibleFieldZoneTargetCount(zone);
            Assert.That(count, Is.GreaterThanOrEqualTo(1));
            Assert.That(CombatHudController.FormatFieldZonePrompt(count), Does.Contain("[R]"));

            int eliteHpBefore = elite.CurrentHp;
            SetKeys(Key.R); yield return null; SetKeys();
            for (int i = 0; i < 4; i++) yield return null;

            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(elite.CurrentHp, Is.LessThan(eliteHpBefore));
        }

        [UnityTest]
        public IEnumerator DeepSeekBurstCinematic_BlocksEarlyR_AndExecutesTailBufferedR()
        {
            // Use natural real-time stepping so scaled FieldZone duration matches unscaled cinematic duration 1:1.
            Time.captureDeltaTime = 0f;
            int handoffCount = 0;
            _bus.HandoffExecuted += (_, __) => handoffCount++;

            _expedition.StartComputeTide("exp_m37_cutin_r");
            _mover.TeleportTo(_boss.Position + Vector3.back * 6.0f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.BossEngaged, Is.True);
            _boss.PauseAiForTest(true);
            _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60

            // Cast DeepSeek Q -> enters 0.95s unscaled burst cinematic.
            SetKeys(Key.Q); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.IsBurstCinematicPlaying, Is.True);
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.DeepSeek));
            int bossHpAfterQ = _boss.CurrentHp;

            // 1. Press R early (~0.18s into 0.95s cinematic) -> MUST be ignored; DeepSeek remains on stage.
            yield return WaitUnscaled(0.18f);
            SetKeys(Key.R); yield return null; SetKeys();
            yield return WaitUnscaled(0.24f); // now at ~0.42s, early buffer expired (0.15s window)

            Assert.That(_expedition.IsBurstCinematicPlaying, Is.True, "Cinematic should still be playing at ~0.42s.");
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.DeepSeek),
                "Early Key.R during DeepSeek Q cinematic must NOT swap Claude into the cut-in.");
            Assert.That(handoffCount, Is.Zero, "Blocked mid-cutscene R must not execute handoff during the cut-in.");
            Assert.That(_boss.CurrentHp, Is.EqualTo(bossHpAfterQ),
                "Blocked mid-cutscene R must not deal ZoneCollapse damage during the cut-in.");

            // 2. Press R near the tail (~0.87s into 0.95s cinematic, within 150ms buffer) -> executes cleanly right after end.
            yield return WaitUnscaled(0.45f); // ~0.87s
            SetKeys(Key.R); yield return null; SetKeys();

            float deadline = Time.realtimeSinceStartup + 2.0f;
            while (_expedition.IsBurstCinematicPlaying && Time.realtimeSinceStartup < deadline) yield return null;
            for (int i = 0; i < 4; i++) yield return null;

            Assert.That(_expedition.IsBurstCinematicPlaying, Is.False);
            Assert.That(handoffCount, Is.EqualTo(1), "Tail-buffered Key.R should execute exactly once right after cut-in.");
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude),
                "Tail-buffered Key.R pressed in final 150ms of cinematic should execute right after cut-in ends.");
            Assert.That(_boss.CurrentHp, Is.LessThan(bossHpAfterQ));
        }

        [UnityTest]
        public IEnumerator BridgeRepairSaveFailure_IsHonest_AndRetriesOnceDiskWritable()
        {
            var banners = new List<string>();
            _bus.StatusBannerRequested += msg => banners.Add(msg);

            string blocker = Path.Combine(_tempDir, "blocked_parent");
            File.WriteAllText(blocker, "file blocking directory");
            string blockedSavePath = Path.Combine(blocker, "save.json");
            _expedition.OverrideSavePathForTest(blockedSavePath);

            _expedition.StartComputeTide("exp_m37_bridge_fail");
            yield return null;

            // Defeat Ruins enemies -> bridge opens in-memory, disk write fails.
            for (int i = 0; i < _expedition.ActiveEnemies.Count; i++)
            {
                IslandEnemyAgent e = _expedition.ActiveEnemies[i];
                if (e.Kind != IslandEnemyKind.Slime404 && e.IsAlive) e.ApplyDamage(9999, 0f, false);
            }

            yield return null;
            Assert.That(_expedition.SaveData.BridgeRepaired, Is.True);
            Assert.That(_expedition.HasPendingUnsavedProgress, Is.True);
            Assert.That(_expedition.CanRetrySave, Is.True);
            Assert.That(_expedition.LastSaveError, Is.Not.Empty);
            Assert.That(banners.Any(b => b.Contains("断桥已永久修复")), Is.False,
                $"Save-failed bridge banner must not promise permanent repair: {string.Join(" | ", banners)}");
            Assert.That(banners.Any(b => b.Contains("尚未写入磁盘")), Is.True,
                $"Expected honest disk-failure banner, got: {string.Join(" | ", banners)}");

            // Remove the blocking regular file and create directory -> RetrySaveSettlement must succeed and persist BridgeRepaired.
            File.Delete(blocker);
            Directory.CreateDirectory(blocker);
            Assert.That(_expedition.RetrySaveSettlement(), Is.True);
            Assert.That(_expedition.HasPendingUnsavedProgress, Is.False);
            Assert.That(_expedition.LastSaveError, Is.Empty);
            Assert.That(SaveService.LoadOrCreate(blockedSavePath).BridgeRepaired, Is.True);
        }

        [UnityTest]
        public IEnumerator WriteProtectedFutureSave_BridgeRepairCannotRetry_AndFileStaysIntact()
        {
            var banners = new List<string>();
            _bus.StatusBannerRequested += msg => banners.Add(msg);

            const string futurePayload = "{\"schema_version\":9999,\"total_crystals\":7777}";
            File.WriteAllText(_savePath, futurePayload);
            _expedition.OverrideSavePathForTest(_savePath);
            _expedition.StartComputeTide("exp_m37_future_bridge");
            yield return null;

            for (int i = 0; i < _expedition.ActiveEnemies.Count; i++)
            {
                IslandEnemyAgent e = _expedition.ActiveEnemies[i];
                if (e.Kind != IslandEnemyKind.Slime404 && e.IsAlive) e.ApplyDamage(9999, 0f, false);
            }

            yield return null;
            Assert.That(_expedition.IsSaveWriteProtected, Is.True);
            Assert.That(_expedition.CanRetrySave, Is.False, "Write-protected future save must not present disk retry.");
            Assert.That(banners.Any(b => b.Contains("断桥已永久修复")), Is.False);
            Assert.That(banners.Any(b => b.Contains("写保护")), Is.True);
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(futurePayload));
        }

        [UnityTest]
        public IEnumerator DeepSeekSkillE_Rejects16mWithoutSpendingToken_AndHitsStationaryBossAt14m()
        {
            _expedition.StartComputeTide("exp_m37_erange");
            _mover.TeleportTo(_boss.Position + Vector3.back * 16.0f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.BossEngaged, Is.True);
            _boss.PauseAiForTest(true);

            // 16m exceeds 15m DeepSeekSkillMaxRange -> must cleanly refuse before spending Token.
            int tokenBefore = _encounter.TokenPool.Current;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.False, "DeepSeek E at 16m must reject before spending Token.");
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(tokenBefore));
            Assert.That(_encounter.ContextManager.GetEligiblePayload(), Is.Null);

            // Move to 14m -> must cast and detonate reliably onto stationary Boss.
            _mover.TeleportTo(_boss.Position + Vector3.back * 14.0f + Vector3.up * 0.1f, Vector3.forward);
            yield return null;
            int bossHpBefore = _boss.CurrentHp;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(tokenBefore - CombatBalanceDefaults.DeepSeekLow.TokenCost));

            for (int i = 0; i < 160; i++) yield return null; // 2.5s Low detonation
            Assert.That(_boss.CurrentHp, Is.LessThan(bossHpBefore),
                "DeepSeek E cast within 14m against a stationary Boss must land inside orb blast radius.");
        }

        [UnityTest]
        public IEnumerator MainIslandHud_DefaultsToCompactHeader_AndTogglesHelpWithH()
        {
            _expedition.StartComputeTide("exp_m37_hud_toggle");
            _mover.TeleportTo(_boss.Position + Vector3.back * 6.0f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.BossEngaged, Is.True);

            Assert.That(_combatHud.IsKeybindHelpExpanded, Is.False, "MainIsland keybind legend must start collapsed.");
            Assert.That(_combatHud.IsF8BadgeVisible, Is.False, "MainIsland [F8] debug badge must stay hidden until help expanded.");
            Assert.That(_combatHud.LeftColumnBottomY, Is.LessThan(80f));

            SetKeys(Key.H); yield return null; SetKeys(); yield return null;
            Assert.That(_combatHud.IsKeybindHelpExpanded, Is.True);
            Assert.That(_combatHud.IsF8BadgeVisible, Is.True);
            Assert.That(_combatHud.LeftColumnBottomY, Is.GreaterThan(180f));

            SetKeys(Key.H); yield return null; SetKeys(); yield return null;
            Assert.That(_combatHud.IsKeybindHelpExpanded, Is.False);
            Assert.That(_combatHud.IsF8BadgeVisible, Is.False);
        }

        private static IEnumerator WaitUnscaled(float seconds)
        {
            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < seconds) yield return null;
        }
    }
}
