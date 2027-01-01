using System;
using System.Collections;
using System.Collections.Generic;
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
    /// Phase C1b acceptance tests for the spontaneous ~20s camp reading peek-and-share interaction:
    /// - Primary test starts from the REAL initial MainIsland state with ZERO manual staging,
    ///   ZERO Free Observe toggle, and ZERO ForceTriggerForTest().
    /// - Verifies instant zero-teleport cancellation on real movement ([W]) and switch ([2]).
    /// </summary>
    public sealed class PhaseCReadingInteractionPlayModeTests
    {
        private string _tempDir;
        private float _origStep;
        private Keyboard _kb;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;

        private MainIslandExpeditionController _expedition;
        private IslandResidentRegistry _registry;
        private DailyPossessionController _possession;
        private CampReadingInteractionDirector _readingDirector;
        private IslandCharacterActor _dsActor;
        private IslandCharacterActor _clActor;

        private static T FindSingle<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f; // crisp deterministic stepping for ~25s choreography
            _origBg = InputSystem.settings.backgroundBehavior;
            _origEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("PhaseC1bReadingKb");
            _kb.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_c1b_read_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 6; i++) yield return null;

            _expedition = FindSingle<MainIslandExpeditionController>();
            _registry = FindSingle<IslandResidentRegistry>();
            _possession = FindSingle<DailyPossessionController>();
            _readingDirector = FindSingle<CampReadingInteractionDirector>();
            _dsActor = _registry.FindById(CharacterIds.DeepSeek);
            _clActor = _registry.FindById(CharacterIds.Claude);
            _expedition.OverrideSavePathForTest(Path.Combine(_tempDir, "save.json"));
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
        public IEnumerator SpontaneousCampReading_TriggersNaturallyFromInitialState_AndCompletesAllFiveBeats()
        {
            Assert.That(_readingDirector, Is.Not.Null);
            Assert.That(_clActor.PerformanceDirector.CurrentState, Is.EqualTo(CampPerformanceState.Reading));
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True);

            var observedBeats = new List<ReadingBeat>();
            bool sawApproach = false;
            bool sawBookActiveDuringInteraction = true;

            // Step up to ~40s simulated time with ZERO inputs, ZERO staging, ZERO ForceTriggerForTest.
            for (int frame = 0; frame < 1200; frame++)
            {
                if (_readingDirector.IsPlaying)
                {
                    if (_readingDirector.IsApproaching) sawApproach = true;
                    if (_readingDirector.CurrentBeat != ReadingBeat.IdleSeparate
                        && !observedBeats.Contains(_readingDirector.CurrentBeat))
                    {
                        observedBeats.Add(_readingDirector.CurrentBeat);
                    }

                    if (!_clActor.PerformanceDirector.HasBookProp)
                    {
                        sawBookActiveDuringInteraction = false;
                    }
                }

                if (_readingDirector.HasCompletedOnce) break;
                yield return null;
            }

            Assert.That(sawApproach, Is.True, "DeepSeek should naturally walk over from the railing to Claude's desk.");
            Assert.That(sawBookActiveDuringInteraction, Is.True, "Claude must keep her handheld book visible throughout the reading vignette.");
            Assert.That(_readingDirector.HasCompletedOnce, Is.True, $"Expected full ~20s vignette to finish naturally (seen={string.Join(",", observedBeats)}).");
            CollectionAssert.AreEqual(
                new[]
                {
                    ReadingBeat.PeekIn,
                    ReadingBeat.ShiftAway,
                    ReadingBeat.LeanCloser,
                    ReadingBeat.SmileAndShare,
                    ReadingBeat.SettleBack
                },
                observedBeats);
            Assert.That(Vector3.Distance(_dsActor.transform.position, _clActor.transform.position), Is.LessThan(2.5f));
        }

        [UnityTest]
        public IEnumerator SpontaneousCampReading_CancelsImmediatelyOnMovementOrSwitch_WithoutTeleporting()
        {
            _readingDirector.SetIdleTriggerDelaysForTest(0.25f, 0.25f);
            for (int i = 0; i < 40 && !_readingDirector.IsPlaying; i++) yield return null;
            Assert.That(_readingDirector.IsPlaying, Is.True, "Interaction should start spontaneously while idle.");

            Vector3 dsMidPos = _dsActor.transform.position;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 3; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Assert.That(_readingDirector.IsPlaying, Is.False, "First W must cancel reading interaction immediately.");
            Assert.That(_readingDirector.CurrentBeat, Is.EqualTo(ReadingBeat.IdleSeparate));
            Assert.That(Vector3.Distance(_dsActor.transform.position, dsMidPos), Is.LessThan(1.0f), "Canceling must never teleport DeepSeek back to spawn.");

            // Now force trigger while checking [2] possession switch cancels cleanly without trapping Claude.
            _readingDirector.ForceTriggerForTest();
            yield return null;
            Assert.That(_readingDirector.IsPlaying, Is.True);

            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.Digit2));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            for (int i = 0; i < 3; i++) yield return null;

            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_readingDirector.IsPlaying, Is.False, "Switching characters must cancel the reading interaction.");
            Assert.That(_clActor.PerformanceDirector.HasBookProp, Is.True, "Switching to Claude at her desk should preserve her reading book.");
        }

        [UnityTest]
        public IEnumerator FreeObserveDuringReadingInteraction_DoesNotCancel_CompletesCleanly_AndDoesNotSelfWave()
        {
            FreeObservePhotoController photo = FindSingle<FreeObservePhotoController>();
            Assert.That(photo, Is.Not.Null);

            // Wait for natural spontaneous trigger from true initial state until PeekIn begins.
            for (int frame = 0; frame < 600 && _readingDirector.CurrentBeat != ReadingBeat.PeekIn; frame++)
            {
                yield return null;
            }
            Assert.That(_readingDirector.CurrentBeat, Is.EqualTo(ReadingBeat.PeekIn), "Expected spontaneous PeekIn beat.");

            // Press real Key.V mid-interaction — must NOT cancel reading vignette!
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.V));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Assert.That(photo.IsActive, Is.True, "Key.V must enter Free Observe.");
            Assert.That(_readingDirector.IsPlaying, Is.True, "Entering Free Observe mid-interaction must NOT cancel reading vignette.");

            // Let all remaining beats finish naturally in Free Observe.
            for (int frame = 0; frame < 900 && !_readingDirector.HasCompletedOnce; frame++)
            {
                yield return null;
            }
            Assert.That(_readingDirector.HasCompletedOnce, Is.True, "Reading vignette must complete cleanly while observing freely.");

            // Verify zero self-observer waving after completion in Free Observe.
            for (int frame = 0; frame < 30; frame++)
            {
                Assert.That(_dsActor.PerformanceDirector.IsWaveActive, Is.False,
                    "DeepSeek must never treat herself as an approaching player in Free Observe.");
                yield return null;
            }

            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.V));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
        }

        [UnityTest]
        public IEnumerator FreeObserveDuringReading_MovingCameraWithAWAndCapturingPhoto_DoesNotCancelReading()
        {
            FreeObservePhotoController photo = FindSingle<FreeObservePhotoController>();
            photo.AlbumStorage.OverrideAlbumDirectoryForTest(Path.Combine(_tempDir, "Album"));

            for (int frame = 0; frame < 600 && _readingDirector.CurrentBeat != ReadingBeat.PeekIn; frame++)
            {
                yield return null;
            }
            Assert.That(_readingDirector.CurrentBeat, Is.EqualTo(ReadingBeat.PeekIn));

            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.V));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
            Assert.That(photo.IsActive, Is.True);

            // Move Free Observe camera with real A/W keys and snap a photo mid-interaction.
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.A));
            for (int i = 0; i < 20; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 20; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
            Assert.That(_readingDirector.IsPlaying, Is.True, "Moving camera with A/W in Free Observe must NOT cancel reading.");

            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.P));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
            Assert.That(photo.CapturedPhotoCount, Is.EqualTo(1));
            Assert.That(_readingDirector.IsPlaying, Is.True, "Pressing P in Free Observe must NOT cancel reading.");

            for (int frame = 0; frame < 900 && !_readingDirector.HasCompletedOnce; frame++)
            {
                yield return null;
            }
            Assert.That(_readingDirector.HasCompletedOnce, Is.True);

            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.V));
            yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;
            Assert.That(photo.IsActive, Is.False);
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.DeepSeek));
        }

        [UnityTest]
        public IEnumerator StoppingNearBluePillarAfterWalkingAway_DoesNotPullDeepSeekBackToDesk()
        {
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.A));
            for (int i = 0; i < 36; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState(Key.W));
            for (int i = 0; i < 45; i++) yield return null;
            InputSystem.QueueStateEvent(_kb, new KeyboardState());
            yield return null;

            Vector3 parkedPos = _dsActor.transform.position;
            Assert.That(Vector2.Distance(new Vector2(parkedPos.x, parkedPos.z), new Vector2(_clActor.transform.position.x, _clActor.transform.position.z)),
                Is.GreaterThan(5.0f), "Player should have walked well away from Claude's desk.");

            // Wait ~12s simulated time (360 frames at 30fps captureDeltaTime).
            for (int f = 0; f < 360; f++) yield return null;

            Assert.That(_readingDirector.IsPlaying, Is.False, "DeepSeek must NOT be hijacked back to the desk after walking away.");
            Assert.That(Vector2.Distance(
                new Vector2(_dsActor.transform.position.x, _dsActor.transform.position.z),
                new Vector2(parkedPos.x, parkedPos.z)), Is.LessThan(0.5f));
        }
    }
}
