using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.CameraRig
{
    /// <summary>
    /// Third-person orbit camera rig driven by Input System with SphereCast wall avoidance.
    /// Cursor: M0Playground locks on left click; CombatSandbox locks on start (LMB is reserved for attacks).
    /// Alt toggles cursor lock, Esc releases it. Tab toggles Boss lock-on (MMB is reserved for free-look drag),
    /// and while locked the mouse no longer fights the auto-yaw.
    /// </summary>
    public sealed class SimpleOrbitCameraRig : MonoBehaviour
    {
        [SerializeField] private Transform _target;
        [SerializeField] private Vector3 _pivotOffset = new Vector3(0f, 1.32f, 0f);
        [SerializeField] private float _distance = 4.2f;
        [SerializeField] private float _minDistance = 2.0f;
        [SerializeField] private float _maxDistance = 8.0f;
        [SerializeField] private float _yawSensitivity = 0.16f;
        [SerializeField] private float _pitchSensitivity = 0.12f;
        [SerializeField] private float _minPitch = -25f;
        [SerializeField] private float _maxPitch = 65f;
        [SerializeField] private float _zoomStep = 0.45f;
        [SerializeField] private float _collisionRadius = 0.20f;
        [SerializeField] private float _minCollisionDistance = 0.15f;
        [SerializeField] private float _collisionRecoverSpeed = 10f;
        [SerializeField] private LayerMask _collisionMask = ~0;
        [SerializeField] private float _initialYaw;
        [SerializeField] private bool _useExplicitInitialYaw;
        [SerializeField] private bool _lockCursorOnLeftClick = true;
        [SerializeField] private bool _lockCursorOnStart;
        [SerializeField] private Transform _lockOnCandidate;
        [SerializeField] private bool _enableScreenShake = true;

        private float _yaw;
        private float _pitch = 16f;
        private float _currentDistance;
        private bool _cursorLocked;
        private bool _externalOrbitEnabled;
        private bool _isTargetLocked;
        private bool _isUiPaused;
        private bool _cinematicOverride;
        private float _baseFieldOfView = 55f;
        private Camera _attachedCamera;
        private float _shakeAmplitude;
        private float _shakeRemainingUnscaled;
        private float _impactZoomDelta;
        private float _impactZoomRemainingUnscaled;
        private float _impactZoomDuration;
        private Vector3 _smoothPivotFrom;
        private float _smoothBlendElapsed = 1f;
        private float _smoothBlendDuration;
        private bool _isSmoothTransitioning;
        private bool _softFramingActive;
        private bool _softFramingSavedDistanceValid;
        private float _preSoftFramingDistance;
        private Vector3 _softFramingPivot;
        private float _softFramingYaw;
#if UNITY_WEBGL && !UNITY_EDITOR
        private Vector2 _webglLeftDownPos;
        private bool _webglLeftDragging;
#endif
        private float _softFramingPitch;
        private float _softFramingDistance;

        public Transform CurrentTarget => _target;
        public Vector3 CurrentPivotPosition { get; private set; }
        public bool IsSmoothTransitioning => _isSmoothTransitioning;
        public bool IsSoftFramingActive => _softFramingActive;
        public float CurrentYaw => _yaw;
        public float CurrentPitch => _pitch;
        public float DesiredDistance => _distance;

        public void SetSoftFramingHint(bool active, Vector3 worldPivot = default, float desiredYaw = 0f, float desiredPitch = 11f, float desiredDistance = 2.85f)
        {
            if (active)
            {
                if (!_softFramingActive)
                {
                    _preSoftFramingDistance = _distance;
                    _softFramingSavedDistanceValid = true;
                }

                _softFramingActive = true;
                _softFramingPivot = worldPivot;
                _softFramingYaw = desiredYaw;
                _softFramingPitch = Mathf.Clamp(desiredPitch, _minPitch, _maxPitch);
                _softFramingDistance = Mathf.Clamp(desiredDistance, 1.65f, _maxDistance);
            }
            else if (_softFramingActive)
            {
                _softFramingActive = false;
                if (_softFramingSavedDistanceValid)
                {
                    _distance = Mathf.Clamp(_preSoftFramingDistance, _minDistance, _maxDistance);
                    _softFramingSavedDistanceValid = false;
                }
            }
        }

        public void CaptureOrbitState(out float yaw, out float pitch, out float distance)
        {
            yaw = _yaw;
            pitch = _pitch;
            distance = _distance;
        }

        public void RestoreOrbitState(float yaw, float pitch, float distance, Transform target)
        {
            _yaw = yaw;
            _pitch = Mathf.Clamp(pitch, _minPitch, _maxPitch);
            _distance = Mathf.Clamp(distance, _minDistance, _maxDistance);
            _currentDistance = _distance;
            _isTargetLocked = false;
            SetTargetImmediate(target);
        }

        public bool IsTargetLocked => _isTargetLocked && _lockOnCandidate != null && _lockOnCandidate.gameObject.activeInHierarchy;
        public bool IsCursorLocked => Cursor.lockState == CursorLockMode.Locked;
#if UNITY_WEBGL && !UNITY_EDITOR
        public bool RequiresClickToRelock => false;
#else
        public bool RequiresClickToRelock => !_isUiPaused && !_cinematicOverride && _lockCursorOnStart && !Application.isBatchMode && Cursor.lockState != CursorLockMode.Locked;
#endif
        public bool IsUiPaused { get => _isUiPaused; set => _isUiPaused = value; }
        public bool IsCinematicOverride => _cinematicOverride;

        public void SetCinematicOverride(bool active)
        {
            _cinematicOverride = active;
            if (!active && _attachedCamera != null)
            {
                _attachedCamera.fieldOfView = _baseFieldOfView;
            }
        }
        public bool ScreenShakeEnabled
        {
            get => _enableScreenShake;
            set => _enableScreenShake = value;
        }

        public void LockCursor() => SetCursorLock(true);
        public void UnlockCursor() => SetCursorLock(false);

        public void SetLockOnCandidate(Transform candidate)
        {
            if (_lockOnCandidate == candidate) return;
            _lockOnCandidate = candidate;
            if (_lockOnCandidate == null || !_lockOnCandidate.gameObject.activeInHierarchy)
            {
                _isTargetLocked = false;
            }
        }

        public void TriggerShake(float amplitude, float durationUnscaled)
        {
            if (!_enableScreenShake || amplitude <= 0f || durationUnscaled <= 0f)
            {
                return;
            }

            _shakeAmplitude = Mathf.Max(_shakeAmplitude, amplitude);
            _shakeRemainingUnscaled = Mathf.Max(_shakeRemainingUnscaled, durationUnscaled);
        }

        public void TriggerImpactZoom(float fovDelta, float durationUnscaled)
        {
            if (Mathf.Abs(fovDelta) < 0.1f || durationUnscaled <= 0.02f) return;
            _impactZoomDelta = fovDelta;
            _impactZoomDuration = durationUnscaled;
            _impactZoomRemainingUnscaled = durationUnscaled;
        }

        public void SetTargetImmediate(Transform target)
        {
            _target = target;
            _isSmoothTransitioning = false;
            _smoothBlendElapsed = 1f;
            _currentDistance = _distance;
            if (_target != null) CurrentPivotPosition = _target.position + _pivotOffset;
        }

        public void SetTargetSmooth(Transform target, float transitionSeconds = 0.35f)
        {
            if (target == null || target == _target) return;
            if (_target == null || transitionSeconds <= 0.01f)
            {
                SetTargetImmediate(target);
                return;
            }

            _smoothPivotFrom = CurrentPivotPosition.sqrMagnitude > 0.0001f ? CurrentPivotPosition : (_target.position + _pivotOffset);
            _target = target;
            _smoothBlendElapsed = 0f;
            _smoothBlendDuration = Mathf.Max(0.05f, transitionSeconds);
            _isSmoothTransitioning = true;
        }

        public void SetTargetLocked(bool locked)
        {
            _isTargetLocked = locked && _lockOnCandidate != null;
        }

        public void SetExternalOrbit(bool enabled, float yaw = 0f, float pitch = 16f, float distance = 4.2f)
        {
            _externalOrbitEnabled = enabled;
            if (enabled)
            {
                _yaw = yaw;
                _pitch = Mathf.Clamp(pitch, _minPitch, _maxPitch);
                _distance = Mathf.Clamp(distance, _minDistance, _maxDistance);
            }
        }

#if UNITY_EDITOR
        public void SetTargetForEditor(Transform target, float initialYaw = 0f, float initialPitch = 16f, float initialDistance = 4.2f)
        {
            _target = target;
            _initialYaw = initialYaw;
            _useExplicitInitialYaw = true;
            _yaw = initialYaw;
            _pitch = initialPitch;
            _distance = initialDistance;
            _currentDistance = initialDistance;
        }

        public void ConfigureCombatCameraForEditor(Transform lockOnCandidate, bool lockCursorOnLeftClick = false, bool lockCursorOnStart = true)
        {
            _lockOnCandidate = lockOnCandidate;
            _lockCursorOnLeftClick = lockCursorOnLeftClick;
            _lockCursorOnStart = lockCursorOnStart;
        }
#endif

        private void Start()
        {
            _attachedCamera = GetComponent<Camera>();
            if (_attachedCamera != null) _baseFieldOfView = _attachedCamera.fieldOfView;
            _yaw = (_useExplicitInitialYaw || _target == null) ? _initialYaw : _target.eulerAngles.y;
            _currentDistance = _distance;
            if (_lockCursorOnStart && !Application.isBatchMode)
            {
                SetCursorLock(true);
            }
        }

        private void LateUpdate()
        {
            if (_target == null || _cinematicOverride)
            {
                return;
            }

            if (!_externalOrbitEnabled && !_isUiPaused)
            {
                HandleCursorToggle();
                HandleLockOnToggle();
                HandleLookAndZoom();
            }

            Vector3 desiredPivot = _target.position + _pivotOffset;
            Vector3 pivot;
            if (_softFramingActive && !_externalOrbitEnabled && !_isUiPaused)
            {
                float dt = Time.unscaledDeltaTime;
                pivot = Vector3.Lerp(
                    CurrentPivotPosition.sqrMagnitude > 0.0001f ? CurrentPivotPosition : desiredPivot,
                    _softFramingPivot,
                    1f - Mathf.Exp(-2.2f * dt));
                _yaw = Mathf.LerpAngle(_yaw, _softFramingYaw, 1f - Mathf.Exp(-2.0f * dt));
                _pitch = Mathf.Lerp(_pitch, _softFramingPitch, 1f - Mathf.Exp(-2.0f * dt));
                _distance = Mathf.Lerp(_distance, _softFramingDistance, 1f - Mathf.Exp(-2.0f * dt));
            }
            else if (_isSmoothTransitioning)
            {
                _smoothBlendElapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_smoothBlendElapsed / _smoothBlendDuration);
                float eased = Mathf.SmoothStep(0f, 1f, u);
                pivot = Vector3.Lerp(_smoothPivotFrom, desiredPivot, eased);
                if (u >= 1f) _isSmoothTransitioning = false;
            }
            else
            {
                pivot = desiredPivot;
            }

            CurrentPivotPosition = pivot;
            if (!_externalOrbitEnabled && IsTargetLocked)
            {
                Vector3 toLock = _lockOnCandidate.position - _target.position;
                toLock.y = 0f;
                if (toLock.sqrMagnitude > 0.25f)
                {
                    float desiredYaw = Mathf.Atan2(toLock.x, toLock.z) * Mathf.Rad2Deg;
                    _yaw = Mathf.LerpAngle(_yaw, desiredYaw, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
                    _pitch = Mathf.Lerp(_pitch, 18f, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
                }
            }

            Quaternion orbitRotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 rayDir = (orbitRotation * Vector3.back).normalized;

            float allowedDistance = ComputeSafeDistance(pivot, rayDir, _distance);

            // Snap inward immediately to avoid any single-frame wall penetration; recover smoothly outward.
            if (allowedDistance < _currentDistance)
            {
                _currentDistance = allowedDistance;
            }
            else
            {
                _currentDistance = Mathf.MoveTowards(_currentDistance, allowedDistance, _collisionRecoverSpeed * Time.unscaledDeltaTime);
            }

            Vector3 shakeOffset = Vector3.zero;
            if (_shakeRemainingUnscaled > 0f)
            {
                _shakeRemainingUnscaled = Mathf.Max(0f, _shakeRemainingUnscaled - Time.unscaledDeltaTime);
                if (_enableScreenShake)
                {
                    float t = Time.unscaledTime * 55f;
                    shakeOffset = new Vector3(Mathf.Sin(t * 1.3f), Mathf.Cos(t * 1.7f), 0f) * _shakeAmplitude;
                }

                if (_shakeRemainingUnscaled <= 0f)
                {
                    _shakeAmplitude = 0f;
                }
            }

            transform.position = pivot + rayDir * _currentDistance + shakeOffset;
            Vector3 lookPoint = IsTargetLocked
                ? Vector3.Lerp(pivot, _lockOnCandidate.position + Vector3.up * 1.1f, 0.35f)
                : pivot;
            transform.LookAt(lookPoint);

            if (_attachedCamera != null && _impactZoomRemainingUnscaled > 0f)
            {
                _impactZoomRemainingUnscaled = Mathf.Max(0f, _impactZoomRemainingUnscaled - Time.unscaledDeltaTime);
                float u = _impactZoomDuration > 0.001f ? 1f - (_impactZoomRemainingUnscaled / _impactZoomDuration) : 1f;
                // Snappy punch-in during first 25%, smooth spring back to base FOV over remaining 75%.
                float envelope = u < 0.25f ? (u / 0.25f) : (1f - ((u - 0.25f) / 0.75f));
                _attachedCamera.fieldOfView = _baseFieldOfView + _impactZoomDelta * Mathf.Clamp01(envelope);
                if (_impactZoomRemainingUnscaled <= 0f) _attachedCamera.fieldOfView = _baseFieldOfView;
            }
        }

        private float ComputeSafeDistance(Vector3 pivot, Vector3 rayDir, float desiredDistance)
        {
            RaycastHit[] sphereHits = Physics.SphereCastAll(
                pivot,
                _collisionRadius,
                rayDir,
                desiredDistance,
                _collisionMask,
                QueryTriggerInteraction.Ignore);

            float nearest = float.PositiveInfinity;
            for (int i = 0; i < sphereHits.Length; i++)
            {
                Collider col = sphereHits[i].collider;
                if (col == null || IsPartOfTarget(col.transform))
                {
                    continue;
                }

                if (sphereHits[i].distance < nearest)
                {
                    nearest = sphereHits[i].distance;
                }
            }

            if (float.IsPositiveInfinity(nearest))
            {
                return desiredDistance;
            }

            if (nearest > 0.001f)
            {
                // Allow occlusion compression below manual _minDistance so camera stays strictly outside walls.
                return Mathf.Max(_minCollisionDistance, nearest);
            }

            // Fallback raycast if sphere starts already overlapping a nearby wall.
            RaycastHit[] rayHits = Physics.RaycastAll(
                pivot,
                rayDir,
                desiredDistance,
                _collisionMask,
                QueryTriggerInteraction.Ignore);

            float nearestRay = float.PositiveInfinity;
            for (int i = 0; i < rayHits.Length; i++)
            {
                Collider col = rayHits[i].collider;
                if (col == null || IsPartOfTarget(col.transform))
                {
                    continue;
                }

                if (rayHits[i].distance < nearestRay)
                {
                    nearestRay = rayHits[i].distance;
                }
            }

            if (float.IsPositiveInfinity(nearestRay))
            {
                return _minCollisionDistance;
            }

            return Mathf.Max(0.12f, nearestRay - 0.15f);
        }

        private bool IsPartOfTarget(Transform candidate)
        {
            if (candidate == null) return false;
            if (_target != null && (candidate == _target || candidate.IsChildOf(_target))) return true;
            // Ignore companion resident character capsules so strolling partners never snap the orbit camera.
            return candidate.GetComponentInParent<ContextIsles.Runtime.Companion.IslandCharacterActor>() != null;
        }

        private void HandleCursorToggle()
        {
            // Keep internal flag synced with OS focus / Cmd+Tab unlocks so Alt never requires a double press.
            _cursorLocked = Cursor.lockState == CursorLockMode.Locked;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(false);
            }
            else if (kb != null && (kb.leftAltKey.wasPressedThisFrame || kb.rightAltKey.wasPressedThisFrame))
            {
                SetCursorLock(!_cursorLocked);
            }
            else if (_lockCursorOnLeftClick && mouse != null && mouse.leftButton.wasPressedThisFrame && !_cursorLocked)
            {
#if !UNITY_WEBGL || UNITY_EDITOR
                SetCursorLock(true);
#endif
            }
        }

        private void HandleLockOnToggle()
        {
            if (_lockOnCandidate == null)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame)
            {
                _isTargetLocked = !_isTargetLocked;
            }
        }

        private void HandleLookAndZoom()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            bool lookPressed = mouse.rightButton.isPressed || mouse.middleButton.isPressed;
            if (mouse.leftButton.wasPressedThisFrame)
            {
                _webglLeftDownPos = mouse.position.ReadValue();
                _webglLeftDragging = false;
            }
            else if (mouse.leftButton.isPressed)
            {
                if (!_webglLeftDragging && (mouse.position.ReadValue() - _webglLeftDownPos).sqrMagnitude > 36f)
                {
                    _webglLeftDragging = true;
                }

                if (_webglLeftDragging) lookPressed = true;
            }
            else
            {
                _webglLeftDragging = false;
            }
#else
            bool lookPressed = _cursorLocked || mouse.middleButton.isPressed;
#endif
            if (lookPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                if (_softFramingActive && delta.sqrMagnitude > 4f)
                {
                    _softFramingActive = false;
                    _softFramingSavedDistanceValid = false;
                }
                if (!IsTargetLocked)
                {
                    _yaw += delta.x * _yawSensitivity;
                }

                _pitch = Mathf.Clamp(_pitch - delta.y * _pitchSensitivity, _minPitch, _maxPitch);
            }

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                if (_softFramingActive)
                {
                    _softFramingActive = false;
                    _softFramingSavedDistanceValid = false;
                }
                _distance = Mathf.Clamp(_distance - Mathf.Sign(scrollY) * _zoomStep, _minDistance, _maxDistance);
            }
        }

        private void SetCursorLock(bool locked)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            _cursorLocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
#else
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
#endif
        }

        private void OnDisable()
        {
            if (_cursorLocked)
            {
                SetCursorLock(false);
            }
        }
    }
}
