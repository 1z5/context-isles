using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.CameraRig
{
    /// <summary>
    /// Lightweight M0 third-person orbit camera rig driven by Input System.
    /// Click game view to lock cursor for free look; press Esc to release cursor.
    /// Scroll wheel adjusts zoom distance; raycast prevents clipping through walls.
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
        [SerializeField] private float _collisionPadding = 0.25f;
        [SerializeField] private LayerMask _collisionMask = ~0;

        private float _yaw;
        private float _pitch = 16f;
        private bool _cursorLocked;

#if UNITY_EDITOR
        public void SetTargetForEditor(Transform target, float initialYaw = 0f, float initialPitch = 16f, float initialDistance = 4.2f)
        {
            _target = target;
            _yaw = initialYaw;
            _pitch = initialPitch;
            _distance = initialDistance;
        }
#endif

        private void Start()
        {
            if (_target != null)
            {
                _yaw = _target.eulerAngles.y;
            }
        }

        private void LateUpdate()
        {
            if (_target == null)
            {
                return;
            }

            HandleCursorToggle();
            HandleLookAndZoom();

            Vector3 pivot = _target.position + _pivotOffset;
            Quaternion orbitRotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 desiredOffset = orbitRotation * (Vector3.back * _distance);
            Vector3 desiredPos = pivot + desiredOffset;

            if (Physics.Raycast(pivot, desiredOffset.normalized, out RaycastHit hit, _distance, _collisionMask, QueryTriggerInteraction.Ignore))
            {
                float safeDistance = Mathf.Max(_minDistance * 0.5f, hit.distance - _collisionPadding);
                desiredPos = pivot + desiredOffset.normalized * safeDistance;
            }

            transform.position = desiredPos;
            transform.LookAt(pivot);
        }

        private void HandleCursorToggle()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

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
