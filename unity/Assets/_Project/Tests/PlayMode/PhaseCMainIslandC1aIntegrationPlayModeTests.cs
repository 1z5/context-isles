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
    /// Full Phase C1a real-MainIsland acceptance matrix (real virtual keys, zero mocked scenes):
    /// 1. Clean daily entry & reading-Claude possession + first Key.W book stow.
    /// 2. [F] chat, [G] invite, quiet E/Q/LMB with unlocked camera, stroll, mid-stroll Digit2 swap, [G] dismiss.
    /// 3. Strict TideAnchor [F] priority with following partner + Abandon (F), Defeat (hazard + F), Victory (Boss + Enter)
    ///    confirming zero second-launch bleed, zero accidental chat, zero auto return banner, and exact daily restoration.
    /// 4. ComputeShard inactive & uncollectible across startup, scene reload, and Tide return.
    /// </summary>
    public sealed class PhaseCMainIslandC1aIntegrationPlayModeTests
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
            _kb = InputSystem.AddDevice<Keyboard>("PhaseCC1aIntegrationKb");
            _kb.MakeCurrent();
            _mouse = InputSystem.AddDevice<Mouse>("PhaseCC1aIntegrationMouse");
            _mouse.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_c1a_int_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _savePath = Path.Combine(_tempDir, "save.json");

            yield return LoadAndBindMainIsland();
        }

        private IEnumerator LoadAndBindMainIsland()
        {
            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 10; i++) yield return null;

            _expedition = FindSingle<MainIslandExpeditionController>();
            _encounter = FindSingle<CombatEncounterController>();
            _combatHud = FindSingle<CombatHudController>();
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
        public IEnumerator Row1_CleanDailyEntry_AndReadingClaudeReleasesNaturallyOnFirstW()
        {
            Assert.That(_expedition.IsDailyModeActive, Is.True);
            Assert.That(_combatHud.IsCombatClusterVisible, Is.False);
            Assert.That(_combatHud.IsBossBarVisible, Is.False);
            Assert.That(_combatHud.ActiveBannerText, Is.Empty);
            Assert.That(_combatHud.HasActiveDialogueBubble, Is.False);
            Assert.That(_encounter.IsCombatInputEnabled, Is.False);
            Assert.That(_cameraRig.IsUiPaused, Is.False);
            Assert.That(_dsActor.gameObject.activeInHierarchy && _clActor.gameObject.activeInHierarchy, Is.True);
            Assert.That(_clActor.PerformanceDirector.CurrentState, Is.EqualTo(CampPerformanceState.Reading));
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True);

            Vector3 dsBefore = _dsActor.transform.position;
            Vector3 clBefore = _clActor.transform.position;
            GameObject dsAvatar = _dsActor.SpawnedAvatar;
            GameObject clAvatar = _clActor.SpawnedAvatar;

            yield return PressKey(Key.Digit2);
            for (int i = 0; i < 4; i++) yield return null;

            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(Vector3.Distance(_dsActor.transform.position, dsBefore), Is.LessThan(0.05f));
            Assert.That(Vector3.Distance(_clActor.transform.position, clBefore), Is.LessThan(0.05f));
            Assert.That(_dsActor.SpawnedAvatar, Is.SameAs(dsAvatar));
            Assert.That(_clActor.SpawnedAvatar, Is.SameAs(clAvatar));
            Assert.That(_clActor.IsHoldingReadingPose, Is.True);
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True);

            SetKeys(Key.W);
            for (int i = 0; i < 35; i++) yield return null;
            SetKeys();
            for (int i = 0; i < 8; i++) yield return null;

            Assert.That(_clActor.IsHoldingReadingPose, Is.False);
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False);
            Assert.That(Vector3.Distance(_clActor.transform.position, clBefore), Is.GreaterThan(0.8f));
        }

        [UnityTest]
        public IEnumerator Row2_Chat_Invite_QuietCombatKeys_StrollSwap_AndDismiss()
        {
            Vector3 duo = new Vector3(2.64f, 8.08f, -28.52f);
            _dsActor.Mover.TeleportTo(duo, (_clActor.transform.position - duo).normalized);
            for (int i = 0; i < 6; i++) yield return null;

            yield return PressKey(Key.F);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_combatHud.IsCampDialogueActive, Is.True);

            // Pressing E / Q / LMB in daily mode must fire zero combat skills and leave camera unlocked.
            int tokenBefore = _encounter.TokenPool.Current;
            yield return PressKey(Key.E);
            yield return PressKey(Key.Q);
            _mouse.MakeCurrent();
            InputSystem.QueueStateEvent(_mouse, new MouseState { buttons = 1 });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { buttons = 0 });
            yield return null;
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(tokenBefore));
            Assert.That(_encounter.ContextManager.GetEligiblePayload(), Is.Null);
            Assert.That(_encounter.HasPendingNormalStrike, Is.False);
            Assert.That(_cameraRig.IsUiPaused, Is.False);

            // Invite Claude via [G] and walk DeepSeek toward CampSpawn -> Claude follows & stows book.
            yield return PressKey(Key.G);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_possession.IsCompanionStrollActive, Is.True);
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False);

            _cameraRig.SetExternalOrbit(true, 180f, 14f, 5.2f);
            SetKeys(Key.W);
            for (int i = 0; i < 80; i++) yield return null;
            SetKeys();
            for (int i = 0; i < 80; i++) yield return null;

            float followDist = FlatDist(_dsActor.transform.position, _clActor.transform.position);
            Assert.That(followDist, Is.InRange(1.0f, 4.2f), $"Claude should follow near DeepSeek (dist={followDist:F2}m).");

            // Mid-stroll leader swap preserves stroll without teleporting.
            Vector3 dsSwap = _dsActor.transform.position;
            Vector3 clSwap = _clActor.transform.position;
            yield return PressKey(Key.Digit2);
            yield return null;
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_possession.IsCompanionStrollActive, Is.True);
            Assert.That(_dsActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.FollowingPartner));
            // Allow ~3 frames of smooth side-by-side slot acceleration while still catching any teleport/snap.
            Assert.That(Vector3.Distance(_dsActor.transform.position, dsSwap), Is.LessThan(0.20f));
            Assert.That(Vector3.Distance(_clActor.transform.position, clSwap), Is.LessThan(0.05f));

            yield return PressKey(Key.G);
            yield return null;
            Assert.That(_possession.IsCompanionStrollActive, Is.False);
            Assert.That(_dsActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.AutonomousCamp));
        }

        [UnityTest]
        public IEnumerator Row3_TideAnchorPriority_AndAbandonDefeatVictoryRoundTripsRestoreDailyState()
        {
            Assert.That(_possession.InvitePartner(CharacterIds.Claude), Is.True);
            Vector3 anchorStand = _tideAnchor.transform.position + new Vector3(1.4f, 0.08f, -1.2f);
            _dsActor.Mover.TeleportTo(anchorStand, (_tideAnchor.transform.position - anchorStand).normalized);
            _clActor.TeleportQuietly(anchorStand + new Vector3(1.0f, 0f, -0.5f), Quaternion.identity);
            for (int i = 0; i < 90; i++) yield return null; // Let strolling Claude settle facing DeepSeek before snapshotting.

            Assert.That(_expedition.NearbyInteractable?.Kind, Is.EqualTo(WorldInteractableKind.TideAnchor),
                "Blue TideAnchor MUST keep strict [F] priority even when a companion stands beside the player.");

            Vector3 savedDsPos = _dsActor.transform.position;
            Quaternion savedDsRot = _dsActor.transform.rotation;
            Vector3 savedClPos = _clActor.transform.position;
            Quaternion savedClRot = _clActor.transform.rotation;
            _cameraRig.SetExternalOrbit(true, 47f, 19f, 6.4f);
            yield return null;

            // 1. Abandon via anchor Key.F after orbiting/zooming camera in Tide, confirm while holding Key.F across 2 frames -> ZERO second Tide launch!
            yield return PressKey(Key.F);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
            Assert.That(_dsActor.gameObject.activeInHierarchy || _clActor.gameObject.activeInHierarchy, Is.False);
            _cameraRig.SetExternalOrbit(true, 162f, 28f, 3.6f);
            yield return null;

            yield return PressKey(Key.F); // Abandon anchor
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.IsSettlementOpen, Is.True);
            Assert.That(_expedition.SaveData.LastOutcome, Is.EqualTo("Abandoned"));

            SetKeys(Key.F); // Hold F across confirm frame + next frame to prove no bleed re-launch!
            yield return null;
            yield return null;
            SetKeys();
            for (int i = 0; i < 8; i++) yield return null;
            AssertDailyRestored(savedDsPos, savedDsRot, savedClPos, savedClRot, 47f, 19f, 6.4f);

            // 2. Defeat via enemy hazard, confirm via Key.Enter -> exact restoration.
            yield return PressKey(Key.F);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
            _cameraRig.SetExternalOrbit(true, 112f, 24f, 4.1f);
            _encounter.ResolveEnemyHazard(8811, _expedition.CombatMover.transform.position, 10f, false, 99999);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.IsSettlementOpen, Is.True);
            Assert.That(_expedition.SaveData.LastOutcome, Is.EqualTo("Defeat"));

            yield return PressKey(Key.Enter);
            for (int i = 0; i < 8; i++) yield return null;
            AssertDailyRestored(savedDsPos, savedDsRot, savedClPos, savedClRot, 47f, 19f, 6.4f);

            // 3. Victory via Boss defeat, confirm via virtual Key.F -> ZERO bleed re-launch & exact restoration.
            yield return PressKey(Key.F);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
            _cameraRig.SetExternalOrbit(true, 205f, 30f, 3.2f);
            _encounter.Boss.ApplyDamage(_encounter.Boss.CurrentHp, 0f, false);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.IsSettlementOpen, Is.True);
            Assert.That(_expedition.SaveData.LastOutcome, Is.EqualTo("Victory"));

            yield return PressKey(Key.F);
            for (int i = 0; i < 8; i++) yield return null;
            AssertDailyRestored(savedDsPos, savedDsRot, savedClPos, savedClRot, 47f, 19f, 6.4f);
        }

        [UnityTest]
        public IEnumerator Row5_DailyHKeyDoesNotLeakToTide_RampFollow_AndReadingClaudeTideRoundTrip()
        {
            // 1. Daily [H] toggles only daily hints chip, NOT CombatHudController._showFullKeybindHelp!
            Assert.That(_combatHud.IsKeybindHelpExpanded, Is.False);
            yield return PressKey(Key.H);
            yield return null;
            _expedition.StartComputeTide("exp_c1a_h_isolation");
            yield return null;
            Assert.That(_combatHud.IsKeybindHelpExpanded, Is.False, "Daily [H] press must not leak into Tide combat HUD.");
            _encounter.Boss.ApplyDamage(_encounter.Boss.CurrentHp, 0f, false);
            yield return null;
            yield return PressKey(Key.Enter);
            for (int i = 0; i < 4; i++) yield return null;

            // 2. Reading Claude Tide round-trip keeps reading pose & handheld book intact.
            yield return PressKey(Key.Digit2);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_clActor.IsHoldingReadingPose && _clActor.PerformanceDirector.HasBookProp, Is.True);
            _expedition.StartComputeTide("exp_c1a_reading_roundtrip");
            yield return null;
            _encounter.ResolveEnemyHazard(8899, _expedition.CombatMover.transform.position, 10f, false, 99999);
            yield return null;
            yield return PressKey(Key.F);
            for (int i = 0; i < 6; i++) yield return null;
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_clActor.IsHoldingReadingPose, Is.True);
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True);

            // 3. Stroll follow down Ramp_CampToMeadow (from Camp +8m down onto Meadow ramp/ground).
            yield return PressKey(Key.Digit1);
            yield return null;
            _dsActor.Mover.TeleportTo(new Vector3(9.0f, 8.08f, -24.5f), Vector3.forward);
            _clActor.TeleportQuietly(new Vector3(9.0f, 8.08f, -26.2f), Quaternion.identity);
            Assert.That(_possession.InvitePartner(CharacterIds.Claude), Is.True);
            _cameraRig.SetExternalOrbit(true, 0f, 16f, 5.0f);
            for (int i = 0; i < 4; i++) yield return null;
            SetKeys(Key.W);
            for (int i = 0; i < 160; i++) yield return null;
            SetKeys();
            for (int i = 0; i < 120; i++) yield return null;

            Assert.That(_dsActor.transform.position.y, Is.LessThan(2.0f), "DeepSeek should descend Ramp_CampToMeadow.");
            Assert.That(_clActor.transform.position.y, Is.LessThan(3.5f), "Claude should follow down Ramp_CampToMeadow.");
            Assert.That(FlatDist(_dsActor.transform.position, _clActor.transform.position), Is.InRange(1.0f, 4.5f));
        }

        [UnityTest]
        public IEnumerator Row4_ComputeShardsStayInactive_AcrossStartup_Reload_AndTideReturn()
        {
            AssertShardsInactive();

            IslandWorldInteractable anyShard = FindAll<IslandWorldInteractable>().First(x => x.Kind == WorldInteractableKind.ComputeShard);
            int crystalsBefore = _expedition.SaveData.TotalCrystals;
            _expedition.TriggerInteractable(anyShard);
            Assert.That(_expedition.SaveData.TotalCrystals, Is.EqualTo(crystalsBefore));

            yield return LoadAndBindMainIsland();
            AssertShardsInactive();

            _expedition.StartComputeTide("exp_c1a_shard_roundtrip");
            yield return null;
            _encounter.Boss.ApplyDamage(_encounter.Boss.CurrentHp, 0f, false);
            yield return null;
            yield return PressKey(Key.Enter);
            for (int i = 0; i < 4; i++) yield return null;
            AssertShardsInactive();
        }

        private void AssertDailyRestored(
            Vector3 savedDsPos, Quaternion savedDsRot,
            Vector3 savedClPos, Quaternion savedClRot,
            float expectedYaw, float expectedPitch, float expectedDist)
        {
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
            Assert.That(_expedition.IsDailyModeActive, Is.True);
            Assert.That(_encounter.IsCombatInputEnabled, Is.False);
            Assert.That(_combatHud.IsCampDialogueActive, Is.False);
            Assert.That(_combatHud.HasActiveDialogueBubble, Is.False);
            Assert.That(_combatHud.ActiveBannerText, Is.Empty);
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.DeepSeek));
            Assert.That(_possession.IsCompanionStrollActive, Is.True);
            Assert.That(Vector3.Distance(_dsActor.transform.position, savedDsPos), Is.LessThan(0.15f));
            Assert.That(Quaternion.Angle(_dsActor.transform.rotation, savedDsRot), Is.LessThan(1.0f));
            Assert.That(Vector3.Distance(_clActor.transform.position, savedClPos), Is.LessThan(0.25f));
            Assert.That(Quaternion.Angle(_clActor.transform.rotation, savedClRot), Is.LessThan(1.5f));
            Assert.That(_cameraRig.CurrentTarget, Is.SameAs(_dsActor.transform));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(_cameraRig.CurrentYaw, expectedYaw)), Is.LessThan(0.5f));
            Assert.That(Mathf.Abs(_cameraRig.CurrentPitch - expectedPitch), Is.LessThan(0.5f));
            Assert.That(Mathf.Abs(_cameraRig.DesiredDistance - expectedDist), Is.LessThan(0.05f));
        }

        private static void AssertShardsInactive()
        {
            IslandWorldInteractable[] shards = FindAll<IslandWorldInteractable>()
                .Where(x => x.Kind == WorldInteractableKind.ComputeShard).ToArray();
            Assert.That(shards.Length, Is.GreaterThan(0));
            for (int i = 0; i < shards.Length; i++)
            {
                Assert.That(shards[i].gameObject.activeInHierarchy, Is.False);
                Assert.That(shards[i].IsAvailable, Is.False);
            }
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
