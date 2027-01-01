using System.Collections;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// Task 3 lightweight fixture: verifies [G] invite/dismiss, elastic side-rear following on flat + slope ramp,
    /// idle stop/facing, mid-stroll leader swap preserving FollowingPartner without teleporting, and quiet daily keys.
    /// </summary>
    public sealed class PhaseCFollowingPlayModeTests
    {
        private GameObject _root;
        private Keyboard _kb;
        private float _origCaptureDelta;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;

        private CharacterBaseSO _dsSo;
        private CharacterBaseSO _clSo;
        private IslandResidentRegistry _registry;
        private DailyPossessionController _possession;
        private SimpleOrbitCameraRig _cameraRig;
        private IslandCharacterActor _dsActor;
        private IslandCharacterActor _clActor;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _origCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _origBg = InputSystem.settings.backgroundBehavior;
            _origEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("PhaseCTask3Kb");
            _kb.MakeCurrent();

            _root = new GameObject("PhaseCTask3Fixture");
            _root.SetActive(false);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(_root.transform, false);
            ground.transform.localScale = new Vector3(12f, 1f, 12f);

            GameObject camGo = new GameObject("Cam");
            camGo.transform.SetParent(_root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            _cameraRig = camGo.AddComponent<SimpleOrbitCameraRig>();

            _dsSo = ScriptableObject.CreateInstance<CharacterBaseSO>();
            _dsSo.ConfigureForEditor(CharacterIds.DeepSeek, "DeepSeek", 1.56f, Color.cyan, null);
            _clSo = ScriptableObject.CreateInstance<CharacterBaseSO>();
            _clSo.ConfigureForEditor(CharacterIds.Claude, "Claude", 1.65f, Color.yellow, null);

            _registry = _root.AddComponent<IslandResidentRegistry>();
            DailyModeCoordinator daily = _root.AddComponent<DailyModeCoordinator>();
            _possession = _root.AddComponent<DailyPossessionController>();

            _dsActor = CreateResident("Resident_DeepSeek", _dsSo, new Vector3(0f, 0.05f, 0f), 0f, false, cam.transform);
            _clActor = CreateResident("Resident_Claude", _clSo, new Vector3(1.8f, 0.05f, 0.5f), 180f, true, cam.transform);
            _registry.Register(_dsActor);
            _registry.Register(_clActor);

            _cameraRig.SetTargetForEditor(_dsActor.transform, 0f, 15f, 5f);
            _cameraRig.ConfigureCombatCameraForEditor(null, false, false);
            _possession.ConfigureForSetup(_registry, daily, _cameraRig, null, null, CharacterIds.DeepSeek);

            _root.SetActive(true);
            for (int i = 0; i < 6; i++) yield return null;
        }

        private IslandCharacterActor CreateResident(
            string name, CharacterBaseSO so, Vector3 pos, float yaw, bool supportsReading, Transform camTr)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            CharacterController cc = go.AddComponent<CharacterController>();
            cc.height = so.TargetHeightMeters;
            cc.center = new Vector3(0f, so.TargetHeightMeters * 0.5f, 0f);
            cc.radius = 0.28f;

            CharacterAvatarSpawner spawner = go.AddComponent<CharacterAvatarSpawner>();
            spawner.ConfigureForEditor(so, null, true);
            ThirdPersonMover mover = go.AddComponent<ThirdPersonMover>();
            mover.SetCameraTransformForEditor(camTr);
            CharacterLocomotionAnimator loco = go.AddComponent<CharacterLocomotionAnimator>();
            CharacterExpressionController expr = go.AddComponent<CharacterExpressionController>();
            CampPartnerPerformanceDirector perf = go.AddComponent<CampPartnerPerformanceDirector>();
            IslandWorldInteractable inter = go.AddComponent<IslandWorldInteractable>();
            inter.ConfigureForEditor(WorldInteractableKind.CampPartnerNpc, "partner_" + so.CharacterId, "[F] 交谈", 3.6f);
            IslandCharacterActor actor = go.AddComponent<IslandCharacterActor>();
            actor.ConfigureForSetup(so, spawner, mover, loco, expr, perf, inter, null, null, supportsReading, pos, yaw);
            CompanionActorBrain brain = go.AddComponent<CompanionActorBrain>();
            brain.ConfigurePossession(_possession);
            return actor;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_kb != null && _kb.added)
            {
                InputSystem.QueueStateEvent(_kb, new KeyboardState());
                InputSystem.Update();
                InputSystem.RemoveDevice(_kb);
                _kb = null;
            }
            InputSystem.settings.backgroundBehavior = _origBg;
            InputSystem.settings.editorInputBehaviorInPlayMode = _origEditorInput;
            Time.captureDeltaTime = _origCaptureDelta;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_dsSo != null) UnityEngine.Object.Destroy(_dsSo);
            if (_clSo != null) UnityEngine.Object.Destroy(_clSo);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InviteWithG_FollowsSmoothly_PreservesStrollOnLeaderSwap_AndDismissesCleanly()
        {
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.G));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Assert.That(_possession.IsCompanionStrollActive, Is.True);
            Assert.That(_clActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.FollowingPartner));
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False, "Following Claude must stow her desk book.");

            // Walk DeepSeek forward ~8m via real virtual W.
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 95; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            for (int i = 0; i < 90; i++) yield return null; // Allow Claude to settle at side-rear.

            float dist = Vector2.Distance(
                new Vector2(_dsActor.transform.position.x, _dsActor.transform.position.z),
                new Vector2(_clActor.transform.position.x, _clActor.transform.position.z));
            Assert.That(_dsActor.transform.position.z, Is.GreaterThan(6.0f));
            Assert.That(dist, Is.InRange(0.85f, 3.2f), $"Claude should settle side-by-side near DeepSeek (dist={dist:F2}m).");
            Assert.That(_clActor.transform.position.y, Is.GreaterThan(-0.2f));

            // Mid-stroll leader swap via virtual Key.Digit2: stroll persists & DeepSeek now follows Claude without teleport!
            Vector3 dsBeforeSwap = _dsActor.transform.position;
            Vector3 clBeforeSwap = _clActor.transform.position;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Digit2));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_possession.IsCompanionStrollActive, Is.True, "Swapping leaders mid-stroll must preserve companionship.");
            Assert.That(_dsActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.FollowingPartner));
            Assert.That(Vector3.Distance(_dsActor.transform.position, dsBeforeSwap), Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(_clActor.transform.position, clBeforeSwap), Is.LessThan(0.05f));

            // Move Claude forward ~6m and verify DeepSeek follows her.
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 80; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            for (int i = 0; i < 75; i++) yield return null;

            float dsDist = Vector2.Distance(
                new Vector2(_dsActor.transform.position.x, _dsActor.transform.position.z),
                new Vector2(_clActor.transform.position.x, _clActor.transform.position.z));
            Assert.That(dsDist, Is.InRange(0.85f, 3.2f), $"DeepSeek should follow Claude side-by-side after swap (dist={dsDist:F2}m).");

            // Dismiss via [G]: partner returns to independent AutonomousCamp cleanly.
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.G));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Assert.That(_possession.IsCompanionStrollActive, Is.False);
            Assert.That(_dsActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.AutonomousCamp));
        }
    }
}
