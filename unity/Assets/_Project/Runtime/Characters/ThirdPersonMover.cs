using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Responsive M0 third-person CharacterController driven by Unity Input System.
    /// Supports camera-relative WASD running, Space jump, and Shift / Right-Click dodge dash.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonMover : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform _cameraTransform;

        [Header("Movement")]
        [SerializeField] private float _moveSpeed = 5.5f;
        [SerializeField] private float _rotationSpeed = 14f;
        [SerializeField] private float _jumpVelocity = 7.2f;
        [SerializeField] private float _gravity = -20f;

        [Header("Dodge")]
        [SerializeField] private float _dodgeSpeed = 11.5f;
        [SerializeField] private float _dodgeDuration = 0.25f;
        [SerializeField] private float _dodgeCooldown = 0.6f;

        private CharacterController _controller;
        private float _verticalVelocity;
        private float _dodgeRemaining;
        private float _dodgeCooldownRemaining;
        private Vector3 _dodgeDirection;

#if UNITY_EDITOR
        public void SetCameraTransformForEditor(Transform cameraTransform)
        {
            _cameraTransform = cameraTransform;
        }
#endif

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (_cameraTransform == null && Camera.main != null)
            {
                _cameraTransform = Camera.main.transform;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            if (_dodgeCooldownRemaining > 0f)
            {
                _dodgeCooldownRemaining = Mathf.Max(0f, _dodgeCooldownRemaining - dt);
            }

            Vector2 moveInput = ReadMoveInput();
            Vector3 desiredWorldDir = ComputeCameraRelativeDirection(moveInput);

            bool dodgePressed = ReadDodgePressed();
            if (dodgePressed && _dodgeRemaining <= 0f && _dodgeCooldownRemaining <= 0f)
            {
                _dodgeDirection = desiredWorldDir.sqrMagnitude > 0.01f ? desiredWorldDir : transform.forward;
                _dodgeRemaining = _dodgeDuration;
                _dodgeCooldownRemaining = _dodgeCooldown;
            }

            Vector3 horizontalVelocity;
            if (_dodgeRemaining > 0f)
            {
                _dodgeRemaining = Mathf.Max(0f, _dodgeRemaining - dt);
                horizontalVelocity = _dodgeDirection * _dodgeSpeed;
                RotateToward(_dodgeDirection, dt * 1.5f);
            }
            else
            {
                horizontalVelocity = desiredWorldDir * _moveSpeed;
                if (desiredWorldDir.sqrMagnitude > 0.001f)
                {
                    RotateToward(desiredWorldDir, dt);
                }
            }

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }

            if (_controller.isGrounded && ReadJumpPressed())
            {
                _verticalVelocity = _jumpVelocity;
            }

            _verticalVelocity += _gravity * dt;

            Vector3 motion = horizontalVelocity + Vector3.up * _verticalVelocity;
            _controller.Move(motion * dt);
        }

        private Vector3 ComputeCameraRelativeDirection(Vector2 input)
        {
            if (input.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            if (_cameraTransform == null)
            {
                return new Vector3(input.x, 0f, input.y).normalized;
            }

            Vector3 forward = _cameraTransform.forward;
            forward.y = 0f;
            forward.Normalize();

            Vector3 right = _cameraTransform.right;
            right.y = 0f;
            right.Normalize();

            Vector3 combined = forward * input.y + right * input.x;
            return combined.sqrMagnitude > 1f ? combined.normalized : combined;
        }

        private void RotateToward(Vector3 direction, float dt)
        {
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            Quaternion targetRot = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-_rotationSpeed * dt));
        }

        private static Vector2 ReadMoveInput()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return Vector2.zero;
            }

            float x = 0f;
            float y = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;

            Vector2 dir = new Vector2(x, y);
            return dir.sqrMagnitude > 1f ? dir.normalized : dir;
        }

        private static bool ReadJumpPressed()
        {
            Keyboard kb = Keyboard.current;
            return kb != null && kb.spaceKey.wasPressedThisFrame;
        }

        private static bool ReadDodgePressed()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool shift = kb != null && (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame);
            bool rightClick = mouse != null && mouse.rightButton.wasPressedThisFrame;
            return shift || rightClick;
        }
    }
}
