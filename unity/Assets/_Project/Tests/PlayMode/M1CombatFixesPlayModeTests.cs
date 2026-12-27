using System.Collections;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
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
    /// Regression tests for the M1 review fixes (range rules, blink, telegraph readability, real-input E hold,
    /// camera lock-on binding, F5 hard reset, Q not stealing handoff eligibility, combat animations).
    /// Several tests drive the real input layer through virtual Keyboard / Mouse devices.
    /// </summary>
    public sealed class M1CombatFixesPlayModeTests
    {
        private float _origStep;
        private Keyboard _keyboard;
        private Mouse _mouse;
        private InputSettings.BackgroundBehavior _prevBackground;
#if UNITY_EDITOR
        private InputSettings.EditorInputBehaviorInPlayMode _prevEditorInput;
#endif
        private CombatEncounterController _encounter;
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
            _mouse = InputSystem.AddDevice<Mouse>();
            _mouse.MakeCurrent();

            yield return SceneManager.LoadSceneAsync("CombatSandbox");
            for (int i = 0; i < 12; i++) yield return null;

            _encounter = FindComp<CombatEncounterController>();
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
            if (_mouse != null && _mouse.added) InputSystem.RemoveDevice(_mouse);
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

        private void PlaceNearBoss(float distance) => PlacePlayer(_boss.transform.position - Vector3.forward * distance + Vector3.up * 0.05f);

        private void SetKeys(params Key[] keys) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        private IEnumerator TapKey(Key key)
        {
            SetKeys(key);
            yield return null;
            SetKeys();
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClaudeSkillE_RejectsOutOfRangeWithoutSpendingToken_AndHitsInRange()
        {
            _switcher.SwitchToIndex(1);
            PlaceNearBoss(12f);
            yield return null;

            int hp = _boss.CurrentHp;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.False, "Claude E must not hit a Boss 12m away.");
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(50));
            Assert.That(_boss.CurrentHp, Is.EqualTo(hp));

            PlaceNearBoss(6f);
            yield return null;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(35));
            Assert.That(_boss.CurrentHp, Is.LessThan(hp));
        }

        [UnityTest]
        public IEnumerator NaturalOrbDetonation_HitsInsideBlastRadius_AndMissesAfterBossLeaves()
        {
            PlaceNearBoss(3.5f);
            yield return null;

            int hp = _boss.CurrentHp;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            for (int i = 0; i < 160; i++) yield return null; // Low orb: 2.5s
            Assert.That(hp - _boss.CurrentHp, Is.EqualTo(CombatDamageCalculator.ComputeNaturalOrbDetonationDamage(EffortTier.Low, 0, false)));

            hp = _boss.CurrentHp;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            _boss.transform.position = new Vector3(15f, 0f, 15f);
            for (int i = 0; i < 160; i++) yield return null;
            Assert.That(_boss.CurrentHp, Is.EqualTo(hp), "Orb fixed in place must miss a Boss that blinked away.");
        }

        [UnityTest]
        public IEnumerator BossBlink_AlwaysRepositionsFarFromPlayer_InsideArena()
        {
            Vector3[] playerSpots =
            {
                new Vector3(0f, 0.05f, -6f), new Vector3(0f, 0.05f, 0f), new Vector3(-16f, 0.05f, -16f),
                new Vector3(16f, 0.05f, 12f), new Vector3(-12f, 0.05f, 15f)
            };

            foreach (Vector3 spot in playerSpots)
            {
                PlacePlayer(spot);
                _boss.transform.position = new Vector3(0f, 0f, 8.5f);
                yield return null;
                Vector3 after = _boss.ForceBlinkForTest();
                float dist = Vector2.Distance(new Vector2(after.x, after.z), new Vector2(spot.x, spot.z));
                Assert.That(dist, Is.GreaterThanOrEqualTo(10f), $"Blink from player {spot} landed only {dist:F2}m away at {after}.");
                Assert.That(Mathf.Abs(after.x) <= 18.6f && Mathf.Abs(after.z) <= 18.6f, Is.True, $"Blink left arena: {after}.");
            }
        }

        [UnityTest]
        public IEnumerator Telegraphs_RingRadiusMatchesActualHazardRadius()
        {
            _boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph);
            yield return null;
            Assert.That(_boss.TelegraphRingRadius, Is.EqualTo(_boss.GoldBlastRadius).Within(0.01f));

            _boss.ForceTelegraphForTest(BossCombatState.RedSlamTelegraph);
            yield return null;
            Assert.That(_boss.TelegraphRingRadius, Is.EqualTo(_boss.RedSlamRadius).Within(0.01f));

            // Conservative answer #2 for Gold: standing outside the ring is genuinely safe.
            PlacePlayer(_boss.transform.position + new Vector3(0f, 0.05f, -(_boss.GoldBlastRadius + 1.5f)));
            yield return null;
            Assert.That(_encounter.ResolveBossAttackForTest(9101, _boss.transform.position, _boss.GoldBlastRadius, true), Is.False);
        }

        [UnityTest]
        public IEnumerator SkillEHold_UsesRealTime_DuringPerfectDodgeSlowMo_ThenRKeyHandsOff()
        {
            PlaceNearBoss(4f);
            yield return null;
            _timeScale.TriggerPerfectDodgeSlowMo(0.25f, 5f);
            yield return null;
            Assert.That(Time.timeScale, Is.LessThan(0.3f));

            SetKeys(Key.E);
            yield return null;
            float start = Time.unscaledTime;
            // Clean zero-VRM batch runs can exceed 5000 FPS, so guard with wall-clock timeout instead of frame count.
            double deadline = Time.realtimeSinceStartupAsDouble + 5.0;
            while (Time.unscaledTime - start < 0.7f && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(Time.unscaledTime - start, Is.GreaterThanOrEqualTo(0.7f), "Unscaled clock stalled before releasing E.");
            SetKeys();
            yield return null;
            yield return null;

            ContextPayload orb = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(orb, Is.Not.Null, "Releasing E should cast a DeepSeek orb.");
            Assert.That(orb.EffortTier, Is.EqualTo(EffortTier.Medium), "0.7s real hold during 0.25x slow-mo must be Medium, not Low.");
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(25));
            _timeScale.ResetAll();

            yield return TapKey(Key.R);
            Assert.That(_encounter.ContextManager.GetEligiblePayload(), Is.Null, "R key (buffered input) must consume the orb.");
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude));
        }

        [UnityTest]
        public IEnumerator SkillETap_PressAndReleaseWithinOneFrame_StillCastsLow()
        {
            PlaceNearBoss(4f);
            yield return null;
            SetKeys(Key.E);
            SetKeys();
            yield return null;
            yield return null;

            ContextPayload orb = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(orb, Is.Not.Null, "A same-frame tap must not be swallowed.");
            Assert.That(orb.EffortTier, Is.EqualTo(EffortTier.Low));
            Assert.That(_encounter.IsHoldingSkillE, Is.False);
        }

        [UnityTest]
        public IEnumerator MiddleMouse_DoesNotToggleLockOn_TabDoes()
        {
            Assert.That(_camera.IsTargetLocked, Is.False);
            InputSystem.QueueStateEvent(_mouse, new MouseState().WithButton(MouseButton.Middle));
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState());
            yield return null;
            Assert.That(_camera.IsTargetLocked, Is.False, "MMB is reserved for free-look drag.");

            yield return TapKey(Key.Tab);
            Assert.That(_camera.IsTargetLocked, Is.True);
        }

        [UnityTest]
        public IEnumerator F5_HardResetRestoresTokenToBaseline()
        {
            for (int i = 0; i < 4; i++) _encounter.TokenPool.GainFromNormalSwing(3);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(90));
            yield return TapKey(Key.F5);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(CombatBalanceDefaults.DefaultStartToken));
        }

        [UnityTest]
        public IEnumerator DeepSeekQ_DoesNotStealHandoffEligibilityFromActiveOrb()
        {
            PlaceNearBoss(4f);
            yield return null;
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            ContextPayload orb = _encounter.ContextManager.GetEligiblePayload();
            for (int i = 0; i < 3; i++) _encounter.TokenPool.GainFromNormalSwing(3);
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            Assert.That(_encounter.ContextManager.GetEligiblePayload(), Is.SameAs(orb));
        }

        [UnityTest]
        public IEnumerator NormalAttack_PlaysCharacterSpecificCombatAnimation_WhenLocalClipsExist()
        {
#if UNITY_EDITOR
            string clip = Path.Combine(Application.dataPath, "AssetsRestricted/FreeLicensed/Mixamo/Claude_Attack1.fbx");
            string vrm = Path.Combine(Application.dataPath, "AssetsRestricted/CommunityNC/DeepSeekChan/DeepSeek-chan.vrm");
            if (!File.Exists(clip) || !File.Exists(vrm))
            {
                Assert.Pass("Clean clone without local combat clips / VRM.");
                yield break;
            }
#endif
            CharacterLocomotionAnimator loco = _mover.GetComponent<CharacterLocomotionAnimator>();
            PlaceNearBoss(3f);
            yield return null;
            Assert.That(loco.HasCombatAnimations, Is.True, "Controller should expose combat states when clips exist.");

            _encounter.TriggerNormalAttack();
            yield return AssertEntersState(loco, "CastAttack");

            _switcher.SwitchToIndex(1);
            for (int i = 0; i < 90; i++) yield return null; // let the 1.25s combo window lapse so Claude starts at step 1
            Assert.That(loco.HasCombatAnimations, Is.True);
            _encounter.TriggerNormalAttack();
            yield return AssertEntersState(loco, "MeleeAttack1");
        }

        private static IEnumerator AssertEntersState(CharacterLocomotionAnimator loco, string stateName)
        {
            int hash = Animator.StringToHash(stateName);
            bool entered = false;
            for (int i = 0; i < 10 && !entered; i++)
            {
                yield return null;
                Animator a = loco.BoundAnimator;
                entered = a.GetCurrentAnimatorStateInfo(0).shortNameHash == hash
                    || (a.IsInTransition(0) && a.GetNextAnimatorStateInfo(0).shortNameHash == hash);
            }

            Assert.That(entered, Is.True, $"Animator did not enter '{stateName}'.");
        }
    }
}
