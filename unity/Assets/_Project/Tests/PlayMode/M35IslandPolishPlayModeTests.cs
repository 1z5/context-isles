using System;
using System.Collections;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Progression;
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
    /// Permanent M3.5 MainIsland regression suite locking down every P0/P1 finding from the 2ea62b4 gameplay review:
    /// walkable multi-lane ramps (no jump), 3D vertical combat isolation, no camp-to-Boss teleport or empty-field ghost hit,
    /// unified modal/cinematic input pausing, out-of-combat Token regen, save write-protection & failure recovery,
    /// second-run shortcut compass, and clean Camp UI hiding the bottom combat cluster.
    /// </summary>
    public sealed class M35IslandPolishPlayModeTests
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
        private ThirdPersonMover _mover;
        private BossHallucinationController _boss;
        private TimeScaleManager _timeScale;
        private IslandWorldInteractable _shrine;
        private IslandWorldInteractable _anchor;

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

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_m35_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _savePath = Path.Combine(_tempDir, "save.json");

            yield return SceneManager.LoadSceneAsync("MainIsland");
            for (int i = 0; i < 12; i++) yield return null;

            _encounter = FindSingle<CombatEncounterController>();
            _expedition = FindSingle<MainIslandExpeditionController>();
            _combatHud = FindSingle<CombatHudController>();
            _mover = FindSingle<ThirdPersonMover>();
            _boss = _encounter.Boss;
            _timeScale = FindSingle<TimeScaleManager>();
            _expedition.OverrideSavePathForTest(_savePath);
            _shrine = FindAll<IslandWorldInteractable>().Single(x => x.Kind == WorldInteractableKind.TowerModShrine);
            _anchor = FindAll<IslandWorldInteractable>().Single(x => x.Kind == WorldInteractableKind.TideAnchor);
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

        private IEnumerator WalkRampNoJump(string label, Vector3 start, Vector3 goal, float lateralOffset = 0f)
        {
            Vector3 right = Vector3.Cross(Vector3.up, goal - start).normalized;
            Vector3 a = start + right * lateralOffset;
            Vector3 g = goal + right * lateralOffset;
            _mover.TeleportTo(a + Vector3.up * 0.09f, g - a);
            _mover.SetExternalInputOverride(true, Vector2.zero);
            for (int i = 0; i < 9; i++) yield return null;

            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < 280; i++)
            {
                Vector3 delta = g - PlayerPos;
                delta.y = 0f;
                if (delta.magnitude < 0.35f)
                {
                    bestDist = delta.magnitude;
                    break;
                }

                Vector3 fwd = Camera.main.transform.forward; fwd.y = 0f; fwd.Normalize();
                Vector3 lat = Vector3.Cross(Vector3.up, fwd);
                Vector2 move = new Vector2(Vector3.Dot(lat, delta), Vector3.Dot(fwd, delta)).normalized;
                _mover.SetExternalInputOverride(true, move);
                bestDist = Mathf.Min(bestDist, delta.magnitude);
                yield return null;
            }

            _mover.SetExternalInputOverride(true, Vector2.zero);
            Assert.That(bestDist, Is.LessThan(0.55f), $"{label} (lane {lateralOffset:F1}m) blocked at {PlayerPos:F2}, goal={g:F1}");
            Assert.That(Mathf.Abs(PlayerPos.y - g.y), Is.LessThan(0.55f), $"{label} (lane {lateralOffset:F1}m) height mismatch at {PlayerPos:F2}, goal={g:F1}");
        }

        [UnityTest]
        public IEnumerator Ramp_CampToMeadow_WalkableDownAndUp()
        {
            yield return WalkRampNoJump("Camp->Meadow", new Vector3(9f, 8f, -24.5f), new Vector3(9f, 0f, -5.5f));
            yield return WalkRampNoJump("Meadow->Camp", new Vector3(9f, 0f, -5.5f), new Vector3(9f, 8f, -24.5f));
        }

        [UnityTest]
        public IEnumerator Ramp_MeadowToRuins_WalkableAcrossLanes()
        {
            var start = new Vector3(-16.5f, 0f, -6.5f);
            var goal = new Vector3(-16.5f, 4f, 6.2f);
            foreach (float lane in new[] { -2f, -1f, 0f, 1f, 2f })
            {
                yield return WalkRampNoJump("Meadow->Ruins", start, goal, lane);
            }
        }

        [UnityTest]
        public IEnumerator Ramp_RuinsToTower_WalkableWithoutJump()
        {
            yield return WalkRampNoJump("Ruins->Tower", new Vector3(-18.2f, 4f, 22f), new Vector3(-6.8f, 9f, 22f));
        }

        [UnityTest]
        public IEnumerator Ramp_TowerToSummit_WalkableWithoutJump()
        {
            yield return WalkRampNoJump("Tower->Summit", new Vector3(0f, 9f, 28.5f), new Vector3(0f, 14f, 41.2f));
        }

        [UnityTest]
        public IEnumerator RangeBudgetActuallyApplies()
        {
            _expedition.StartComputeTide("exp_m35_range");
            yield return null;
            ICombatTarget t = _encounter.Targets.FindPrimaryTarget(PlayerPos, 2f);
            Assert.That(t, Is.Null, "No enemy within 2m in Camp; sleeping Boss must never be returned.");
        }

        [UnityTest]
        public IEnumerator CampRearCannotTeleportDirectlyToSleepingBoss()
        {
            _expedition.StartComputeTide("exp_m35_rear");
            _mover.TeleportTo(new Vector3(-9f, 8.05f, -44.0f), Vector3.forward);
            yield return null;
            Vector3 start = PlayerPos;
            SetKeys(Key.E); yield return null; SetKeys(); yield return null;
            SetKeys(Key.R); yield return null; SetKeys(); yield return null;
            Assert.That(Vector3.Distance(start, PlayerPos), Is.LessThan(20f), "R must never teleport from Camp to sleeping Summit Boss.");
            Assert.That(_expedition.BossEngaged, Is.False);
        }

        private IEnumerator FinishingQOnMeadow()
        {
            _expedition.StartComputeTide("exp_m35_finishq");
            yield return null;
            _mover.TeleportTo(new Vector3(0f, 0.1f, -2f), Vector3.forward);
            _encounter.TokenPool.GainFromNormalSwing(3);
            SetKeys(Key.Q); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.IsModDraftOpen, Is.True);
        }

        [UnityTest]
        public IEnumerator EmptyFieldMustNotDamageFarawayEnemy()
        {
            yield return FinishingQOnMeadow();
            float deadline = Time.realtimeSinceStartup + 3.0f;
            while (_expedition.IsBurstCinematicPlaying && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(_expedition.SelectPromptMod(0), Is.True);
            yield return null;

            ContextPayload zone = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(zone, Is.Not.Null);
            Assert.That(zone.Type, Is.EqualTo(PayloadType.FieldZone));
            Assert.That(_encounter.GetCollapsibleFieldZoneTargetCount(zone), Is.Zero,
                "Cleared Meadow FieldZone must report 0 eligible targets.");
            Assert.That(CombatHudController.FormatFieldZonePrompt(0), Does.Not.Contain("[R]"),
                "Empty FieldZone HUD prompt must not lure player into pressing R.");

            IslandEnemyAgent farDrone = _expedition.ActiveEnemies.First(e => e.Kind == IslandEnemyKind.DriftDrone && e.IsAlive);
            int beforeHp = farDrone.CurrentHp;
            Vector3 posBefore = PlayerPos;
            HandoffResult result = _encounter.ExecuteHandoffR();
            Assert.That(result.Succeeded, Is.False, "Empty FieldZone must not consume handoff or trigger recall.");
            Assert.That(Vector3.Distance(PlayerPos, posBefore), Is.LessThan(0.05f), "Empty FieldZone must never teleport player.");
            Assert.That(farDrone.CurrentHp, Is.EqualTo(beforeHp), "Empty FieldZone collapse must not hit distant Ruins drone.");
        }

        [UnityTest]
        public IEnumerator BridgeSeparatesPlayerFromSlimeMelee()
        {
            _expedition.SaveData.BridgeRepaired = true;
            SaveService.SaveAtomic(_savePath, _expedition.SaveData);
            _expedition.OverrideSavePathForTest(_savePath);
            _expedition.StartComputeTide("exp_m35_bridge");
            _mover.TeleportTo(new Vector3(0f, 8.8f, -2f), Vector3.forward);
            yield return null;
            for (int i = 0; i < 240; i++) yield return null;
            Assert.That(_encounter.PlayerHp, Is.EqualTo(_encounter.PlayerMaxHp), "Meadow slimes must not hit player standing on the repaired bridge.");
        }

        [UnityTest]
        public IEnumerator CrossFloorContactDoesNotReachFromBelow()
        {
            _expedition.StartComputeTide("exp_m35_vertical");
            yield return null;
            IslandEnemyAgent slime = _expedition.ActiveEnemies.First(x => x.Kind == IslandEnemyKind.Slime404);
            bool hit = _encounter.ResolveEnemyHazard(9211, PlayerPos - Vector3.up * 8.6f, 3f, false, 55);
            Assert.That(hit, Is.False);
            Assert.That(_encounter.Targets.FindPrimaryTarget(slime.Position + Vector3.up * 8.6f, 2f), Is.Null);
        }

        [UnityTest]
        public IEnumerator FarFromActiveEnemiesCanRegen()
        {
            _expedition.StartComputeTide("exp_m35_regen");
            yield return null;
            Assert.That(_encounter.TokenPool.TrySpend(45), Is.True);
            for (int i = 0; i < 240; i++) yield return null;
            Assert.That(_encounter.TokenPool.Current, Is.GreaterThan(5), "Player far from any aggroed enemy must regenerate Token.");
        }

        [UnityTest]
        public IEnumerator CannotBlindPickDuringCinematic()
        {
            yield return FinishingQOnMeadow();
            Assert.That(_expedition.IsBurstCinematicPlaying, Is.True);
            SetKeys(Key.Digit2); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.RunState.Mods.Count, Is.Zero, "Mod draft hotkey must be ignored while Burst cinematic hides modal.");
            Assert.That(_expedition.IsModDraftOpen, Is.True);
        }

        [UnityTest]
        public IEnumerator VisibleDraftAcceptsThirdChoice()
        {
            yield return FinishingQOnMeadow();
            float deadline = Time.realtimeSinceStartup + 3.0f;
            while (_expedition.IsBurstCinematicPlaying && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(_expedition.IsBurstCinematicPlaying, Is.False);
            Assert.That(_expedition.IsModDraftOpen, Is.True);
            SetKeys(Key.Digit3); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.RunState.Mods.Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TowerDraftDigitDoesNotChangeParty()
        {
            _expedition.StartComputeTide("exp_m35_draftkey");
            _mover.TeleportTo(_shrine.transform.position + Vector3.back * 2f, Vector3.forward);
            yield return null;
            SetKeys(Key.F); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.IsModDraftOpen, Is.True);
            string before = _encounter.ActiveCharacterId;
            SetKeys(Key.Digit2); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.RunState.Mods.Count, Is.EqualTo(1));
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(before), "Pressing 2 in Mod Draft must not swap active character.");
        }

        [UnityTest]
        public IEnumerator DraftPreventsJumpDodge()
        {
            _expedition.StartComputeTide("exp_m35_draftjump");
            _mover.TeleportTo(_shrine.transform.position + Vector3.back * 2f, Vector3.forward);
            for (int i = 0; i < 10; i++) yield return null;
            SetKeys(Key.F); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.IsModDraftOpen && _encounter.IsInputPausedForUi, Is.True);
            Vector3 initial = PlayerPos;
            SetKeys(Key.Space, Key.LeftShift); yield return null; SetKeys();
            for (int i = 0; i < 16; i++) yield return null;
            Assert.That(Vector3.Distance(PlayerPos, initial), Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator DraftPreventsWalkAfterAttackLock()
        {
            _expedition.StartComputeTide("exp_m35_draftwalk");
            IslandEnemyAgent slime = _expedition.ActiveEnemies.First(e => e.Kind == IslandEnemyKind.Slime404 && e.IsAlive);
            _mover.TeleportTo(slime.Position + Vector3.back * 2.4f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 10; i++) yield return null;

            // Start a real normal swing against a live Meadow slime, then open Mod Draft before strike resolves.
            Assert.That(_encounter.TriggerNormalAttack(), Is.True, "Expected real normal attack to initiate against Meadow slime.");
            Assert.That(_encounter.HasPendingNormalStrike, Is.True);
            for (int i = 0; i < _expedition.ActiveEnemies.Count; i++)
            {
                IslandEnemyAgent e = _expedition.ActiveEnemies[i];
                if (e.Kind == IslandEnemyKind.Slime404 && e.IsAlive) e.ApplyDamage(9999, 0f, false);
            }

            yield return null;
            Assert.That(_expedition.IsModDraftOpen && _encounter.IsInputPausedForUi, Is.True);
            Assert.That(_encounter.HasPendingNormalStrike, Is.False, "Opening Mod Draft must cancel pending normal strike.");
            Vector3 initial = PlayerPos;
            SetKeys(Key.D);
            for (int i = 0; i < 65; i++) yield return null;
            SetKeys();
            Assert.That(Vector3.Distance(PlayerPos, initial), Is.LessThan(0.05f));
        }

        [UnityTest]
        public IEnumerator DraftPausesBossAfterRetreat()
        {
            _expedition.StartComputeTide("exp_m35_draftboss");
            _mover.TeleportTo(_boss.Position - Vector3.forward * 6f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.BossEngaged, Is.True);
            _mover.TeleportTo(_shrine.transform.position + Vector3.back * 2f, Vector3.forward);
            yield return null;
            SetKeys(Key.F); yield return null; SetKeys(); yield return null;
            Assert.That(_expedition.IsModDraftOpen, Is.True);
            Vector3 frozenPos = _boss.Position;
            int frozenAttackId = _boss.LastAttackInstanceId;
            for (int i = 0; i < 240; i++) yield return null;
            Assert.That(Vector3.Distance(_boss.Position, frozenPos), Is.LessThan(0.01f));
            Assert.That(_boss.LastAttackInstanceId, Is.EqualTo(frozenAttackId));
        }

        [UnityTest]
        public IEnumerator UnsupportedSaveIsPreserved()
        {
            const string futurePayload = "{\"schema_version\":9999,\"total_crystals\":5000}";
            File.WriteAllText(_savePath, futurePayload);
            _expedition.OverrideSavePathForTest(_savePath);
            Assert.That(_expedition.IsSaveWriteProtected, Is.True);
            _expedition.StartComputeTide("exp_m35_future");
            yield return null;
            _expedition.TriggerInteractable(_anchor);
            yield return null;
            Assert.That(File.ReadAllText(_savePath), Is.EqualTo(futurePayload), "Future schema save must never be overwritten.");
            Assert.That(_expedition.IsSettlementOpen, Is.True);
        }

        [UnityTest]
        public IEnumerator WriteFailureDoesNotStrandSettlement()
        {
            string badPath = Path.Combine(_tempDir, "notdir", "save.json");
            File.WriteAllText(Path.GetDirectoryName(badPath), "regular file");
            _expedition.OverrideSavePathForTest(badPath);
            _expedition.StartComputeTide("exp_m35_writefail");
            yield return null;
            Assert.DoesNotThrow(() => _expedition.TriggerInteractable(_anchor));
            Assert.That(_expedition.IsSettlementOpen, Is.True, "Settlement modal must still open on save write failure.");
            Assert.That(_expedition.HasUnsavedSettlement, Is.True);
            Assert.That(_expedition.LastSaveError, Is.Not.Empty);
        }

        [UnityTest]
        public IEnumerator DefeatAndReturnDoesNotUnlockVictory()
        {
            _expedition.StartComputeTide("exp_m35_defeat");
            yield return null;
            _encounter.ResolveEnemyHazard(3678, PlayerPos, 8f, false, 2100);
            yield return null;
            Assert.That(_expedition.IsSettlementOpen, Is.True);
            SetKeys(Key.Enter); yield return null; SetKeys(); yield return null;
            SaveData s = SaveService.LoadOrCreate(_savePath);
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
            Assert.That(s.TotalClears, Is.Zero);
            Assert.That(s.TotalExpeditions, Is.EqualTo(1));
            Assert.That(s.BossMonumentUnlocked, Is.False);
        }

        [UnityTest]
        public IEnumerator SecondRunShortcutCompassPointsToSummitAfterShrine()
        {
            _expedition.SaveData.BridgeRepaired = true;
            SaveService.SaveAtomic(_savePath, _expedition.SaveData);
            _expedition.OverrideSavePathForTest(_savePath);
            _expedition.StartComputeTide("exp_m35_shortcut");
            yield return null;

            string choiceMsg = _expedition.GetCurrentObjectiveText(out _);
            Assert.That(choiceMsg, Does.Contain("双路线可选"));

            _expedition.TriggerInteractable(_shrine);
            yield return null;
            Assert.That(_expedition.SelectPromptMod(0), Is.True);
            string postShrineMsg = _expedition.GetCurrentObjectiveText(out Vector3 targetPos);
            Assert.That(postShrineMsg, Does.Contain("栈顶"));
            Assert.That(Vector3.Distance(targetPos, _boss.transform.position), Is.LessThan(1.0f));
        }

        [UnityTest]
        public IEnumerator CampCasualHidesCombatClusterAndTideRestoresIt()
        {
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
            Assert.That(_combatHud.IsCombatClusterVisible, Is.False, "Camp mode must hide bottom combat HUD cluster.");
            _expedition.StartComputeTide("exp_m35_hud");
            yield return null;
            Assert.That(_combatHud.IsCombatClusterVisible, Is.True, "Compute Tide must show bottom combat HUD cluster.");
        }
    }
}
