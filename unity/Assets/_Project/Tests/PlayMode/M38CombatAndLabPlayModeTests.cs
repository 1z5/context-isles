using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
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
    /// M3.8 PlayMode verification locking down:
    /// 1. Summit Boss OOM Hardened Shell reduces unbroken normals to 60%, drops on OverloadBreak, and Golden Handoff
    ///    triggers the dedicated highlight overlay & gold-interrupt telemetry.
    /// 2. Zero-mod, zero-skill, zero-dodge pure Claude normal-attack spam can no longer beat Summit Boss for free.
    /// 3. Ruins Elite opens with a 2.8s Gold Charge on its first attack for natural E -> R onboarding.
    /// 4. Second run remembers zero-handoff clear in Camp dialogue and on the Repaired Shortcut Bridge.
    /// 5. [F7] Experimental Lab cleanly exercises DeepThink slow-mo (>=0.05f), Claude Context Overflow detonation,
    ///    and Boss Prompt Injection while defaulting to Off.
    /// </summary>
    public sealed class M38CombatAndLabPlayModeTests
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
        private PartyCharacterSwitcher _switcher;
        private ThirdPersonMover _mover;
        private BossHallucinationController _boss;
        private TimeScaleManager _timeScale;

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

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_m38_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _savePath = Path.Combine(_tempDir, "save.json");

            yield return SceneManager.LoadSceneAsync("MainIsland");
            for (int i = 0; i < 12; i++) yield return null;

            _encounter = FindSingle<CombatEncounterController>();
            _expedition = FindSingle<MainIslandExpeditionController>();
            _combatHud = FindSingle<CombatHudController>();
            _bus = FindSingle<CombatEventBus>();
            _switcher = FindSingle<PartyCharacterSwitcher>();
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

        [UnityTest]
        public IEnumerator SummitBoss_HardenedShell_DropsOnGoldenInterrupt_AndTriggersHighlightAndTelemetry()
        {
            _expedition.StartComputeTide("exp_m38_shell");
            _mover.TeleportTo(_boss.Position + Vector3.back * 3.0f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.BossEngaged, Is.True);
            _boss.PauseAiForTest(true);
            Assert.That(_boss.HasHardenedShell, Is.True, "MainIsland Summit Boss must activate Hardened Shell.");

            // Unbroken normal swing by Claude deals reduced 60% damage against Hardened Shell (52 -> 31).
            _switcher.SwitchToIndex(1);
            yield return null;
            int hpBeforeNormal = _boss.CurrentHp;
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int f = 0; f < 20 && _encounter.HasPendingNormalStrike; f++) yield return null;
            int shellHit = hpBeforeNormal - _boss.CurrentHp;
            int fullNormal = CombatDamageCalculator.ComputeNormalSwingDamage(CharacterIds.Claude, 1, BossBreakKind.None);
            Assert.That(shellHit, Is.EqualTo(Mathf.RoundToInt(fullNormal * BossHardenedShellRules.UnbrokenNormalDamageMultiplier)));
            _timeScale.ResetAll();

            // DeepSeek E -> Golden Window R interrupts Boss Gold Charge -> OverloadBreak drops shell & fires highlight.
            _switcher.SwitchToIndex(0);
            yield return null;
            _boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 4.0f);
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Medium), Is.True);
            for (int i = 0; i < 135; i++) yield return null; // ~75% maturity -> Golden Window

            HandoffResult handoff = _encounter.ExecuteHandoffR();
            Assert.That(handoff.Succeeded && handoff.IsGolden && handoff.InterruptedBoss, Is.True);
            Assert.That(_boss.IsOverloadBroken, Is.True);
            Assert.That(_boss.HasHardenedShell, Is.False, "OverloadBreak must drop Hardened Shell.");
            Assert.That(_combatHud.IsGoldenHighlightActive, Is.True, "Golden Handoff must trigger HUD highlight overlay.");
            Assert.That(_expedition.RunState.GoldInterruptCount, Is.EqualTo(1));
            Assert.That(_expedition.RunState.GoldenHandoffCount, Is.EqualTo(1));
            Assert.That(_expedition.RunState.TotalHandoffCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SummitBoss_ZeroModZeroDodgePureNormalSpam_IsPunishedWithDefeat()
        {
            _expedition.StartComputeTide("exp_m38_anti_cheese");
            _switcher.SwitchToIndex(1); // Claude, 0 mods, 0 skills, 0 dodges
            _mover.TeleportTo(_boss.Position + Vector3.back * 3.0f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.BossEngaged, Is.True);

            // Simulate Codex's pure normal-attack-only player walking toward Boss and clicking LMB every ~0.24s.
            for (int frame = 0; frame < 1500 && !_expedition.IsSettlementOpen; frame++)
            {
                Vector3 toBoss = _boss.Position - _mover.transform.position;
                toBoss.y = 0f;
                if (toBoss.magnitude > 2.6f)
                {
                    Vector3 fwd = Camera.main.transform.forward; fwd.y = 0f; fwd.Normalize();
                    Vector3 lat = Vector3.Cross(Vector3.up, fwd);
                    _mover.SetExternalInputOverride(true, new Vector2(Vector3.Dot(lat, toBoss), Vector3.Dot(fwd, toBoss)).normalized);
                }
                else
                {
                    _mover.SetExternalInputOverride(true, Vector2.zero);
                }

                if (frame % 14 == 0 && !_encounter.HasPendingNormalStrike)
                {
                    _encounter.TriggerNormalAttack();
                }

                yield return null;
            }

            _mover.SetExternalInputOverride(false);
            Assert.That(_expedition.IsSettlementOpen, Is.True, "Fight should conclude within 25s.");
            Assert.That(_expedition.RunState.LastSettlement.Outcome, Is.EqualTo(ExpeditionOutcome.Defeat),
                $"Pure normal-attack spam with 0 mods & 0 dodge must not freely defeat Summit Boss (Boss HP left: {_boss.CurrentHp}).");
            Assert.That(_boss.IsAlive, Is.True);
        }

        [UnityTest]
        public IEnumerator RuinsElite_OpensWithGoldCharge_ForFirstHandoffOnboarding()
        {
            _expedition.StartComputeTide("exp_m38_ruins_gold");
            IslandEnemyAgent elite = _expedition.ActiveEnemies.First(e => e.IsElite && e.IsAlive);
            _mover.TeleportTo(elite.Position + Vector3.back * 3.5f + Vector3.up * 0.1f, Vector3.forward);
            yield return null;

            bool enteredGold = false;
            for (int i = 0; i < 180; i++)
            {
                if (elite.IsInGoldTelegraph)
                {
                    enteredGold = true;
                    break;
                }

                yield return null;
            }

            Assert.That(enteredGold, Is.True, "Ruins Elite should open with a Gold Charge telegraph on its first attack.");
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            HandoffResult interrupt = _encounter.ExecuteHandoffR();
            Assert.That(interrupt.Succeeded && interrupt.InterruptedBoss, Is.True);
            Assert.That(elite.CurrentBreakKind, Is.EqualTo(BossBreakKind.OverloadBreak));
        }

        [UnityTest]
        public IEnumerator SecondRun_RemembersZeroHandoffClear_InCampAndShortcutBridgeBanter()
        {
            var lines = new List<DialogueLine>();
            _bus.DialogueLineRequested += line => lines.Add(line);

            // Simulate Run 1 victory with 0 handoffs and Repaired Bridge.
            _expedition.StartComputeTide("exp_m38_run1_zero_handoff");
            for (int i = 0; i < _expedition.ActiveEnemies.Count; i++)
            {
                IslandEnemyAgent e = _expedition.ActiveEnemies[i];
                if (e.IsAlive) e.ApplyDamage(9999, 0f, false);
            }

            yield return null;
            if (_expedition.IsModDraftOpen) _expedition.SelectPromptMod(0);
            _mover.TeleportTo(_boss.Position + Vector3.back * 4.0f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            _boss.ApplyDamage(99999, 0f, false);
            yield return null;

            Assert.That(_expedition.IsSettlementOpen, Is.True);
            Assert.That(_expedition.RunState.LastSettlement.TotalHandoffCount, Is.Zero);
            lines.Clear();

            _expedition.ConfirmSettlementAndReturnToCamp();
            yield return null;
            Assert.That(lines.Any(l => l.Text.Contains("平 A")), Is.True,
                $"Expected zero-handoff Camp return tease, got: {string.Join(" | ", lines.Select(x => x.Text))}");

            // Start Run 2 and step onto the repaired Shortcut Bridge -> bridge tease fires!
            lines.Clear();
            _expedition.StartComputeTide("exp_m38_run2_bridge");
            Assert.That(_expedition.RepairedBridgePosition.HasValue, Is.True);
            _mover.TeleportTo(_expedition.RepairedBridgePosition.Value + Vector3.up * 0.6f, Vector3.forward);
            for (int i = 0; i < 4; i++) yield return null;

            Assert.That(lines.Any(l => l.Text.Contains("平 A") && l.Text.Contains("E→R")), Is.True,
                $"Expected zero-handoff Bridge shortcut tease, got: {string.Join(" | ", lines.Select(x => x.Text))}");
        }

        [UnityTest]
        public IEnumerator ExperimentalLab_DefaultsOff_AndExercisesDeepThinkOverflowAndPromptInjection()
        {
            _expedition.StartComputeTide("exp_m38_lab");
            _mover.TeleportTo(_boss.Position + Vector3.back * 4.5f + Vector3.up * 0.1f, Vector3.forward);
            for (int i = 0; i < 3; i++) yield return null;
            _boss.PauseAiForTest(true);

            // Defaults strictly Off.
            Assert.That(_encounter.Lab.Mode, Is.EqualTo(ExperimentalLabMode.Off));

            // 1. Press real F7 -> DeepThinkSlowMo: holding E as DeepSeek dilates time cleanly (>= 0.05f).
            SetKeys(Key.F7); yield return null; SetKeys(); yield return null;
            Assert.That(_encounter.Lab.Mode, Is.EqualTo(ExperimentalLabMode.DeepThinkSlowMo));

            SetKeys(Key.E);
            for (int i = 0; i < 6; i++) yield return null;
            Assert.That(_encounter.Lab.IsDeepThinkActive, Is.True);
            Assert.That(Time.timeScale, Is.InRange(0.05f, 0.25f));
            SetKeys();
            yield return null;
            _timeScale.ResetAll();

            // 2. ContextOverflow: accumulate 1,200 stored damage on Claude -> next Q detonates bonus +1,200.
            _encounter.Lab.SetMode(ExperimentalLabMode.ContextOverflow);
            _switcher.SwitchToIndex(1);
            yield return null;
            _encounter.Lab.OnDamageDealt(CharacterIds.Claude, 5000); // 25% = 1250 -> clamped to 1200 ready
            Assert.That(_encounter.Lab.Overflow.IsReady, Is.True);

            _encounter.TokenPool.ResetToBaseline();
            _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60
            int bossHpBeforeQ = _boss.CurrentHp;
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            int expectedBaseQ = CombatDamageCalculator.ComputeBurstQDamage(CharacterIds.Claude, BossBreakKind.None);
            Assert.That(bossHpBeforeQ - _boss.CurrentHp, Is.GreaterThanOrEqualTo(expectedBaseQ + 1200));
            Assert.That(_encounter.Lab.Overflow.StoredDamage, Is.Zero);
            _encounter.BurstCinematic.CancelImmediate();
            _timeScale.ResetAll();

            // 3. PromptInjection: Boss hit triggers 4s 2x cost / 2x damage state.
            _encounter.Lab.SetMode(ExperimentalLabMode.AllWithPromptInjection);
            _encounter.Lab.OnPlayerHitByBoss();
            Assert.That(_encounter.Lab.PromptInjection.IsCorrupted, Is.True);
            Assert.That(_encounter.Lab.ScaleSkillTokenCost(15), Is.EqualTo(30));
            Assert.That(_encounter.Lab.ScaleSkillDamage(100), Is.EqualTo(200));
        }
    }
}
