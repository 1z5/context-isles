using System.Collections;
using System.IO;
using System.Linq;
using ContextIsles.Runtime.Characters;
using NUnit.Framework;
using UniVRM10;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// M0PlayMode regression tests (includes the 5 Codex 1f4bd39 review tests
    /// plus grounding & Mixamo Humanoid locomotion verification).
    /// </summary>
    public sealed class M0PlaygroundPlayModeTests
    {
        private Keyboard _keyboard;
        private Keyboard _previousKeyboard;
        private float _previousDelta;
        private InputSettings.BackgroundBehavior _previousBackground;
#if UNITY_EDITOR
        private InputSettings.EditorInputBehaviorInPlayMode _previousEditorInput;
#endif
        private ThirdPersonMover _mover;
        private CharacterController _controller;

        private static T[] Components<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

        [UnitySetUp]
        public IEnumerator LoadPlayground()
        {
            _previousDelta = Time.captureDeltaTime;
            _previousBackground = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            _previousEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _previousKeyboard = Keyboard.current;
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();
            Time.captureDeltaTime = 1f / 60f;
            yield return SceneManager.LoadSceneAsync("M0Playground");
            for (int i = 0; i < 24; i++) yield return null;
            _mover = Components<ThirdPersonMover>().Single();
            _controller = _mover.GetComponent<CharacterController>();
            Assert.That(_controller, Is.Not.Null);
        }

        [TearDown]
        public void RestoreInputs()
        {
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            if (_previousKeyboard != null && _previousKeyboard.added) _previousKeyboard.MakeCurrent();
            Time.captureDeltaTime = _previousDelta;
            InputSystem.settings.backgroundBehavior = _previousBackground;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = _previousEditorInput;
#endif
        }

        private void Place(Vector3 position)
        {
            _controller.enabled = false;
            _mover.transform.SetPositionAndRotation(position, Quaternion.identity);
            _controller.enabled = true;
            Physics.SyncTransforms();
        }

        private void SetKeys(params Key[] keys) =>
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(keys));

        [UnityTest]
        public IEnumerator SceneSpawnsVisualMatchingLocalModelAvailability()
        {
            GameObject visual = Components<CharacterAvatarSpawner>().Single().SpawnedInstance;
            Assert.That(visual, Is.Not.Null);
            Assert.That(visual.GetComponentsInChildren<Renderer>().Any(r => r.enabled), Is.True);
#if UNITY_EDITOR
            string path = Path.Combine(Application.dataPath,
                "AssetsRestricted/CommunityNC/DeepSeekChan/DeepSeek-chan.vrm");
            bool hasModel = File.Exists(path);
            bool hasVrm = visual.GetComponentInChildren<Vrm10Instance>(true) != null;
            Assert.That(hasVrm, Is.EqualTo(hasModel),
                "本机 VRM 与公开占位体的选择和磁盘上的模型状态不一致，请检查导入错误和覆盖表。");
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator MoveThenJumpAndLand()
        {
            Vector3 start = _mover.transform.position;
            SetKeys(Key.W);
            for (int i = 0; i < 30; i++) yield return null;
            SetKeys();
            yield return null;
            Assert.That(_mover.transform.position.z - start.z, Is.GreaterThan(2f));
            float floor = _mover.transform.position.y;
            SetKeys(Key.Space);
            yield return null;
            SetKeys();
            float high = 0f;
            for (int i = 0; i < 65; i++)
            {
                yield return null;
                high = Mathf.Max(high, _mover.transform.position.y - floor);
            }
            Assert.That(high, Is.GreaterThan(0.8f));
            Assert.That(_controller.isGrounded, Is.True);
            Assert.That(_mover.transform.position.y, Is.EqualTo(floor).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator DodgeDistanceVariesByAtMostTwoCentimeters()
        {
            // Include 80 Hz (dt = 0.0125s, exact divisor of 0.25s) to catch zero-remainder end-frame velocity bugs.
            int[] rates = { 30, 60, 80, 120 };
            float[] distances = new float[rates.Length];
            for (int index = 0; index < rates.Length; index++)
            {
                int hz = rates[index];
                Time.captureDeltaTime = 1f / hz;
                Place(new Vector3(0f, 0.05f, 0f));
                for (int i = 0; i < hz; i++) yield return null;
                float start = _mover.transform.position.z;
                SetKeys(Key.LeftShift);
                yield return null;
                SetKeys();
                for (int i = 0; i < hz / 2; i++) yield return null;
                distances[index] = _mover.transform.position.z - start;
            }
            string values = string.Join(" / ", distances.Select(d => d.ToString("F4")));
            Assert.That(distances.Min(), Is.GreaterThan(0.5f), "缺少有效闪避输入。");
            Assert.That(distances.Max() - distances.Min(), Is.LessThanOrEqualTo(0.02f),
                $"30 / 60 / 80 / 120 Hz 闪避距离 {values} 米。");
        }

        [UnityTest]
        public IEnumerator CameraStaysOutsideMidPlatform()
        {
            BoxCollider wall = Components<BoxCollider>().Single(c => c.name == "Platform_Mid");
            Vector3 face = wall.bounds.center;
            Place(new Vector3(face.x, 0.05f, wall.bounds.max.z + 0.65f));
            for (int i = 0; i < 16; i++) yield return null;
            Assert.That(Camera.main, Is.Not.Null);
            Vector3 position = Camera.main.transform.position;
            Assert.That(wall.bounds.Contains(position), Is.False,
                $"镜头 {position:F4} 进入中平台，平台前缘 z={wall.bounds.max.z:F2}。");
        }

        [UnityTest]
        public IEnumerator LeavingPlaygroundDoesNotCauseEndlessFall()
        {
            Place(new Vector3(0f, 0.05f, 29.3f));
            SetKeys(Key.W);
            for (int i = 0; i < 45; i++) yield return null;
            SetKeys();
            for (int i = 0; i < 80; i++) yield return null;
            Assert.That(_mover.transform.position.y, Is.GreaterThan(-5f),
                "建议为灰盒增加边界或跌落复位，避免在场外持续下坠。");
        }

        [UnityTest]
        public IEnumerator DeepSeekVisual_FeetGroundedAndLocomotionAnimatorActiveWhenLocalClipsExist()
        {
            CharacterAvatarSpawner spawner = Components<CharacterAvatarSpawner>().Single();
            GameObject visual = spawner.SpawnedInstance;
            Assert.That(visual, Is.Not.Null);

            Assert.That(CharacterAvatarSpawner.TryMeasureExactMeshVerticalSpan(visual, out float minY, out float maxY), Is.True);
            Assert.That(Mathf.Abs(minY), Is.LessThanOrEqualTo(0.08f), $"Expected grounded feet near y=0, measured minY={minY:F4}m.");
            Assert.That(maxY - minY, Is.EqualTo(spawner.CharacterData.TargetHeightMeters).Within(0.18f),
                $"Unexpected visual height: {(maxY - minY):F4}m.");

#if UNITY_EDITOR
            string controllerPath = Path.Combine(Application.dataPath,
                "AssetsRestricted/FreeLicensed/Mixamo/Locomotion_Local.controller");
            if (File.Exists(controllerPath))
            {
                CharacterLocomotionAnimator loco = _mover.GetComponent<CharacterLocomotionAnimator>();
                Assert.That(loco, Is.Not.Null);
                Animator animator = loco.BoundAnimator;
                Assert.That(animator, Is.Not.Null, "Locomotion_Local.controller exists but Animator was not bound.");
                Assert.That(animator.isHuman, Is.True);
                Assert.That(animator.applyRootMotion, Is.False);

                Transform leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Assert.That(leftUpperLeg, Is.Not.Null);
                Quaternion idleLegRot = leftUpperLeg.localRotation;

                SetKeys(Key.W);
                for (int i = 0; i < 20; i++) yield return null;
                float speedParam = animator.GetFloat("Speed");
                float legAngleDelta = Quaternion.Angle(idleLegRot, leftUpperLeg.localRotation);
                SetKeys();

                Assert.That(speedParam, Is.GreaterThan(0.5f), $"Expected Animator Speed > 0.5 while running, got {speedParam:F3}.");
                Assert.That(legAngleDelta, Is.GreaterThan(5f), $"Expected leg bone rotation while running (exited T-Pose), got {legAngleDelta:F2} deg.");
            }
#endif
        }
    }
}
