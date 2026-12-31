using System;
using System.Collections;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using UnityEngine;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// Continuous orbit-camera & movement helper for M3.10 capture clips.
    /// Every walk or pan starts strictly from the actual live yaw/pitch/distance of the previous frame
    /// (zero single-frame jumps) and samples real frame-to-frame camera yaw deltas for verification.
    /// </summary>
    internal sealed class M310CaptureCameraHelper
    {
        private ThirdPersonMover _mover;
        private SimpleOrbitCameraRig _cameraRig;
        private Camera _mainCam;
        private bool _hasPrevLiveYaw;
        private float _prevLiveYaw;

        public float CurrentYaw { get; private set; }
        public float CurrentPitch { get; private set; }
        public float CurrentDistance { get; private set; }
        public float MaxCameraYawStepDeg { get; private set; }

        public void Bind(ThirdPersonMover mover, SimpleOrbitCameraRig cameraRig, Camera mainCam)
        {
            _mover = mover;
            _cameraRig = cameraRig;
            _mainCam = mainCam;
            ResetMotionMetrics();
        }

        public void ResetMotionMetrics() { MaxCameraYawStepDeg = 0f; _hasPrevLiveYaw = false; }

        public void SampleLiveCameraYawStep()
        {
            if (_mainCam == null) return;
            Vector3 fwd = _mainCam.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) return;
            float liveYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            if (_hasPrevLiveYaw)
            {
                float step = Mathf.Abs(Mathf.DeltaAngle(_prevLiveYaw, liveYaw));
                if (step > MaxCameraYawStepDeg) MaxCameraYawStepDeg = step;
            }
            _prevLiveYaw = liveYaw;
            _hasPrevLiveYaw = true;
        }

        public void SnapOrbit(float yaw, float pitch, float distance) => ApplyOrbitStep(yaw, pitch, distance);

        public void SetFixedCamera(Vector3 camPos, Vector3 lookAt)
        {
            if (_cameraRig != null) _cameraRig.enabled = false;
            if (_mainCam != null)
            {
                _mainCam.transform.position = camPos;
                _mainCam.transform.LookAt(lookAt, Vector3.up);
            }
        }

        public void RestoreOrbitCamera() { if (_cameraRig != null) _cameraRig.enabled = true; }

        public IEnumerator PanOrbitFromCurrent(float duration, float targetYaw, float targetPitch, float targetDist)
        {
            float startYaw = CurrentYaw, startPitch = CurrentPitch, startDist = CurrentDistance;
            float t = 0f, safeDur = Mathf.Max(0.05f, duration);
            while (t < safeDur)
            {
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / safeDur));
                ApplyOrbitStep(Mathf.LerpAngle(startYaw, targetYaw, u), Mathf.Lerp(startPitch, targetPitch, u), Mathf.Lerp(startDist, targetDist, u));
                yield return null;
                t += Time.unscaledDeltaTime;
            }
            ApplyOrbitStep(targetYaw, targetPitch, targetDist);
        }

        public IEnumerator WalkTowardSmoothOrbit(
            Vector3 destination, float maxSeconds, float arriveRadius,
            float targetYaw, float targetPitch, float targetDist, float orbitDuration = -1f)
        {
            float startYaw = CurrentYaw, startPitch = CurrentPitch, startDist = CurrentDistance;
            float elapsed = 0f, safeOrbitDur = Mathf.Max(0.15f, orbitDuration > 0f ? orbitDuration : maxSeconds);
            while (elapsed < maxSeconds)
            {
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeOrbitDur));
                ApplyOrbitStep(Mathf.LerpAngle(startYaw, targetYaw, u), Mathf.Lerp(startPitch, targetPitch, u), Mathf.Lerp(startDist, targetDist, u));

                Vector3 to = destination - _mover.transform.position;
                to.y = 0f;
                if (to.magnitude <= arriveRadius) break;
                _mover.SetExternalInputOverride(true, ComputeCameraRelativeMove(to.normalized), false, false);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            _mover.SetExternalInputOverride(false);
        }

        public IEnumerator WalkDownRampWithMidJump(
            Vector3 destination, float maxSeconds, float arriveRadius, float jumpTriggerZ,
            float targetYaw, float targetPitch, float targetDist)
        {
            float startYaw = CurrentYaw, startPitch = CurrentPitch, startDist = CurrentDistance;
            float elapsed = 0f, safeDur = Mathf.Max(0.15f, maxSeconds), startJumpY = 0f, maxJumpHeight = 0f;
            bool jumpQueued = false, jumpedFrameGliding = false;
            int jumpCount = 0;

            Action onJumped = () => jumpCount++;
            _mover.Jumped += onJumped;
            try
            {
                while (elapsed < maxSeconds)
                {
                    float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDur));
                    ApplyOrbitStep(Mathf.LerpAngle(startYaw, targetYaw, u), Mathf.Lerp(startPitch, targetPitch, u), Mathf.Lerp(startDist, targetDist, u));

                    Vector3 to = destination - _mover.transform.position;
                    to.y = 0f;
                    if (to.magnitude <= arriveRadius && _mover.IsGrounded) break;

                    Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : Vector3.forward;
                    bool triggerJumpNow = !jumpQueued && _mover.transform.position.z >= jumpTriggerZ;
                    if (triggerJumpNow) { jumpQueued = true; startJumpY = _mover.transform.position.y; }

                    _mover.SetExternalInputOverride(true, ComputeCameraRelativeMove(dir), queueJump: triggerJumpNow, queueDodge: false);
                    yield return null;

                    if (triggerJumpNow) jumpedFrameGliding = _mover.IsGliding;
                    if (jumpQueued) maxJumpHeight = Mathf.Max(maxJumpHeight, _mover.transform.position.y - startJumpY);
                    elapsed += Time.unscaledDeltaTime;
                }
            }
            finally
            {
                _mover.Jumped -= onJumped;
                _mover.SetExternalInputOverride(false);
            }
            Debug.Log($"[ContextIsles M310Capture] Mid-ramp downhill jump: triggered={jumpQueued}, jumpCount={jumpCount}, firstFrameGliding={jumpedFrameGliding}, apexAboveStart={maxJumpHeight:F3}m");
        }

        public IEnumerator WalkToward(Vector3 destination, float maxSeconds, float arriveRadius)
        {
            float elapsed = 0f;
            while (elapsed < maxSeconds)
            {
                Vector3 to = destination - _mover.transform.position;
                to.y = 0f;
                if (to.magnitude <= arriveRadius) break;
                _mover.SetExternalInputOverride(true, ComputeCameraRelativeMove(to.normalized), false, false);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            _mover.SetExternalInputOverride(false);
        }

        public void FrameCharacterPortraitAngle(Transform charRoot, float dist, float angleDeg, float camHeightOffset, float lookHeightOffset)
        {
            Vector3 headPos = GetAvatarHeadPosition(charRoot);
            Vector3 dir = Quaternion.AngleAxis(angleDeg, Vector3.up) * FlatForward(charRoot);
            SetFixedCamera(headPos + dir * dist + Vector3.up * camHeightOffset, headPos + Vector3.up * lookHeightOffset);
        }

        public void FrameCharacterPortrait(Transform charRoot, float dist, float rightOffset, float camHeightOffset, float lookHeightOffset)
        {
            Vector3 headPos = GetAvatarHeadPosition(charRoot);
            Vector3 fwd = FlatForward(charRoot);
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            SetFixedCamera(headPos + fwd * dist + right * rightOffset + Vector3.up * camHeightOffset, headPos + Vector3.up * lookHeightOffset);
        }

        public static Vector3 GetAvatarHeadPosition(Transform charRoot)
        {
            if (charRoot != null)
            {
                Animator[] animators = charRoot.GetComponentsInChildren<Animator>(false);
                for (int i = 0; i < animators.Length; i++)
                {
                    if (animators[i] != null && animators[i].isHuman)
                    {
                        Transform head = animators[i].GetBoneTransform(HumanBodyBones.Head);
                        if (head != null) return head.position + Vector3.up * 0.06f;
                    }
                }
                return charRoot.position + Vector3.up * 1.38f;
            }
            return Vector3.up * 1.38f;
        }

        public static Vector3 ComputeCampApproachPoint(Vector3 npcPos, float distanceMeters)
        {
            Vector3 towardSpawn = new Vector3(0f, 8.08f, -37.0f) - npcPos;
            towardSpawn.y = 0f;
            Vector3 dir = towardSpawn.sqrMagnitude > 1e-4f ? towardSpawn.normalized : Vector3.back;
            Vector3 point = npcPos + dir * distanceMeters;
            point.y = 8.08f;
            return point;
        }

        private void ApplyOrbitStep(float yaw, float pitch, float dist)
        {
            CurrentYaw = yaw; CurrentPitch = pitch; CurrentDistance = dist;
            if (_cameraRig != null) { _cameraRig.enabled = true; _cameraRig.SetExternalOrbit(true, yaw, pitch, dist); }
        }

        private Vector2 ComputeCameraRelativeMove(Vector3 worldDir)
        {
            Transform camTr = _mainCam != null ? _mainCam.transform : _cameraRig.transform;
            Vector3 f = camTr.forward; f.y = 0f; f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            Vector3 r = camTr.right; r.y = 0f; r = r.sqrMagnitude > 1e-4f ? r.normalized : Vector3.right;
            return new Vector2(Vector3.Dot(worldDir, r), Vector3.Dot(worldDir, f));
        }

        private static Vector3 FlatForward(Transform t)
        {
            Vector3 fwd = t != null ? t.forward : Vector3.forward;
            fwd.y = 0f;
            return fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
        }
    }
}
