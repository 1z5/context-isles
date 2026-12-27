using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Diagnostics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// Integrated from Codex 9856103 review: verifies consecutive dodge animation timing
    /// (zero delayed phantom roll after movement stops) and 65s benchmark route containment.
    /// </summary>
    public sealed class M0TimingAndRouteReviewTests
    {
        private const int Hz = 60;
        private float _originalStep;
        private ThirdPersonMover _mover;
        private SimpleOrbitCameraRig _camera;

        private static T Part<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator LoadPlayground()
        {
            _originalStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / Hz;
            yield return SceneManager.LoadSceneAsync("M0Playground");
            for (int i = 0; i < 35; i++) yield return null;
            _mover = Part<ThirdPersonMover>();
            _camera = Part<SimpleOrbitCameraRig>();
        }

        [TearDown]
        public void ResetSettings()
        {
            if (_mover != null) _mover.SetExternalInputOverride(false);
            if (_camera != null) _camera.SetExternalOrbit(false);
            Time.captureDeltaTime = _originalStep;
        }

        [UnityTest]
        public IEnumerator TwoDodgesDoNotLeaveADelayedRollAfterMovementStops()
        {
#if UNITY_EDITOR
            string controllerPath = Path.Combine(Application.dataPath,
                "AssetsRestricted/FreeLicensed/Mixamo/Locomotion_Local.controller");
            string deepSeekPath = Path.Combine(Application.dataPath,
                "AssetsRestricted/CommunityNC/DeepSeekChan/DeepSeek-chan.vrm");
            if (!File.Exists(controllerPath) || !File.Exists(deepSeekPath))
            {
                Assert.Pass("Clean-clone mode without local VRM / Mixamo controller.");
                yield break;
            }
#endif
            Animator animator = _mover.GetComponent<CharacterLocomotionAnimator>().BoundAnimator;
            Assert.That(animator, Is.Not.Null, "此项需要本机 VRM 覆盖表与 Mixamo 控制器。");
            CharacterController controller = _mover.GetComponent<CharacterController>();
            controller.enabled = false;
            _mover.transform.SetPositionAndRotation(new Vector3(0f, 0.05f, -5f), Quaternion.identity);
            controller.enabled = true;
            Physics.SyncTransforms();
            for (int i = 0; i < 15; i++) yield return null;

            int accepted = 0;
            void CountDodge() => accepted++;
            _mover.Dodged += CountDodge;
            int dodge = Animator.StringToHash("Dodge");
            bool rolling = false;
            List<int> starts = new List<int>();
            List<int> delayed = new List<int>();
            try
            {
                for (int frame = 1; frame <= 110; frame++)
                {
                    _mover.SetExternalInputOverride(true, Vector2.zero, queueDodge: frame == 1 || frame == 40);
                    yield return null;
                    AnimatorStateInfo state = animator.IsInTransition(0)
                        ? animator.GetNextAnimatorStateInfo(0)
                        : animator.GetCurrentAnimatorStateInfo(0);
                    bool now = state.shortNameHash == dodge;
                    if (now && !rolling)
                    {
                        starts.Add(frame);
                        if (!_mover.IsDodging) delayed.Add(frame);
                    }
                    rolling = now;
                }
            }
            finally
            {
                _mover.Dodged -= CountDodge;
            }
            Assert.That(accepted, Is.EqualTo(2));
            Assert.That(starts.Count, Is.EqualTo(2), $"期望两次闪避均及时触发 Dodge 动画，实际启动帧: {string.Join(", ", starts)}");
            Assert.That(delayed, Is.Empty,
                $"输入帧为 1 和 40，进入翻滚的帧为 {string.Join(", ", starts)}。位移结束后不应再启动新翻滚。");
        }

        [UnityTest]
        public IEnumerator BenchmarkRouteNeverFallsOffTheIsland()
        {
            M0StandaloneBenchmarkRunner runner = Part<M0StandaloneBenchmarkRunner>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Bind(string field, object value)
            {
                FieldInfo info = runner.GetType().GetField(field, flags);
                Assert.That(info, Is.Not.Null, $"请更新测试绑定 {field}。");
                info.SetValue(runner, value);
            }
            Bind("_mover", _mover);
            Bind("_cameraRig", _camera);
            Bind("_switcher", Part<PartyCharacterSwitcher>());
            Bind("_spawner", Part<CharacterAvatarSpawner>());
            MethodInfo method = runner.GetType().GetMethod("DriveDeterministicRoute", flags);
            Assert.That(method, Is.Not.Null);
            Action<float> drive = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), runner, method);
            Vector3 last = _mover.transform.position;
            List<string> resets = new List<string>();
            float radius = 0f;
            for (int frame = 1; frame <= 65 * Hz; frame++)
            {
                float elapsed = (float)frame / Hz;
                drive(elapsed);
                yield return null;
                Vector3 now = _mover.transform.position;
                radius = Mathf.Max(radius, new Vector2(now.x, now.z).magnitude);
                if (last.y < -2f && Vector3.Distance(last, now) > 5f && now.magnitude < 1f)
                    resets.Add($"{elapsed:F2}s");
                last = now;
            }
            Assert.That(resets, Is.Empty,
                $"固定路线出现掉落回城，最大半径 {radius:F2} 米，复位时刻 {string.Join(", ", resets)}。");
        }
    }
}
