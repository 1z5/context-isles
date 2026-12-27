using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.CameraRig;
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
    /// Regression tests for the M1 frame-level combat audit fixes:
    /// 1. Remote R RefactorDetonate after 13m Boss blink teleports Claude beside Boss so immediate Q connects.
    /// 2. Claude normal lunge from 4.5m-6.0m evaluates reach on the strike frame (no pre-lunge whiff, no frame-0 freeze).
    /// 3. VFX primitive colliders disable immediately so same-frame LateUpdate camera cast never snaps inward.
    /// 4. F5 ResetEncounter cancels in-flight HomingMissiles so the reset Boss takes zero carryover damage.
    /// 5. Switching characters while holding E cancels the hold cleanly without firing the partner's skill.
    /// 6. Golden Handoff killing blow / break preserves dialogue priority and counts the killing golden handoff.
    /// </summary>
    public sealed class M1CombatAuditFixPlayModeTests
    {
        private float _origStep;
        private Keyboard _keyboard;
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
        private SimpleOrbitCameraRig _camera;

        private static T FindComp<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator LoadCombatSandbox()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _prevBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            _prevEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();

            yield return SceneManager.LoadSceneAsync("CombatSandbox");
            for (int i = 0; i < 12; i++) yield return null;

            _encounter = FindComp<CombatEncounterController>();
            _bus = FindComp<CombatEventBus>();
            _boss = FindComp<BossHallucinationController>();
            _mover = FindComp<ThirdPersonMover>();
            _switcher = FindComp<PartyCharacterSwitcher>();
            _timeScale = FindComp<TimeScaleManager>();
            _camera = FindComp<SimpleOrbitCameraRig>();
            _boss.PauseAiForTest(true);
        }

        [TearDown]
        public void Cleanup()
        {
            if (_timeScale != null) _timeScale.ResetAll();
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            InputSystem.settings.backgroundBehavior = _prevBackground;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = _prevEditorInput;
#endif
            Time.captureDeltaTime = _origStep;
        }

        private void PlacePlayer(Vector3 pos)
        {
            CharacterController cc = _mover.GetComponent<CharacterController>();
            cc.enabled = false;
            _mover.transform.SetPositionAndRotation(pos, Quaternion.identity);
            cc.enabled = true;
            Physics.SyncTransforms();
        }

        private void SetKeys(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        [UnityTest]
        public IEnumerator RemoteRefactorDetonate_AfterBossBlink_TeleportsClaudeToBossAndAllowsBurstQ()
        {
            PlacePlayer(new Vector3(0f, 0.05f, -6f));
            yield return null;

            // Perfect dodge -> 75 Token.
            Assert.That(_mover.TryTriggerDodgeProgrammatic(Vector3.right), Is.True);
            Assert.That(_encounter.ResolveBossAttackForTest(9501, _mover.transform.position, 4f, false), Is.False);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(75));
            _timeScale.ResetAll();

            // Cast DeepSeek Medium orb (-25 -> 50), then Boss blinks ~13m away and starts Gold Charge.
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Medium), Is.True);
            _boss.ForceBlinkForTest();
            float distAfterBlink = Vector2.Distance(
                new Vector2(_mover.transform.position.x, _mover.transform.position.z),
                new Vector2(_boss.transform.position.x, _boss.transform.position.z));
            Assert.That(distAfterBlink, Is.GreaterThanOrEqualTo(10f));

            _boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 4.0f);
            for (int i = 0; i < 135; i++) yield return null; // 75% maturity (golden)

            // R Refactor Detonate must teleport Claude next to Boss and let immediate Burst Q connect.
            HandoffResult r = _encounter.ExecuteHandoffR();
            Assert.That(r.Succeeded && r.IsGolden && r.InterruptedBoss, Is.True);
            Assert.That(_boss.IsBroken, Is.True);
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(60));
            _timeScale.ResetAll();

            float distAfterTeleport = Vector2.Distance(
                new Vector2(_mover.transform.position.x, _mover.transform.position.z),
                new Vector2(_boss.transform.position.x, _boss.transform.position.z));
            Assert.That(distAfterTeleport, Is.LessThanOrEqualTo(3.2f), $"Claude should teleport beside Boss, got {distAfterTeleport:F2}m.");
            Assert.That(_encounter.ExecuteBurstQ(), Is.True, "Burst Q must connect right after remote R Break.");
            Assert.That(_encounter.TokenPool.Current, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ClaudeNormalLunge_FromMidRange_HitsOnStrikeFrameWithoutFrameZeroFreeze()
        {
            _switcher.SwitchToIndex(1); // Claude
            PlacePlayer(_boss.transform.position - Vector3.forward * 5.2f + Vector3.up * 0.05f); // >4.4m reach, <=6.0m lunge range
            yield return null;

            CharacterLocomotionAnimator loco = _mover.GetComponent<CharacterLocomotionAnimator>();
            int hpBefore = _boss.CurrentHp;
            int tokenBefore = _encounter.TokenPool.Current;

            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            // Frame 0: hit must not have resolved yet, and Animator must NOT be frozen before the swing starts.
            Assert.That(_encounter.HasPendingNormalStrike, Is.True);
            Assert.That(_boss.CurrentHp, Is.EqualTo(hpBefore), "Damage should resolve at strike frame, not frame 0.");
            if (loco != null && loco.BoundAnimator != null)
            {
                Assert.That(loco.BoundAnimator.speed, Is.EqualTo(1f).Within(0.01f), "Animator must not hitstop-freeze on frame 0.");
            }

            for (int i = 0; i < 15 && _encounter.HasPendingNormalStrike; i++) yield return null;

            Assert.That(_encounter.HasPendingNormalStrike, Is.False);
            Assert.That(_encounter.LastNormalStrikeHit, Is.True, "Claude 5.2m attack should connect after 1.6m lunge.");
            Assert.That(hpBefore - _boss.CurrentHp, Is.EqualTo(CombatDamageCalculator.ComputeNormalSwingDamage(CharacterIds.Claude, 1, false)));
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(tokenBefore + CombatBalanceDefaults.NormalSwing1TokenGain));
        }

        [UnityTest]
        public IEnumerator VfxSpawnedOnCameraRay_DoesNotSnapCameraInwardOnSameFrame()
        {
            PlacePlayer(new Vector3(0f, 0.05f, -6f));
            _camera.SetExternalOrbit(true, yaw: 0f, pitch: 16f, distance: 4.8f);
            for (int i = 0; i < 5; i++) yield return null;

            Vector3 pivot = _mover.transform.position + new Vector3(0f, 1.32f, 0f);
            float distBefore = Vector3.Distance(_camera.transform.position, pivot);
            Assert.That(distBefore, Is.GreaterThan(4.2f));

            // Spawn large VFX primitives directly between player pivot and camera in the same frame before LateUpdate.
            Vector3 midpoint = Vector3.Lerp(pivot, _camera.transform.position, 0.5f);
            CombatVfxPrimitives.SpawnExpandingRing(midpoint, Color.cyan, 3.0f, 4.0f, 0.25f);
            CombatVfxPrimitives.SpawnSlashArc(midpoint, Quaternion.identity, Color.yellow, 2.5f, 0.20f);
            yield return null;

            float distAfter = Vector3.Distance(_camera.transform.position, pivot);
            Assert.That(distAfter, Is.EqualTo(distBefore).Within(0.08f),
                $"Same-frame VFX primitive snapped camera from {distBefore:F2}m to {distAfter:F2}m.");
        }

        [UnityTest]
        public IEnumerator F5Reset_CancelsInFlightHomingMissiles_SoResetBossTakesZeroCarryoverDamage()
        {
            _switcher.SwitchToIndex(1); // Claude
            PlacePlayer(_boss.transform.position - Vector3.forward * 2.4f + Vector3.up * 0.05f);
            yield return null;

            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            HandoffResult handoff = _encounter.ExecuteHandoffR();
            Assert.That(handoff.Succeeded && handoff.ActionType == HandoffActionType.HomingBarrage, Is.True);

            // Missiles are now mid-air; reset encounter via F5.
            yield return null;
            yield return null;
            SetKeys(Key.F5);
            yield return null;
            SetKeys();

            for (int i = 0; i < 90; i++) yield return null;
            Assert.That(_boss.CurrentHp, Is.EqualTo(_boss.MaxHp), "Cancelled missiles from previous encounter must not hit reset Boss.");
            Assert.That(_boss.CurrentToughness, Is.EqualTo(_boss.MaxToughness).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator HoldingE_ThenSwitchingCharacter_CancelsHoldWithoutCastingPartnerSkill()
        {
            PlacePlayer(_boss.transform.position - Vector3.forward * 3.5f + Vector3.up * 0.05f);
            yield return null;
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.DeepSeek));

            SetKeys(Key.E);
            yield return null;
            float start = Time.unscaledTime;
            double deadline = Time.realtimeSinceStartupAsDouble + 5.0;
            while (Time.unscaledTime - start < 0.55f && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(Time.unscaledTime - start, Is.GreaterThanOrEqualTo(0.55f), "Unscaled clock stalled while holding E.");
            Assert.That(_encounter.IsHoldingSkillE, Is.True);

            // Switch to Claude while still holding E, then release E.
            SetKeys(Key.E, Key.Digit2);
            yield return null;
            SetKeys();
            yield return null;
            yield return null;

            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_encounter.IsHoldingSkillE, Is.False);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(CombatBalanceDefaults.DefaultStartToken));
            Assert.That(_encounter.ContextManager.GetEligiblePayload(), Is.Null, "Cancelling E via character switch must not cast partner's skill.");
        }

        [UnityTest]
        public IEnumerator GoldenHandoffBreakAndKill_PreserveDialoguePriorityAndGoldenCount()
        {
            var dialogues = new List<DialogueLine>();
            _bus.DialogueLineRequested += line => dialogues.Add(line);

            PlacePlayer(_boss.transform.position - Vector3.forward * 3.5f + Vector3.up * 0.05f);
            yield return null;

            // 1. Golden Handoff breaking Gold Telegraph must emit a single GoldenHandoff line (no CharacterSwitch/BossBreak clobber).
            _boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 4.0f);
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Medium), Is.True);
            for (int i = 0; i < 135; i++) yield return null;

            dialogues.Clear();
            HandoffResult breakHandoff = _encounter.ExecuteHandoffR();
            Assert.That(breakHandoff.Succeeded && breakHandoff.IsGolden && breakHandoff.InterruptedBoss, Is.True);
            Assert.That(dialogues.Count, Is.EqualTo(1), "Expected one clean GoldenHandoff dialogue without same-frame overwrite.");
            _timeScale.ResetAll();

            // 2. Reset encounter, whittle Boss down to 50 HP, then finish Boss with a Golden Handoff.
            _encounter.ResetEncounter();
            yield return null;
            PlacePlayer(_boss.transform.position - Vector3.forward * 3.5f + Vector3.up * 0.05f);
            _boss.ApplyDamage(_boss.MaxHp - 50, 0f, false);

            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            for (int i = 0; i < 115; i++) yield return null; // Low 2.5s -> ~1.92s (~77% golden)

            dialogues.Clear();
            HandoffResult killHandoff = _encounter.ExecuteHandoffR();
            Assert.That(killHandoff.Succeeded && killHandoff.IsGolden, Is.True);
            Assert.That(_boss.IsDefeated, Is.True);
            Assert.That(dialogues.Count, Is.EqualTo(1), "Victory dialogue must not be overwritten by GoldenHandoff dialogue.");
            Assert.That(dialogues[0].Text, Does.Contain("黄金接力 1 次"), "Killing Golden Handoff must be counted before BossDefeated dialogue formats.");
        }
    }
}
