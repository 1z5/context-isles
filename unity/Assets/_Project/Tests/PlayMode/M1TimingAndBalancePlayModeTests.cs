using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// Regression suite covering Codex M1 review findings:
    /// 1. F5 during local hitstop restores Animator playback speed.
    /// 2. Same-frame ChargeOrb expiry settles naturally before R handoff.
    /// 3. Claude E killing Boss does not attach a live TargetMark onto the defeated Boss.
    /// 4. Exact 450ms (27f), 500ms (30f), and 1000ms (60f) E holds map to Medium/Medium/High.
    /// 5. Default 2.8s Gold Telegraph (F8 -> 2.5s challenge), Two-Tier Break (Stagger vs OverloadBreak),
    ///    distance-aware Boss opener, and decoupled Golden vs Interrupt banner feedback.
    /// </summary>
    public sealed class M1TimingAndBalancePlayModeTests
    {
        private const float Step = 1f / 60f;

        private float _origStep;
        private Keyboard _keyboard;
        private Mouse _mouse;
        private InputSettings.BackgroundBehavior _prevBackground;
#if UNITY_EDITOR
        private InputSettings.EditorInputBehaviorInPlayMode _prevEditorInput;
#endif
        private CombatEncounterController _encounter;
        private CombatEventBus _bus;
        private BossHallucinationController _boss;
        private ThirdPersonMover _mover;
        private PartyCharacterSwitcher _switcher;
        private TimeScaleManager _timeScale;

        private static T FindComp<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator LoadCombatSandbox()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = Step;
            _prevBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            _prevEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();
            _mouse = InputSystem.AddDevice<Mouse>();
            _mouse.MakeCurrent();

            yield return SceneManager.LoadSceneAsync("CombatSandbox");
            for (int i = 0; i < 12; i++) yield return null;

            _encounter = FindComp<CombatEncounterController>();
            _bus = FindComp<CombatEventBus>();
            _boss = FindComp<BossHallucinationController>();
            _mover = FindComp<ThirdPersonMover>();
            _switcher = FindComp<PartyCharacterSwitcher>();
            _timeScale = FindComp<TimeScaleManager>();
            _boss.PauseAiForTest(true);
        }

        [TearDown]
        public void Cleanup()
        {
            if (_timeScale != null) _timeScale.ResetAll();
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            if (_mouse != null && _mouse.added) InputSystem.RemoveDevice(_mouse);
            InputSystem.settings.backgroundBehavior = _prevBackground;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = _prevEditorInput;
#endif
            Time.captureDeltaTime = _origStep;
        }

        private void SendInput(bool leftClick = false, params Key[] keys)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));
            InputSystem.QueueStateEvent(_mouse, leftClick ? new MouseState().WithButton(MouseButton.Left) : new MouseState());
        }

        private void PlaceNearBoss(float distance)
        {
            _mover.TeleportTo(_boss.transform.position - Vector3.forward * distance + Vector3.up * 0.05f, Vector3.forward);
        }

        [UnityTest]
        public IEnumerator F5DuringLocalHitstop_RestoresAnimatorPlaybackSpeed()
        {
            PlaceNearBoss(4.0f);
            yield return null;

            CharacterLocomotionAnimator loco = FindComp<CharacterLocomotionAnimator>();
            if (loco.BoundAnimator == null)
            {
                Assert.Pass("Clean clone without local Humanoid VRM; skipping Animator speed check.");
                yield break;
            }

            SendInput(leftClick: true);
            yield return null;
            SendInput();

            for (int i = 0; i < 36 && loco.BoundAnimator.speed != 0f; i++) yield return null;
            Assert.That(loco.BoundAnimator.speed, Is.EqualTo(0f), "Expected strike to enter local Animator hitstop.");

            SendInput(false, Key.F5);
            yield return null;
            SendInput(false, Key.W);
            for (int i = 0; i < 15; i++) yield return null;
            SendInput();

            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp));
            Assert.That(loco.BoundAnimator.speed, Is.EqualTo(1f), "F5 during hitstop must restore Animator.speed to 1.");
        }

        [UnityTest]
        public IEnumerator ChargeOrbAtExpiry_ResolvesNaturalDetonationBeforeSameFrameR()
        {
            PlaceNearBoss(4.0f);
            yield return null;

            int naturalDmg = 0;
            int handoffDmg = 0;
            _bus.HandoffExecuted += (_, d) => handoffDmg += d;
            _bus.DamagePopRequested += (_, d, kind) => { if (kind == DamagePopKind.NaturalDetonation) naturalDmg += d; };

            SendInput(false, Key.E);
            yield return null;
            SendInput();
            yield return null;

            ContextPayload payload = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(payload, Is.Not.Null);
            for (int i = 0; i < 156 && payload.IsActive && payload.RemainingTime > Step + 0.00001f; i++) yield return null;
            Assert.That(payload.IsActive && payload.RemainingTime > 0f && payload.RemainingTime <= Step + 0.00001f, Is.True);

            SendInput(false, Key.R);
            yield return null;
            SendInput();
            yield return null;

            Assert.That(naturalDmg, Is.GreaterThan(0), "Natural expiry must settle first on the expiry frame.");
            Assert.That(handoffDmg, Is.Zero, "R pressed on the exact expiry frame must not hijack natural detonation.");
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.DeepSeek));
        }

        [UnityTest]
        public IEnumerator ClaudeEKill_DoesNotLeaveLiveTargetMarkOnDefeatedBoss()
        {
            PlaceNearBoss(4.0f);
            yield return null;

            _boss.ApplyDamage(_boss.MaxHp - 1, 0f, false);
            _switcher.SwitchToIndex(1);
            yield return null;

            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            yield return null;

            Assert.That(_boss.IsDefeated, Is.True);
            Assert.That(_encounter.ContextManager.GetEligiblePayload(), Is.Null, "Killing Boss with Claude E must not create a TargetMark.");
        }

        [UnityTest]
        public IEnumerator InputSampler_Exact450ms_500ms_1000msHolds_ResolveExpectedEffortTiers()
        {
            yield return AssertExactHold(27, EffortTier.Medium);
            yield return AssertExactHold(30, EffortTier.Medium);
            yield return AssertExactHold(60, EffortTier.High);
        }

        private IEnumerator AssertExactHold(int frames, EffortTier expected)
        {
            var sampler = new CombatInputSampler(new CombatInputBuffer());
            SendInput(false, Key.E);
            yield return null;
            sampler.Sample(0f, Step);
            Assert.That(sampler.IsHoldingSkill, Is.True);

            for (int i = 1; i < frames; i++)
            {
                yield return null;
                sampler.Sample(i * Step, Step);
            }

            SendInput();
            yield return null;
            CombatInputFrame released = sampler.Sample(frames * Step, Step);
            Assert.That(released.SkillReleased, Is.True);
            Assert.That(released.SkillTier, Is.EqualTo(expected), $"Hold of {frames} frames ({frames * Step:F4}s) should resolve to {expected}.");
        }

        [UnityTest]
        public IEnumerator TwoTierBreak_Default2800msGold_AndDecoupledGoldenBanner()
        {
            var banners = new List<string>();
            _bus.StatusBannerRequested += text => banners.Add(text);

            Assert.That(_boss.GoldTelegraphDurationSeconds, Is.EqualTo(CombatBalanceDefaults.BossGoldTelegraphDefaultSeconds).Within(0.01f));
            Assert.That(_boss.ToggleGoldTelegraphDuration(), Is.EqualTo(CombatBalanceDefaults.BossGoldTelegraphChallengeSeconds).Within(0.01f));
            Assert.That(_boss.ToggleGoldTelegraphDuration(), Is.EqualTo(CombatBalanceDefaults.BossGoldTelegraphDefaultSeconds).Within(0.01f));

            // 1. Late Golden Handoff when Boss is NOT in Gold Telegraph -> Golden banner must NOT claim Gold interrupt.
            PlaceNearBoss(3.5f);
            yield return null;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            for (int i = 0; i < 115; i++) yield return null;

            banners.Clear();
            HandoffResult nonInterruptGolden = _encounter.ExecuteHandoffR();
            Assert.That(nonInterruptGolden.Succeeded && nonInterruptGolden.IsGolden && !nonInterruptGolden.InterruptedBoss, Is.True);
            Assert.That(banners.Any(b => b.Contains("黄金接力") && !b.Contains("打断金光")), Is.True,
                $"Expected non-interrupt golden banner, got: {string.Join(" | ", banners)}");
            _timeScale.ResetAll();

            // 2. Regular toughness depletion triggers Stagger (2.5s / 1.25x), NOT OverloadBreak.
            _encounter.ResetEncounter();
            yield return null;
            _boss.ApplyDamage(10, _boss.MaxToughness, interruptGoldTelegraph: false);
            Assert.That(_boss.IsBroken, Is.True);
            Assert.That(_boss.CurrentBreakKind, Is.EqualTo(BossBreakKind.Stagger));

            int hpBeforeStaggerQ = _boss.CurrentHp;
            _encounter.TokenPool.GainFromNormalSwing(3);
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            Assert.That(hpBeforeStaggerQ - _boss.CurrentHp, Is.EqualTo(CombatDamageCalculator.ComputeBurstQDamage(CharacterIds.DeepSeek, BossBreakKind.Stagger)));
        }

        [UnityTest]
        public IEnumerator DistanceAwareBoss_GapClosesBeforeRedSlam_PressuringStationaryRangedPlayer()
        {
            _encounter.ResetEncounter();
            _boss.PauseAiForTest(false);
            yield return null;

            int hpStart = _encounter.PlayerHp;
            // Player stands completely still at spawn (~11.5m from Boss); within ~2.5s Boss should gap-close and land Red Slam.
            for (int i = 0; i < 170 && _encounter.PlayerHp == hpStart; i++) yield return null;

            Assert.That(_encounter.PlayerHp, Is.LessThan(hpStart),
                "Boss opener must gap-close into Red Slam so a stationary ranged player cannot ignore mechanics for 0 damage.");
        }
    }
}
