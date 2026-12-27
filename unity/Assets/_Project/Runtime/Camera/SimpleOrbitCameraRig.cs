using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.CameraRig
{
    /// <summary>
    /// M0 third-person orbit camera rig driven by Input System.
    /// Click game view to lock cursor for free look; press Esc to release cursor.
    /// Scroll wheel adjusts zoom distance; SphereCast prevents clipping inside walls/platforms.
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

        private float _yaw;
        private float _pitch = 16f;
        private float _currentDistance;
        private bool _cursorLocked;
        private bool _externalOrbitEnabled;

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
#endif

        private void Start()
        {
            _yaw = (_useExplicitInitialYaw || _target == null) ? _initialYaw : _target.eulerAngles.y;
            _currentDistance = _distance;
        }

        private void LateUpdate()
        {
            if (_target == null)
            {
                return;
            }

            if (!_externalOrbitEnabled)
            {
                HandleCursorToggle();
                HandleLookAndZoom();
            }

            Vector3 pivot = _target.position + _pivotOffset;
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
                _currentDistance = Mathf.MoveTowards(_currentDistance, allowedDistance, _collisionRecoverSpeed * Time.deltaTime);
            }

            transform.position = pivot + rayDir * _currentDistance;
            transform.LookAt(pivot);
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
            return _target != null && (candidate == _target || candidate.IsChildOf(_target));
        }

        private void HandleCursorToggle()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            // TODO(M1): Left-click cursor lock conflicts with LMB normal attack; switch to
            // auto-lock on gameplay focus / Alt-hold cursor release before adding M1 melee input.
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                SetCursorLock(false);
            }
            else if (mouse != null && mouse.leftButton.wasPressedThisFrame && !_cursorLocked)
            {
                SetCursorLock(true);
            }
        }

        private void HandleLookAndZoom()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

            if (_cursorLocked || mouse.middleButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _yaw += delta.x * _yawSensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * _pitchSensitivity, _minPitch, _maxPitch);
            }

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                _distance = Mathf.Clamp(_distance - Mathf.Sign(scrollY) * _zoomStep, _minDistance, _maxDistance);
            }
        }

        private void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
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
