using System;
using System.Collections;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// Task 1 lightweight fixture tests (independent of MainIsland scene rebuild):
    /// verifies DailyModeCoordinator, combat input isolation without camera/dialogue lock,
    /// ComputeShard gating across daily mode / reload / Tide return, modal [F] consumption,
    /// and public TriggerInteractable(tideAnchor) abandon path suppressing auto combat-return banners.
    /// </summary>
    public sealed class PhaseCDailyModePlayModeTests
    {
        private GameObject _root;
        private string _tempDir;
        private Keyboard _kb;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;

        private DailyModeCoordinator _daily;
        private CombatEventBus _bus;
        private CombatEncounterController _encounter;
        private CombatHudController _combatHud;
        private MainIslandExpeditionController _expedition;
        private SimpleOrbitCameraRig _cameraRig;
        private ThirdPersonMover _combatMover;
        private IslandWorldInteractable _tideAnchor;
        private IslandWorldInteractable _shard;
        private CharacterBaseSO _dsSo;
        private CharacterBaseSO _clSo;
        private TimeScaleManager _timeScale;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _origBg = InputSystem.settings.backgroundBehavior;
            _origEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("PhaseCTask1Kb");
            _kb.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_c1a_t1_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            _root = new GameObject("PhaseCTask1Fixture");
            _root.SetActive(false);

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(_root.transform, false);
            ground.transform.localScale = new Vector3(10f, 1f, 10f);

            GameObject camGo = new GameObject("FixtureCam");
            camGo.transform.SetParent(_root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            _cameraRig = camGo.AddComponent<SimpleOrbitCameraRig>();

            _dsSo = ScriptableObject.CreateInstance<CharacterBaseSO>();
            _dsSo.ConfigureForEditor(CharacterIds.DeepSeek, "DeepSeek", 1.56f, Color.cyan, null);
            _clSo = ScriptableObject.CreateInstance<CharacterBaseSO>();
            _clSo.ConfigureForEditor(CharacterIds.Claude, "Claude", 1.65f, Color.yellow, null);

            GameObject playerGo = new GameObject("CombatPlayer");
            playerGo.transform.SetParent(_root.transform, false);
            playerGo.AddComponent<CharacterController>().height = 1.56f;
            CharacterAvatarSpawner spawner = playerGo.AddComponent<CharacterAvatarSpawner>();
            spawner.ConfigureForEditor(_dsSo, null, true);
            PartyCharacterSwitcher switcher = playerGo.AddComponent<PartyCharacterSwitcher>();
            switcher.ConfigureForEditor(new[] { _dsSo, _clSo }, 0);
            _combatMover = playerGo.AddComponent<ThirdPersonMover>();
            _combatMover.SetCameraTransformForEditor(cam.transform);
            CharacterLocomotionAnimator loco = playerGo.AddComponent<CharacterLocomotionAnimator>();
            _cameraRig.SetTargetForEditor(playerGo.transform, 0f, 16f, 5f);
            _cameraRig.ConfigureCombatCameraForEditor(null, false, false);

            GameObject anchorGo = new GameObject("TideAnchor");
            anchorGo.transform.SetParent(_root.transform, false);
            anchorGo.transform.position = new Vector3(1f, 0f, 0f);
            _tideAnchor = anchorGo.AddComponent<IslandWorldInteractable>();
            _tideAnchor.ConfigureForEditor(WorldInteractableKind.TideAnchor, "tide_anchor", "[F] 开启算力潮汐冒险（可选）", 4.0f);

            GameObject shardGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shardGo.name = "Shard1";
            shardGo.transform.SetParent(_root.transform, false);
            shardGo.transform.position = new Vector3(6f, 0.5f, 0f);
            _shard = shardGo.AddComponent<IslandWorldInteractable>();
            _shard.ConfigureForEditor(WorldInteractableKind.ComputeShard, "shard_test_01", "[F] 收集碎片", 3.5f);

            GameObject spawnGo = new GameObject("CampSpawn");
            spawnGo.transform.SetParent(_root.transform, false);
            spawnGo.transform.position = new Vector3(1f, 0.05f, 0f);

            _timeScale = _root.AddComponent<TimeScaleManager>();
            _bus = _root.AddComponent<CombatEventBus>();
            _daily = _root.AddComponent<DailyModeCoordinator>();
            _encounter = _root.AddComponent<CombatEncounterController>();
            _encounter.ConfigureForEditor(_bus, _timeScale, _combatMover, switcher, spawner, loco, _cameraRig, null, sandboxAutoResetOnStart: false);
            _combatHud = _root.AddComponent<CombatHudController>();
            _combatHud.ConfigureForEditor(_bus, _encounter);
            _expedition = _root.AddComponent<MainIslandExpeditionController>();
            _expedition.ConfigureForEditor(
                _encounter, _bus, _combatHud, _timeScale, _combatMover, _cameraRig, cam, null, null, null,
                null, null, null, _tideAnchor, null, null, new[] { _shard }, spawnGo.transform, spawnGo.transform, spawnGo.transform);
            _expedition.SetDailyCoordinatorForTest(_daily);
            _expedition.SetCombatSwitcherForTest(switcher);
            _combatHud.SetExpeditionForEditor(_expedition);

            _root.SetActive(true);
            for (int i = 0; i < 4; i++) yield return null;
            _expedition.OverrideSavePathForTest(Path.Combine(_tempDir, "save.json"));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_timeScale != null) _timeScale.ResetAll();
            if (_kb != null && _kb.added)
            {
                InputSystem.QueueStateEvent(_kb, new KeyboardState());
                InputSystem.Update();
                InputSystem.RemoveDevice(_kb);
                _kb = null;
            }
            InputSystem.settings.backgroundBehavior = _origBg;
            InputSystem.settings.editorInputBehaviorInPlayMode = _origEditorInput;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            if (_dsSo != null) UnityEngine.Object.Destroy(_dsSo);
            if (_clSo != null) UnityEngine.Object.Destroy(_clSo);
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DailyMode_IsolatesCombatInput_KeepsCameraAndDialogueAlive_AndHidesShards()
        {
            Assert.That(_daily.IsDailyMode, Is.True);
            Assert.That(_daily.AreShardsActive, Is.False);
            Assert.That(_encounter.IsCombatInputEnabled, Is.False);
            Assert.That(_cameraRig.IsUiPaused, Is.False, "Disabling combat input must NOT lock shared orbit camera.");
            Assert.That(_combatHud.IsCombatClusterVisible, Is.False);
            Assert.That(_shard.gameObject.activeSelf, Is.False);
            Assert.That(_shard.IsAvailable, Is.False);

            // Pressing E/Q/R in daily mode must not trigger skills or alter TokenPool.
            int tokensBefore = _encounter.TokenPool.Current;
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.E));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Q));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(tokensBefore));
            Assert.That(_encounter.ContextManager.GetEligiblePayload(), Is.Null);

            // Shard pickup via direct TriggerInteractable must stay blocked in daily mode.
            _expedition.TriggerInteractable(_shard);
            Assert.That(_expedition.SaveData.CollectedShardIds.Count, Is.EqualTo(0));

            // Dialogue bus must still work cleanly when combat input is disabled.
            _bus.PublishDialogueLine(new DialogueLine(CharacterIds.Claude, "Claude", "日常对话仍可显示。", 2.0f, CharacterEmotion.Happy, isExplicitCampChat: true));
            yield return null;
            Assert.That(_combatHud.HasActiveDialogueBubble, Is.True);
            Assert.That(_combatHud.ActiveBannerText, Is.Empty, "Daily mode must not emit legacy Tide welcome banner.");
        }

        [UnityTest]
        public IEnumerator TideAbandon_ViaPublicAnchorAndModalF_SuppressesAutoReturnBannerAndBlocksSameFrameRelaunch()
        {
            DialogueLine capturedReturnLine = null;
            Action<DialogueLine> onLine = line => capturedReturnLine = line;
            _bus.DialogueLineRequested += onLine;
            try
            {
                _expedition.TriggerInteractable(_tideAnchor);
                yield return null;
                Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
                Assert.That(_daily.IsDailyMode, Is.False);
                Assert.That(_daily.AreShardsActive, Is.True);
                Assert.That(_encounter.IsCombatInputEnabled, Is.True);
                Assert.That(_shard.gameObject.activeSelf && _shard.IsAvailable, Is.True);

                // Abandon through the public TideAnchor entry (never private FinishExpedition).
                _expedition.TriggerInteractable(_tideAnchor);
                yield return null;
                Assert.That(_expedition.IsSettlementOpen, Is.True);

                // Confirm settlement using real virtual Key.F while standing inside TideAnchor radius!
                _kb.MakeCurrent();
                InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.F));
                for (int i = 0; i < 6; i++) yield return null;
                InputSystem.QueueStateEvent(_kb, new KeyboardState());
                for (int i = 0; i < 6; i++) yield return null;

                Assert.That(_expedition.IsSettlementOpen, Is.False);
                Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
                Assert.That(_daily.IsDailyMode, Is.True);
                Assert.That(_shard.gameObject.activeSelf, Is.False, "Shards must stay hidden after Tide return.");
                Assert.That(capturedReturnLine, Is.Null, "Daily mode must suppress auto combat-return dialogue lines.");
            }
            finally { _bus.DialogueLineRequested -= onLine; }
        }
    }
}
