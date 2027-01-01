using System;
using System.Collections;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Photo;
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
    /// Phase C1b acceptance tests for Free Observe ([V]), Mood Preview ([T]), HUD hide ([H]),
    /// clean PNG capture ([P]), album indexing, and gentle daily slow-walk ([C]).
    /// </summary>
    public sealed class PhaseCFreeObservePhotoPlayModeTests
    {
        private string _tempDir;
        private string _albumDir;
        private float _origStep;
        private Keyboard _kb;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;

        private MainIslandExpeditionController _expedition;
        private IslandResidentRegistry _registry;
        private DailyPossessionController _possession;
        private FreeObservePhotoController _photo;
        private IslandAtmosphereController _atmosphere;
        private CampReadingInteractionDirector _reading;
        private IslandCharacterActor _dsActor;
        private IslandCharacterActor _clActor;

        private static T FindSingle<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _origBg = InputSystem.settings.backgroundBehavior;
            _origEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("PhaseC1bPhotoKb");
            _kb.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_c1b_photo_" + Guid.NewGuid().ToString("N"));
            _albumDir = Path.Combine(_tempDir, "Album");
            Directory.CreateDirectory(_tempDir);

            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 6; i++) yield return null;

            _expedition = FindSingle<MainIslandExpeditionController>();
            _registry = FindSingle<IslandResidentRegistry>();
            _possession = FindSingle<DailyPossessionController>();
            _photo = FindSingle<FreeObservePhotoController>();
            _atmosphere = FindSingle<IslandAtmosphereController>();
            _reading = FindSingle<CampReadingInteractionDirector>();
            _dsActor = _registry.FindById(CharacterIds.DeepSeek);
            _clActor = _registry.FindById(CharacterIds.Claude);

            _expedition.OverrideSavePathForTest(Path.Combine(_tempDir, "save.json"));
            _photo.AlbumStorage.OverrideAlbumDirectoryForTest(_albumDir);
            _reading.SetIdleTriggerDelaysForTest(999f, 999f);
            yield return null;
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
            Time.captureDeltaTime = _origStep;
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FreeObserve_PreservesActiveStroll_CyclesMoods_HidesHud_AndRestoresOnExit()
        {
            _possession.InvitePartner(CharacterIds.Claude);
            yield return null;
            Assert.That(_possession.IsCompanionStrollActive, Is.True);
            Assert.That(_clActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.FollowingPartner));

            yield return PressKey(Key.V);
            Assert.That(_photo.IsActive, Is.True);
            Assert.That(_possession.IsFreeObserveActive, Is.True);
            Assert.That(_possession.PossessedActor, Is.Null);
            Assert.That(_possession.IsCompanionStrollActive, Is.True, "Free Observe must preserve stroll relationship.");
            Assert.That(_dsActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.AutonomousCamp));
            Assert.That(_clActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.AutonomousCamp));

            yield return PressKey(Key.T);
            Assert.That(_photo.CurrentMood, Is.EqualTo(PhotoMoodPreview.SunnyAfternoon));
            Assert.That(_atmosphere.ActiveMoodPreview, Is.EqualTo(PhotoMoodPreview.SunnyAfternoon));
            yield return PressKey(Key.T);
            Assert.That(_photo.CurrentMood, Is.EqualTo(PhotoMoodPreview.Sunset));
            Assert.That(_atmosphere.ActiveMoodPreview, Is.EqualTo(PhotoMoodPreview.Sunset));
            yield return PressKey(Key.T);
            Assert.That(_photo.CurrentMood, Is.EqualTo(PhotoMoodPreview.AuroraNight));
            Assert.That(_atmosphere.ActiveMoodPreview, Is.EqualTo(PhotoMoodPreview.AuroraNight));

            yield return PressKey(Key.H);
            Assert.That(_photo.IsHudHidden, Is.True);
            Assert.That(_expedition.IsPhotoHudHidden, Is.True);

            yield return PressKey(Key.V);
            Assert.That(_photo.IsActive, Is.False);
            Assert.That(_photo.IsHudHidden, Is.False);
            Assert.That(_atmosphere.ActiveMoodPreview, Is.EqualTo(PhotoMoodPreview.Default));
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.DeepSeek));
            Assert.That(_possession.IsCompanionStrollActive, Is.True);
            Assert.That(_clActor.BehaviorMode, Is.EqualTo(CompanionBehaviorMode.FollowingPartner));
        }

        [UnityTest]
        public IEnumerator CleanPhotoCapture_WritesValidPngAndAlbumIndex_InDailyAndFreeObserve()
        {
            string dailyPath = _photo.CaptureCleanPhotoNow("c1b_daily");
            AssertValidPng(dailyPath);

            yield return PressKey(Key.V);
            yield return PressKey(Key.T);
            yield return PressKey(Key.T); // Sunset
            yield return PressKey(Key.P);
            Assert.That(_photo.CapturedPhotoCount, Is.EqualTo(2));
            AssertValidPng(_photo.LastCapturedPhotoPath);

            string indexPath = _photo.AlbumStorage.ResolveIndexPath();
            Assert.That(File.Exists(indexPath), Is.True, "album_index.json must be created atomically.");
            var ids = _photo.AlbumStorage.ListIndexedPhotoIds();
            Assert.That(ids.Count, Is.EqualTo(2));
            StringAssert.Contains("c1b_daily", ids[0]);
            yield return PressKey(Key.V);
        }

        [UnityTest]
        public IEnumerator SlowWalkToggleC_AndDigitTakeoverFromFreeObserve_WorkCleanly()
        {
            yield return PressKey(Key.C);
            Assert.That(_dsActor.Mover.IsDailySlowWalkActive, Is.True);

            Vector3 startPos = _dsActor.transform.position;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 45; i++) yield return null;
            float normSpeed = _dsActor.Mover.NormalizedSpeed;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            float moved = Vector2.Distance(
                new Vector2(startPos.x, startPos.z),
                new Vector2(_dsActor.transform.position.x, _dsActor.transform.position.z));
            Assert.That(normSpeed, Is.InRange(0.24f, 0.36f), $"Expected calibrated slow-walk normalized speed near 0.29 (got {normSpeed:F2}).");
            Assert.That(moved, Is.InRange(0.80f, 1.65f), $"Expected calibrated 1.60 m/s displacement over 0.75s (got {moved:F2}m).");

            yield return PressKey(Key.V);
            Assert.That(_photo.IsActive, Is.True);
            yield return PressKey(Key.Digit2);
            Assert.That(_photo.IsActive, Is.False);
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_possession.IsDailySlowWalkEnabled, Is.True, "Global [C] slow-walk toggle must persist across character switch.");
            Assert.That(_clActor.Mover.IsDailySlowWalkActive, Is.True, "Newly possessed Claude must inherit global slow-walk state.");
        }

        [UnityTest]
        public IEnumerator StowedClaudeBook_DoesNotReappearAfterEnteringAndExitingFreeObserve()
        {
            yield return PressKey(Key.Digit2);
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True, "Switching to Claude at desk preserves book.");

            // Walk ~1.2m so Claude explicitly closes and stows her book.
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 45; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            for (int i = 0; i < 30; i++) yield return null;

            Assert.That(_clActor.HasUserStowedDeskBook, Is.True);
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False);

            // Entering and exiting Free Observe in place must keep the book stowed!
            yield return PressKey(Key.V);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False, "Book must stay stowed in Free Observe.");
            yield return PressKey(Key.V);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.False, "Book must stay stowed after exiting Free Observe.");
        }

        [UnityTest]
        public IEnumerator SlowWalkTurnWithCompanion_UpdatesFormationHeadingWithout90DegLag()
        {
            _possession.InvitePartner(CharacterIds.Claude);
            yield return null;
            CompanionActorBrain clBrain = _clActor.GetComponent<CompanionActorBrain>();
            Assert.That(clBrain, Is.Not.Null);

            yield return PressKey(Key.C);
            Assert.That(_dsActor.Mover.IsDailySlowWalkActive, Is.True);

            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 90; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.D));
            for (int i = 0; i < 140; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            for (int i = 0; i < 60; i++) yield return null;

            Vector3 leaderFwd = _dsActor.transform.forward; leaderFwd.y = 0f;
            float angle = Vector3.Angle(clBrain.SmoothedLeaderForward, leaderFwd.normalized);
            Assert.That(angle, Is.LessThan(15f), $"Slow-walk turn should update companion formation heading (got {angle:F1} deg lag).");
        }

        private IEnumerator PressKey(Key key)
        {
            InputSystem.QueueStateEvent(_kb, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
        }

        private static void AssertValidPng(string path)
        {
            Assert.That(File.Exists(path), Is.True, $"Missing captured PNG at '{path}'.");
            byte[] bytes = File.ReadAllBytes(path);
            Assert.That(bytes.Length, Is.GreaterThan(100), "PNG file too small.");
            Assert.That(bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47, Is.True, "Invalid PNG header.");
        }
    }
}
