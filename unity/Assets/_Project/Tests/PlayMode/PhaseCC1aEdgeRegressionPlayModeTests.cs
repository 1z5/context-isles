using System;
using System.Collections;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Progression;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Companion;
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
    /// Integrates Codex's C1a independent edge-case repros plus dynamic side-by-side formation,
    /// daily Shift/RMB behavior, slope [F]/[G] HUD telemetry, and contextual dialogue verification.
    /// </summary>
    public sealed class PhaseCC1aEdgeRegressionPlayModeTests
    {
        private string _tempDir;
        private string _savePath;
        private float _origStep;
        private Keyboard _kb;
        private Mouse _mouse;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;

        private MainIslandExpeditionController _expedition;
        private CombatEncounterController _encounter;
        private CombatHudController _combatHud;
        private DailyCompanionHudOverlay _dailyHud;
        private SimpleOrbitCameraRig _cameraRig;
        private IslandResidentRegistry _registry;
        private DailyPossessionController _possession;
        private IslandCharacterActor _dsActor;
        private IslandCharacterActor _clActor;
        private TimeScaleManager _timeScale;
        private IslandWorldInteractable _tideAnchor;

        private static T FindSingle<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();

        private static T[] FindAll<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _origBg = InputSystem.settings.backgroundBehavior;
            _origEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("PhaseCC1aEdgeKb");
            _kb.MakeCurrent();
            _mouse = InputSystem.AddDevice<Mouse>("PhaseCC1aEdgeMouse");
            _mouse.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_c1a_edge_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _savePath = Path.Combine(_tempDir, "save.json");

            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 10; i++) yield return null;

            _expedition = FindSingle<MainIslandExpeditionController>();
            _encounter = FindSingle<CombatEncounterController>();
            _combatHud = FindSingle<CombatHudController>();
            _dailyHud = FindSingle<DailyCompanionHudOverlay>();
            _cameraRig = FindSingle<SimpleOrbitCameraRig>();
            _registry = FindSingle<IslandResidentRegistry>();
            _possession = FindSingle<DailyPossessionController>();
            _timeScale = FindSingle<TimeScaleManager>();
            _dsActor = _registry.FindById(CharacterIds.DeepSeek);
            _clActor = _registry.FindById(CharacterIds.Claude);
            _tideAnchor = FindAll<IslandWorldInteractable>().Single(x => x.Kind == WorldInteractableKind.TideAnchor);
            _expedition.OverrideSavePathForTest(_savePath);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_kb != null && _kb.added)
            {
                SetKeys();
                InputSystem.Update();
                InputSystem.RemoveDevice(_kb);
                _kb = null;
            }

            if (_mouse != null && _mouse.added)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState());
                InputSystem.Update();
                InputSystem.RemoveDevice(_mouse);
                _mouse = null;
            }

            if (_timeScale != null) _timeScale.ResetAll();
            InputSystem.settings.backgroundBehavior = _origBg;
            InputSystem.settings.editorInputBehaviorInPlayMode = _origEditorInput;
            Time.captureDeltaTime = _origStep;
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SoloSwitchInAir_OriginalActorLands_AndClaudeDoesNotReadMidAir()
        {
            yield return Frames(16);
            float y = _dsActor.transform.position.y;
            yield return PressKey(Key.Space);
            yield return Frames(13);
            Assert.That(_dsActor.transform.position.y - y, Is.GreaterThan(0.45f));

            yield return PressKey(Key.Digit2);
            yield return Frames(120);
            Assert.That(_dsActor.transform.position.y - y, Is.LessThan(0.12f));

            // Reverse direction: Claude leaves desk reading pose, jumps mid-air, switches to DeepSeek.
            // She must NOT hover reading in mid-air and must resume desk reading only after landing.
            float clGroundY = _clActor.transform.position.y;
            yield return PressKey(Key.Space);
            yield return Frames(10);
            Assert.That(_clActor.transform.position.y - clGroundY, Is.GreaterThan(0.35f));
            yield return PressKey(Key.Digit1);
            yield return Frames(1);
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False, "Airborne Claude must not read in mid-air.");

            yield return Frames(110);
            Assert.That(_clActor.transform.position.y - clGroundY, Is.LessThan(0.14f));
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True, "Claude resumes reading once landed beside desk.");

            // Run-out check: switching away while running decays NormalizedSpeed smoothly and stops cleanly.
            SetKeys(Key.W);
            yield return Frames(24);
            Vector3 switchPos = _dsActor.transform.position;
            yield return PressKey(Key.Digit2);
            SetKeys();
            Assert.That(_dsActor.Mover.NormalizedSpeed, Is.GreaterThan(0.05f), "Switched-away runner keeps smooth run-out speed.");
            yield return Frames(40);
            Assert.That(FlatDist(switchPos, _dsActor.transform.position), Is.LessThan(1.2f), "Run-out stops within short distance.");
            Assert.That(_dsActor.Mover.NormalizedSpeed, Is.LessThan(0.02f), "Run-out settles cleanly to idle.");
        }

        [UnityTest]
        public IEnumerator FollowingSwitch_NoUncommandedRejump()
        {
            yield return Pair();
            yield return PressKey(Key.Space);
            yield return Frames(2);
            yield return PressKey(Key.Digit2);
            yield return Frames(120);

            float y = _dsActor.transform.position.y;
            float maxY = y;
            yield return PressKey(Key.Digit1);
            for (int i = 0; i < 70; i++)
            {
                maxY = Mathf.Max(maxY, _dsActor.transform.position.y);
                yield return null;
            }

            Assert.That(maxY - y, Is.LessThan(0.12f));
        }

        [UnityTest]
        public IEnumerator DismissWhilePartnerIsFalling_MustLand()
        {
            yield return Pair();
            yield return PressKey(Key.Space);
            yield return Frames(11);
            yield return PressKey(Key.Digit2);
            yield return Frames(2);
            yield return PressKey(Key.G);
            yield return Frames(120);

            Assert.That(_possession.IsCompanionStrollActive, Is.False);
            Assert.That(_dsActor.transform.position.y, Is.LessThan(8.2f));
        }

        [UnityTest]
        public IEnumerator ReadingFirstSpace_StowsBookAndJumps_WithoutDoubleJump()
        {
            yield return PressKey(Key.Digit2);
            yield return Frames(30);
            Assert.That(_clActor.IsHoldingReadingPose, Is.True);

            float y = _clActor.transform.position.y;
            float maxY = y;
            int jumpEvents = 0;
            Action onJump = () => jumpEvents++;
            _clActor.Mover.Jumped += onJump;
            try
            {
                yield return PressKey(Key.Space);
                for (int i = 0; i < 12; i++)
                {
                    maxY = Mathf.Max(maxY, _clActor.transform.position.y);
                    yield return null;
                }

                // Second Space mid-air must NEVER double jump.
                yield return PressKey(Key.Space);
                for (int i = 0; i < 35; i++)
                {
                    maxY = Mathf.Max(maxY, _clActor.transform.position.y);
                    yield return null;
                }
            }
            finally
            {
                _clActor.Mover.Jumped -= onJump;
            }

            Assert.That(_clActor.IsHoldingReadingPose, Is.False);
            Assert.That(jumpEvents, Is.EqualTo(1));
            Assert.That(maxY - y, Is.GreaterThan(0.45f));
        }

        [UnityTest]
        public IEnumerator DailyShiftAndRightClick_NoDodge_AndShiftWithMoveBriskJogs()
        {
            yield return Frames(20);
            Vector3 start = _dsActor.transform.position;
            int dodgeBefore = _dsActor.Mover.CurrentDodgeId;

            SetKeys(Key.LeftShift);
            yield return Frames(60);
            SetKeys();
            yield return Frames(6);
            Assert.That(FlatDist(start, _dsActor.transform.position), Is.LessThan(0.10f));
            Assert.That(_dsActor.Mover.CurrentDodgeId, Is.EqualTo(dodgeBefore));

            _mouse.MakeCurrent();
            InputSystem.QueueStateEvent(_mouse, new MouseState { buttons = 2 }); // RMB
            yield return Frames(4);
            InputSystem.QueueStateEvent(_mouse, new MouseState { buttons = 0 });
            yield return Frames(12);
            Assert.That(FlatDist(start, _dsActor.transform.position), Is.LessThan(0.10f));
            Assert.That(_dsActor.Mover.CurrentDodgeId, Is.EqualTo(dodgeBefore));

            // Compare normal W vs Shift+W distance over 40 frames (gentle brisk jog, zero dodge impulse).
            _cameraRig.SetExternalOrbit(true, 180f, 16f, 5.0f);
            yield return Frames(4);
            Vector3 walkStart = _dsActor.transform.position;
            SetKeys(Key.W);
            yield return Frames(40);
            SetKeys();
            float walkDist = FlatDist(walkStart, _dsActor.transform.position);

            _dsActor.Mover.TeleportTo(walkStart, Vector3.back);
            yield return Frames(6);
            SetKeys(Key.W, Key.LeftShift);
            yield return Frames(40);
            SetKeys();
            float jogDist = FlatDist(walkStart, _dsActor.transform.position);

            Assert.That(_dsActor.Mover.CurrentDodgeId, Is.EqualTo(dodgeBefore));
            Assert.That(jogDist, Is.GreaterThan(walkDist * 1.12f));
        }

        [UnityTest]
        public IEnumerator SlopeFPrompt_AlignedWithActualTarget_AndDailyHudTelemetry()
        {
            _dsActor.Mover.TeleportTo(new Vector3(9f, 4.1f, -15f), Vector3.forward);
            _clActor.TeleportQuietly(new Vector3(9f, 2.32f, -11.45f), Quaternion.identity);
            yield return Frames(36);

            Assert.That(_expedition.NearbyInteractable?.Kind, Is.EqualTo(WorldInteractableKind.CampPartnerNpc));
            Assert.That(_dailyHud.IsShowingChatPrompt, Is.True);
            Assert.That(_dailyHud.IsShowingInvitePrompt, Is.True);

            yield return PressKey(Key.F);
            yield return Frames(4);
            Assert.That(_combatHud.IsCampDialogueActive, Is.True);
        }

        [UnityTest]
        public IEnumerator EdgeRecovery_NoLoop_AndEdgeWalking_BidirectionalAndSwapped()
        {
            yield return Pair();
            CompanionActorBrain clBrain = _clActor.GetComponent<CompanionActorBrain>();
            _dsActor.Mover.TeleportTo(new Vector3(17.6f, 0.06f, 0f), Vector3.forward);
            _clActor.TeleportQuietly(new Vector3(21f, -3.8f, 0f), Quaternion.identity);

            int beforeCount = clBrain.RescueCount;
            yield return Frames(210);
            Assert.That(clBrain.RescueCount - beforeCount, Is.LessThanOrEqualTo(1));
            Assert.That(_clActor.transform.position.y, Is.GreaterThan(-0.2f));

            // Bidirectional cliff-edge walk with DeepSeek lead, then swap to Claude lead walking back.
            _cameraRig.SetExternalOrbit(true, 0f, 17f, 5f);
            _dsActor.Mover.TeleportTo(new Vector3(17.60f, 0.06f, -9f), Vector3.forward);
            _clActor.TeleportQuietly(new Vector3(16.80f, 0.06f, -11f), Quaternion.identity);
            yield return Frames(10);

            int dsLeadRescuesBefore = clBrain.RescueCount;
            SetKeys(Key.W);
            yield return Frames(128);
            SetKeys();
            yield return Frames(160);
            Assert.That(clBrain.RescueCount - dsLeadRescuesBefore, Is.LessThanOrEqualTo(1));
            Assert.That(_clActor.transform.position.y, Is.GreaterThan(-0.2f));

            yield return PressKey(Key.Digit2);
            yield return Frames(8);
            CompanionActorBrain dsBrain = _dsActor.GetComponent<CompanionActorBrain>();
            int clLeadRescuesBefore = dsBrain.RescueCount;
            _cameraRig.SetExternalOrbit(true, 180f, 17f, 5f);
            SetKeys(Key.W);
            yield return Frames(110);
            SetKeys();
            yield return Frames(120);
            Assert.That(dsBrain.RescueCount - clLeadRescuesBefore, Is.LessThanOrEqualTo(1));
            Assert.That(_dsActor.transform.position.y, Is.GreaterThan(-0.2f));
        }

        [UnityTest]
        public IEnumerator StickWhileReading_StaysConsistentWithKeyboardOnlyInput()
        {
            yield return PressKey(Key.Digit2);
            yield return Frames(26);
            Gamepad gp = InputSystem.AddDevice<Gamepad>();
            try
            {
                gp.MakeCurrent();
                Vector3 c = _clActor.transform.position;
                InputSystem.QueueStateEvent(gp, new GamepadState { leftStick = Vector2.up });
                yield return Frames(40);
                bool released = !_clActor.IsHoldingReadingPose;
                float dist = FlatDist(c, _clActor.transform.position);
                Assert.That(!released || dist > 0.3f, Is.True, "Gamepad stick must never release reading pose without moving.");
            }
            finally
            {
                InputSystem.RemoveDevice(gp);
            }
        }

        [UnityTest]
        public IEnumerator WalkingFromSpawn_InviteDismissResponses_ContextualChat_AndSideBySideRamp()
        {
            _cameraRig.SetExternalOrbit(true, 0f, 17f, 5f);
            yield return Frames(8);
            SetKeys(Key.W, Key.D);
            yield return Frames(53);
            SetKeys(Key.W);
            yield return Frames(52);
            SetKeys();
            yield return Frames(24);

            yield return PressKey(Key.F);
            yield return Frames(6);
            Assert.That(_combatHud.IsCampDialogueActive, Is.True);
            string deskLine = _combatHud.ActiveDialogue?.Text;

            yield return PressKey(Key.G);
            yield return Frames(6);
            Assert.That(_possession.IsCompanionStrollActive, Is.True);
            Assert.That(_combatHud.ActiveDialogue?.Text, Is.EqualTo("我夹好书签了。走吧。"));

            yield return PressKey(Key.Digit2);
            yield return Frames(20);
            Assert.That(_possession.PossessedActor, Is.SameAs(_clActor));
            Assert.That(_possession.StrollingPartnerActor, Is.SameAs(_dsActor));
            Assert.That(_combatHud.IsCampDialogueActive, Is.False);

            // Walk down Ramp_CampToMeadow with DeepSeek following in dynamic oblique-abreast formation.
            _clActor.Mover.TeleportTo(new Vector3(9.0f, 8.08f, -24.5f), Vector3.forward);
            _dsActor.TeleportQuietly(new Vector3(7.9f, 8.08f, -25.0f), Quaternion.identity);
            yield return Frames(10);
            SetKeys(Key.W);
            yield return Frames(190);
            Assert.That(_dailyHud.IsShowingChatPrompt, Is.False, "Bottom chat prompt must hide while walking past invite chip window.");
            Assert.That(_dailyHud.LastPromptText, Is.EqualTo(string.Empty),
                $"Bottom stroll bar must hide while moving (t={Time.time:F2}, clPos={_clActor.transform.position}, dsPos={_dsActor.transform.position}, spd={_clActor.Mover.NormalizedSpeed:F2}, chat={_combatHud.IsCampDialogueActive}, nearby={_expedition.NearbyInteractable?.Kind}).");
            float downhillLagZ = Mathf.Abs(_clActor.transform.position.z - _dsActor.transform.position.z);
            SetKeys();
            yield return Frames(58); // gentle 22 m/s^2 daily decel (~0.24s) + 0.60s still-reveal hysteresis
            Assert.That(_dailyHud.IsShowingChatPrompt, Is.True, "Prompt bar must return smoothly after stopping.");
            yield return Frames(32);

            float meadowDist = FlatDist(_clActor.transform.position, _dsActor.transform.position);
            Assert.That(downhillLagZ, Is.LessThan(1.6f), $"Downhill side-by-side lag too large: {downhillLagZ:F2}m");
            Assert.That(meadowDist, Is.InRange(0.75f, 2.0f), $"Settled side-by-side spacing off: {meadowDist:F2}m");

            // Contextual chat while strolling must NOT repeat invite/combat nagging.
            yield return PressKey(Key.F);
            yield return Frames(4);
            string strollLine = _combatHud.ActiveDialogue?.Text ?? string.Empty;
            Assert.That(strollLine, Is.Not.Empty);
            Assert.That(strollLine, Is.Not.EqualTo(deskLine));
            Assert.That(strollLine, Does.Not.Contain("逛一圈"));
            Assert.That(strollLine, Does.Not.Contain("潮汐"));
            Assert.That(strollLine, Does.Not.Contain("水核"));

            yield return PressKey(Key.G);
            yield return Frames(4);
            Assert.That(_possession.IsCompanionStrollActive, Is.False);
            Assert.That(_combatHud.ActiveDialogue?.Text, Is.Not.Empty);
        }

        [UnityTest]
        public IEnumerator ClaudeLead_SwitchFight_AbandonDefeatVictory_ReturnWithFHeld16Frames()
        {
            yield return Pair();
            yield return PressKey(Key.Digit2);
            yield return Frames(32);

            Vector3 a = _tideAnchor.transform.position + new Vector3(1.4f, 0.08f, -1.2f);
            _clActor.Mover.TeleportTo(a, Vector3.forward);
            _dsActor.TeleportQuietly(a + new Vector3(1.3f, 0f, -1.7f), Quaternion.identity);
            yield return Frames(60);

            Vector3 savedCl = _clActor.transform.position;
            Vector3 savedDs = _dsActor.transform.position;

            for (int mode = 0; mode < 3; mode++)
            {
                Assert.That(_expedition.NearbyInteractable?.Kind, Is.EqualTo(WorldInteractableKind.TideAnchor));
                yield return PressKey(Key.F);
                yield return Frames(9);
                Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
                Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude));

                yield return PressKey(Key.Digit1);
                yield return Frames(24);
                Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(CharacterIds.DeepSeek));

                if (mode == 0)
                {
                    yield return PressKey(Key.F); // Abandon
                }
                else if (mode == 1)
                {
                    _encounter.ResolveEnemyHazard(8811, _expedition.CombatMover.transform.position, 10f, false, 99999);
                }
                else
                {
                    _encounter.Boss.ApplyDamage(_encounter.Boss.CurrentHp, 0f, false);
                }

                yield return Frames(9);
                Assert.That(_expedition.IsSettlementOpen, Is.True);
                SetKeys(Key.F);
                yield return Frames(16);
                SetKeys();
                yield return Frames(12);

                Assert.That(_expedition.IsDailyModeActive && !_expedition.IsSettlementOpen && !_combatHud.IsCampDialogueActive, Is.True);
                Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
                Assert.That(_possession.StrollingPartnerActor?.CharacterId, Is.EqualTo(CharacterIds.DeepSeek));
                Assert.That(_cameraRig.CurrentTarget, Is.SameAs(_clActor.transform));
                Assert.That(Vector3.Distance(savedCl, _clActor.transform.position), Is.LessThan(0.10f));
                Assert.That(Vector3.Distance(savedDs, _dsActor.transform.position), Is.LessThan(0.20f));
            }
        }

        private IEnumerator Frames(int count) { for (int i = 0; i < count; i++) yield return null; }

        private IEnumerator Pair()
        {
            _dsActor.Mover.TeleportTo(new Vector3(2.64f, 8.08f, -28.52f), Vector3.forward);
            yield return Frames(10);
            yield return PressKey(Key.G);
            yield return Frames(10);
            Assert.That(_possession.IsCompanionStrollActive, Is.True);
        }

        private void SetKeys(params Key[] keys)
        {
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(keys));
        }

        private IEnumerator PressKey(Key key) { SetKeys(key); yield return null; SetKeys(); yield return null; }

        private static float FlatDist(Vector3 a, Vector3 b)
            => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
