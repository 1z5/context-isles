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
    /// Task 2 lightweight fixture: verifies two independent residents exist simultaneously with cached avatars,
    /// non-teleporting smooth possession switching via virtual Key.Digit2, and Claude reading-pose preservation
    /// until real virtual Key.W directional input naturally closes and stows the handheld book while moving forward.
    /// </summary>
    public sealed class PhaseCPossessionPlayModeTests
    {
        private GameObject _root;
        private float _origCaptureDelta;
        private Keyboard _kb;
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
            _kb = InputSystem.AddDevice<Keyboard>("PhaseCTask2Kb");
            _kb.MakeCurrent();

            _root = new GameObject("PhaseCTask2Fixture");
            _root.SetActive(false);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(_root.transform, false);
            ground.transform.localScale = new Vector3(10f, 1f, 10f);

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

            _dsActor = CreateResident("Resident_DeepSeek", _dsSo, new Vector3(0f, 0.05f, -8f), 0f, false, cam.transform);
            _clActor = CreateResident("Resident_Claude", _clSo, new Vector3(4f, 0.05f, 0f), 180f, true, cam.transform);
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
        public IEnumerator SwitchToReadingClaude_PreservesPositionAvatarAndReadingPose_UntilRealKeyW()
        {
            Assert.That(_dsActor.SpawnedAvatar, Is.Not.Null);
            Assert.That(_clActor.SpawnedAvatar, Is.Not.Null);
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True, "Claude must start holding her desk book.");

            GameObject dsAvatar = _dsActor.SpawnedAvatar;
            GameObject clAvatar = _clActor.SpawnedAvatar;
            Vector3 dsStart = _dsActor.transform.position;
            Vector3 clStart = _clActor.transform.position;

            // Real virtual Key.Digit2 transfers control to Claude without teleport or rebuild.
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Digit2));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_dsActor.SpawnedAvatar, Is.SameAs(dsAvatar));
            Assert.That(_clActor.SpawnedAvatar, Is.SameAs(clAvatar));
            Assert.That(Vector3.Distance(_dsActor.transform.position, dsStart), Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(_clActor.transform.position, clStart), Is.LessThan(0.05f));
            Assert.That(_cameraRig.CurrentTarget, Is.SameAs(_clActor.transform));

            // Standing still keeps Claude holding her reading pose & visible book.
            for (int i = 0; i < 24; i++) yield return null;
            Assert.That(_clActor.IsHoldingReadingPose, Is.True, "Claude must remain reading while player sends no move input.");
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True);

            // Real virtual Key.W releases reading pose immediately, smoothly closes/stows book, and moves forward.
            Vector3 beforeMove = _clActor.transform.position;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 32; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Assert.That(_clActor.IsHoldingReadingPose, Is.False, "First virtual W must release reading pose.");
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False, "Handheld book must stow cleanly after natural close.");
            Assert.That(Vector3.Distance(_clActor.transform.position, beforeMove), Is.GreaterThan(0.6f), "Claude must walk forward on W.");
        }
    }
}
