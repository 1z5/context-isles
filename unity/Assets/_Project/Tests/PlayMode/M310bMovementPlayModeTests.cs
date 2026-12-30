using System;
using System.Collections;
using System.IO;
using System.Linq;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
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
    /// M3.10b movement & traversal regression suite verifying downhill ramp jump reliability across
    /// 30 / 60 / 120 Hz fixed simulation steps using real Unity InputSystem keyboard events (exercising
    /// the exact non-external player ReadMoveInput / ReadJumpPressed / ReadJumpHeld / IsGliding path).
    /// </summary>
    public sealed class M310bMovementPlayModeTests
    {
        private string _tempDir;
        private string _savePath;
        private float _origStep;
        private Keyboard _kb;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;

        private ThirdPersonMover _mover;
        private SimpleOrbitCameraRig _cameraRig;
        private MainIslandExpeditionController _expedition;
        private TimeScaleManager _timeScale;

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
            _kb = InputSystem.AddDevice<Keyboard>();
            _kb.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_m310b_move_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _savePath = Path.Combine(_tempDir, "save.json");

            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 8; i++) yield return null;

            _mover = FindSingle<ThirdPersonMover>();
            _cameraRig = FindSingle<SimpleOrbitCameraRig>();
            _expedition = FindSingle<MainIslandExpeditionController>();
            _timeScale = FindSingle<TimeScaleManager>();
            _expedition.OverrideSavePathForTest(_savePath);
            _mover.SetExternalInputOverride(false);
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

            if (_timeScale != null) _timeScale.ResetAll();
            InputSystem.settings.backgroundBehavior = _origBg;
            InputSystem.settings.editorInputBehaviorInPlayMode = _origEditorInput;
            Time.captureDeltaTime = _origStep;

            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator DownhillRampJump_SucceedsFourOfFour_Across30Hz60Hz120Hz()
        {
            int[] frequencies = { 30, 60, 120 };
            for (int f = 0; f < frequencies.Length; f++)
            {
                int hz = frequencies[f];
                for (int delay = 0; delay <= 3; delay++)
                {
                    yield return AssertDownhillJumpCase(
                        label: $"StraightRamp_{hz}Hz_delay{delay}",
                        hz: hz,
                        startPos: new Vector3(9.0f, 8.08f, -26.0f),
                        camYaw: 0f,
                        moveKeys: new[] { Key.W },
                        triggerZ: -18.5f,
                        delayFrames: delay);
                }
            }
        }

        [UnityTest]
        public IEnumerator DiagonalDownhillRamp_RampTopSeam_AndFlatGround_AllJumpCleanlyAt60Hz()
        {
            // 1. Diagonal downhill ramp (W + D with camYaw=-22 -> ~23 deg east of +Z, staying centered inside x=6.2..11.8).
            yield return AssertDownhillJumpCase(
                label: "DiagonalRamp_60Hz",
                hz: 60,
                startPos: new Vector3(7.2f, 8.08f, -24.5f),
                camYaw: -22f,
                moveKeys: new[] { Key.W, Key.D },
                triggerZ: -18.5f,
                delayFrames: 1);

            // 2. Ramp-top transition seam (z ≈ -23.0 where flat CampPlateau meets 26.6 deg ramp).
            yield return AssertDownhillJumpCase(
                label: "RampTopSeam_60Hz",
                hz: 60,
                startPos: new Vector3(9.0f, 8.08f, -26.5f),
                camYaw: 0f,
                moveKeys: new[] { Key.W },
                triggerZ: -23.15f,
                delayFrames: 0);

            // 3. Flat Camp ground control (z ≈ -27.0).
            yield return AssertDownhillJumpCase(
                label: "FlatGround_60Hz",
                hz: 60,
                startPos: new Vector3(9.0f, 8.08f, -30.5f),
                camYaw: 0f,
                moveKeys: new[] { Key.W },
                triggerZ: -27.0f,
                delayFrames: 0);
        }

        [UnityTest]
        public IEnumerator GenuineOffCliffFall_EngagesGlideAndCapsFallSpeed_WithoutSlopePullDown()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return ResetPlayerForRealInput(new Vector3(-10.4f, 8.08f, -34.0f), Vector3.left, camYaw: -90f);

            // Run straight west (-X) off CampPlateau cliff edge (x = -12.0).
            SetKeys(Key.W);
            bool steppedOffCliff = false;
            float firstOffCliffVy = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                if (_mover.transform.position.x < -12.25f)
                {
                    steppedOffCliff = true;
                    firstOffCliffVy = _mover.VerticalVelocity;
                    break;
                }
            }

            Assert.That(steppedOffCliff, Is.True, $"Expected player to walk off west Camp cliff (pos={_mover.transform.position:F2}).");
            Assert.That(firstOffCliffVy, Is.GreaterThan(-6.0f),
                $"Cliff departure must NOT violently pull player downward via slope snap (vy={firstOffCliffVy:F2}).");

            // Hold Space while falling off cliff -> must engage glider cleanly and cap descent near -2.4 m/s.
            SetKeys(Key.W, Key.Space);
            bool sawGliding = false;
            float minGlideVy = 0f;
            for (int i = 0; i < 45; i++)
            {
                yield return null;
                if (_mover.IsGliding)
                {
                    sawGliding = true;
                    minGlideVy = Mathf.Min(minGlideVy, _mover.VerticalVelocity);
                }
            }

            SetKeys();
            yield return null;

            Assert.That(sawGliding, Is.True, "Holding Space while genuinely falling off a cliff must engage glider.");
            Assert.That(minGlideVy, Is.GreaterThanOrEqualTo(-2.55f),
                $"Gliding fall velocity must stay capped near -2.4 m/s (saw {minGlideVy:F2}).");
            Assert.That(_mover.transform.position.y, Is.GreaterThan(4.0f),
                $"Gliding off 8m cliff for 0.75s should descend gently, not plummet (y={_mover.transform.position.y:F2}).");
        }

        [UnityTest]
        public IEnumerator MidairSecondSpacePress_NeverDoubleJumps()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return ResetPlayerForRealInput(new Vector3(0f, 8.08f, -36.0f), Vector3.forward, camYaw: 0f);

            int jumpCount = 0;
            Action onJump = () => jumpCount++;
            _mover.Jumped += onJump;
            try
            {
                // First ground jump.
                SetKeys(Key.Space);
                yield return null;
                Assert.That(jumpCount, Is.EqualTo(1), "Initial ground jump must succeed.");
                Assert.That(_mover.IsGliding, Is.False, "Initial jump frame must not glide.");

                // Release Space while ascending midair.
                SetKeys();
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(_mover.IsGrounded, Is.False, "Player should be clearly airborne after jumping.");

                // Press Space again midair (ascending) -> must NOT double-jump.
                SetKeys(Key.Space);
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(jumpCount, Is.EqualTo(1), "Midair Space press during ascent must NEVER double-jump.");

                // Release and press again during descent -> still must NOT double-jump.
                SetKeys();
                for (int i = 0; i < 16; i++) yield return null;
                SetKeys(Key.Space);
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(jumpCount, Is.EqualTo(1), "Midair Space press during descent must NEVER double-jump.");
            }
            finally
            {
                _mover.Jumped -= onJump;
                SetKeys();
            }
        }

        private IEnumerator AssertDownhillJumpCase(
            string label,
            int hz,
            Vector3 startPos,
            float camYaw,
            Key[] moveKeys,
            float triggerZ,
            int delayFrames)
        {
            Time.captureDeltaTime = 1f / hz;
            yield return ResetPlayerForRealInput(startPos, Vector3.forward, camYaw);

            // Run continuously at full speed until reaching triggerZ.
            SetKeys(moveKeys);
            int maxRunFrames = hz * 5;
            bool reached = false;
            for (int i = 0; i < maxRunFrames; i++)
            {
                yield return null;
                if (_mover.transform.position.z >= triggerZ)
                {
                    reached = true;
                    break;
                }
            }

            Assert.That(reached, Is.True, $"{label}: failed to reach z={triggerZ:F2} (ended at {_mover.transform.position:F2}).");

            for (int d = 0; d < delayFrames; d++) yield return null;

            float startY = _mover.transform.position.y;
            int jumpCount = 0;
            Action onJump = () => jumpCount++;
            _mover.Jumped += onJump;
            bool firstIsGliding = false;
            float maxHeightAboveStart = 0f;

            try
            {
                // Hold move keys + Space for 5 consecutive frames (exact jump.csv protocol).
                Key[] jumpKeys = new Key[moveKeys.Length + 1];
                Array.Copy(moveKeys, jumpKeys, moveKeys.Length);
                jumpKeys[moveKeys.Length] = Key.Space;
                SetKeys(jumpKeys);

                for (int h = 0; h < 5; h++)
                {
                    yield return null;
                    if (h == 0) firstIsGliding = _mover.IsGliding;
                    maxHeightAboveStart = Mathf.Max(maxHeightAboveStart, _mover.transform.position.y - startY);
                }

                // Release Space and sample apex over the next ~0.45s.
                SetKeys(moveKeys);
                int postFrames = Mathf.Max(12, Mathf.CeilToInt(hz * 0.45f));
                for (int p = 0; p < postFrames; p++)
                {
                    yield return null;
                    maxHeightAboveStart = Mathf.Max(maxHeightAboveStart, _mover.transform.position.y - startY);
                }
            }
            finally
            {
                _mover.Jumped -= onJump;
                SetKeys();
            }

            Assert.That(jumpCount, Is.EqualTo(1),
                $"{label}: expected 1 jump on Space press, got {jumpCount} (firstIsGliding={firstIsGliding}, apex={maxHeightAboveStart:F3}m).");
            Assert.That(firstIsGliding, Is.False,
                $"{label}: Space press was misclassified as glide on first frame!");
            Assert.That(maxHeightAboveStart, Is.GreaterThan(0.8f),
                $"{label}: expected clear airborne jump apex > 0.8m above startY, got {maxHeightAboveStart:F3}m.");
        }

        private IEnumerator ResetPlayerForRealInput(Vector3 pos, Vector3 face, float camYaw)
        {
            SetKeys();
            _mover.SetExternalInputOverride(false);
            _mover.TeleportTo(pos, face);
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, camYaw, 14f, 5.0f);
            for (int i = 0; i < 4; i++) yield return null;
        }

        private void SetKeys(params Key[] keys)
            => InputSystem.QueueStateEvent(_kb, new KeyboardState(keys));
    }
}
