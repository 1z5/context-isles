using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Responsive M0 third-person CharacterController driven by Unity Input System.
    /// Features frame-rate-independent dodge distance, crisp accel/decel feel, kill-plane reset,
    /// and clean locomotion signals for Animator integration.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ThirdPersonMover : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform _cameraTransform;

        [Header("Movement")]
        [SerializeField] private float _moveSpeed = 5.5f;
        [SerializeField] private float _groundAcceleration = 45f;
        [SerializeField] private float _groundDeceleration = 40f;
        [SerializeField] private float _rotationSpeed = 14f;
        [SerializeField] private float _jumpVelocity = 7.2f;
        [SerializeField] private float _gravity = -20f;
        [SerializeField] private float _glideMaxFallSpeed = -2.4f;
        [SerializeField] private float _glideHorizontalSpeed = 7.4f;

        [Header("Dodge")]
        [SerializeField] private float _dodgeSpeed = 11.5f;
        [SerializeField] private float _dodgeDuration = 0.25f;
        [SerializeField] private float _dodgeCooldown = 0.6f;
        [SerializeField] private float _dodgeIFrameDuration = 0.28f;
        [SerializeField] private float _perfectDodgeWindow = 0.12f;

        [Header("Safety Reset")]
        [SerializeField] private bool _enableKillPlaneReset = true;
        [SerializeField] private float _killPlaneY = -3.5f;

        private const float CoyoteTimeSeconds = 0.08f;
        private const float MinGlideAirborneSeconds = 0.10f;
        private const float SlopeSnapProbeLift = 0.25f;
        private const float SlopeSnapSkinMargin = 0.025f;
        private const float DailySprintMultiplier = 1.22f;
        private const float DailySlowWalkSpeed = 2.25f;
        private const float DailyGroundDeceleration = 22f;

        private readonly RaycastHit[] _groundProbeHits = new RaycastHit[8];
        private CharacterController _controller;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Vector3 _lastSafeGroundedPosition;
        private bool _hasSafeGroundedPosition;
        private Vector3 _currentHorizontalVelocity;
        private float _verticalVelocity;
        private float _dodgeRemaining;
        private float _dodgeCooldownRemaining;
        private float _dodgeIFramesRemaining;
        private float _perfectDodgeRemaining;
        private int _currentDodgeId;
        private Vector3 _dodgeDirection;
        private bool _attackMovementPaused;
        private bool _uiInputPaused;
        private bool _poseMovementHold;
        private bool _justReleasedPoseHold;
        private bool _playerControlActive = true;
        private bool _allowCombatDodge = true;
        private bool _externalBrainDrivingMotion;
        private Vector3 _queuedLungeDisplacement;
        private Vector3 _activeLungeVelocity;
        private float _activeLungeRemaining;
        private float _speedBoostMultiplier = 1f;
        private float _speedBoostRemaining;
        private bool _isGliding;
        private bool _wasGroundedLastFrame;
        private bool _hasJumpedSinceGrounded;
        private float _coyoteTimeRemaining;
        private float _airborneSeconds;
        private bool _externalInputEnabled;
        private Vector2 _externalMoveInput;
        private bool _externalJumpQueued;
        private bool _externalJumpHeld;
        private bool _externalDodgeQueued;
        private bool _dailySlowWalkToggled;

        public float NormalizedSpeed { get; private set; }
        public bool IsDailySlowWalkActive { get; private set; }
        public void SetDailySlowWalk(bool enabled) => _dailySlowWalkToggled = enabled;
        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsGliding => _isGliding;
        public float VerticalVelocity => _verticalVelocity;
        public bool IsDodging => _dodgeRemaining > 0f;
        public bool IsMovementHeldForPose => _poseMovementHold;
        public bool IsPlayerControlActive => _playerControlActive;
        public bool IsInvulnerable => _dodgeIFramesRemaining > 0f;
        public bool IsInPerfectDodgeWindow => _perfectDodgeRemaining > 0f;
        public int CurrentDodgeId => _currentDodgeId;

        public event Action Jumped;
        public event Action Dodged;

        public void SetAttackMovementPaused(bool paused)
        {
            _attackMovementPaused = paused;
            if (paused)
            {
                _currentHorizontalVelocity = Vector3.zero;
            }
        }

        public void SetMovementHoldForPose(bool hold)
        {
            if (_poseMovementHold && !hold)
            {
                _justReleasedPoseHold = true;
            }

            _poseMovementHold = hold;
            if (hold)
            {
                _currentHorizontalVelocity = Vector3.zero;
                NormalizedSpeed = 0f;
            }
        }

        public void SetCombatDodgeEnabled(bool enabled) => _allowCombatDodge = enabled;
        public void SetExternalBrainDrivingMotion(bool driving) => _externalBrainDrivingMotion = driving;

        public void SyncVerticalState(float verticalVelocity, bool grounded)
        {
            _verticalVelocity = verticalVelocity;
            _wasGroundedLastFrame = grounded;
            _isGliding = false;
            _hasJumpedSinceGrounded = !grounded;
            if (grounded)
            {
                _coyoteTimeRemaining = CoyoteTimeSeconds;
                _airborneSeconds = 0f;
            }
        }

        public void SetPlayerControlActive(bool active)
        {
            _playerControlActive = active;
            if (!active)
            {
                _queuedLungeDisplacement = Vector3.zero;
                _activeLungeRemaining = 0f;
                _dodgeRemaining = 0f;
                _isGliding = false;
                _coyoteTimeRemaining = 0f;
                _airborneSeconds = 0f;
                _justReleasedPoseHold = false;
                NormalizedSpeed = _moveSpeed > 0.001f ? Mathf.Clamp01(_currentHorizontalVelocity.magnitude / _moveSpeed) : 0f;
                // Keep _verticalVelocity & horizontal momentum damped smoothly by StepPassiveGravity
                // so airborne switches never freeze a character mid-air.
            }
            else
            {
                _externalBrainDrivingMotion = false;
                _justReleasedPoseHold = false;
                if (_controller != null && _controller.isGrounded && _verticalVelocity > 0.1f)
                {
                    _verticalVelocity = -2f;
                }
            }
        }

        public void SetExternalNormalizedSpeed(float normalizedSpeed) => NormalizedSpeed = Mathf.Clamp01(normalizedSpeed);

        public bool HasActiveMovementIntent()
        {
            if (_externalInputEnabled)
            {
                return _externalMoveInput.sqrMagnitude > 0.01f || _externalJumpQueued || _externalDodgeQueued;
            }

            Keyboard kb = Keyboard.current;
            return kb != null && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed
                || kb.upArrowKey.isPressed || kb.downArrowKey.isPressed || kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed
                || kb.spaceKey.wasPressedThisFrame);
        }

        public void SetUiInputPaused(bool paused)
        {
            _uiInputPaused = paused;
            if (paused)
            {
                _currentHorizontalVelocity = Vector3.zero;
                _queuedLungeDisplacement = Vector3.zero;
                _activeLungeRemaining = 0f;
                _dodgeRemaining = 0f;
                _verticalVelocity = Mathf.Min(0f, _verticalVelocity);
                _isGliding = false;
                _wasGroundedLastFrame = false;
                _hasJumpedSinceGrounded = false;
                _coyoteTimeRemaining = 0f;
                _airborneSeconds = 0f;
                _externalJumpQueued = false;
                _externalJumpHeld = false;
                _externalDodgeQueued = false;
                NormalizedSpeed = 0f;
            }
        }

        public void ApplyAttackLunge(Vector3 worldDirection, float distanceMeters, float durationSeconds = 0f)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f || distanceMeters <= 0f)
            {
                return;
            }

            Vector3 dir = worldDirection.normalized;
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            if (durationSeconds > 0.001f)
            {
                _activeLungeVelocity = dir * (distanceMeters / durationSeconds);
                _activeLungeRemaining = durationSeconds;
            }
            else
            {
                _queuedLungeDisplacement += dir * distanceMeters;
            }
        }

        public void CancelAttackLunge()
        {
            _activeLungeRemaining = 0f;
            _activeLungeVelocity = Vector3.zero;
            _queuedLungeDisplacement = Vector3.zero;
        }

        public void TriggerSpeedBoost(float multiplier, float durationSeconds)
        {
            if (durationSeconds <= 0f || multiplier <= 1f) return;
            _speedBoostMultiplier = Mathf.Max(_speedBoostMultiplier, multiplier);
            _speedBoostRemaining = Mathf.Max(_speedBoostRemaining, durationSeconds);
        }

        public void SetSpawnPoint(Vector3 pos, Quaternion rot)
        {
            _spawnPosition = pos;
            _spawnRotation = rot;
        }

        public void ForceFaceDirection(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(worldDirection.normalized, Vector3.up);
            }
        }

        /// <summary>
        /// Instant collision-safe reposition used by R "Refactor Detonate" teleport strike.
        /// Cancels active dodge movement while preserving dodge i-frames so arrival is never punished.
        /// </summary>
        public void TeleportTo(Vector3 worldPosition, Vector3 faceDirection)
        {
            worldPosition.y = Mathf.Max(0.05f, worldPosition.y);
            faceDirection.y = 0f;
            Quaternion rot = faceDirection.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(faceDirection.normalized, Vector3.up)
                : transform.rotation;

            _controller.enabled = false;
            transform.SetPositionAndRotation(worldPosition, rot);
            _verticalVelocity = 0f;
            _currentHorizontalVelocity = Vector3.zero;
            _queuedLungeDisplacement = Vector3.zero;
            _activeLungeRemaining = 0f;
            _dodgeRemaining = 0f;
            _attackMovementPaused = false;
            _isGliding = false;
            _wasGroundedLastFrame = false;
            _hasJumpedSinceGrounded = false;
            _coyoteTimeRemaining = 0f;
            _airborneSeconds = 0f;
            NormalizedSpeed = 0f;
            _controller.enabled = true;
            Physics.SyncTransforms();
        }

        public bool TryTriggerDodgeProgrammatic(Vector3 optionalWorldDir = default)
        {
            if (_dodgeRemaining > 0f || _dodgeCooldownRemaining > 0f)
            {
                return false;
            }

            optionalWorldDir.y = 0f;
            _dodgeDirection = optionalWorldDir.sqrMagnitude > 0.01f ? optionalWorldDir.normalized : transform.forward;
            BeginDodge();
            return true;
        }

        public void SetExternalInputOverride(bool enabled, Vector2 moveInput = default, bool queueJump = false, bool queueDodge = false, bool holdJump = false)
        {
            _externalInputEnabled = enabled;
            _externalMoveInput = moveInput.sqrMagnitude > 1f ? moveInput.normalized : moveInput;
            _externalJumpHeld = enabled && holdJump;
            if (queueJump)
            {
                _externalJumpQueued = true;
            }

            if (queueDodge)
            {
                _externalDodgeQueued = true;
            }
        }

#if UNITY_EDITOR
        public void SetCameraTransformForEditor(Transform cameraTransform)
        {
            _cameraTransform = cameraTransform;
        }
#endif

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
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

            if (!_playerControlActive)
            {
                if (!_externalBrainDrivingMotion)
                {
                    StepPassiveGravity(dt);
                }

                return;
            }

            if (_externalBrainDrivingMotion)
            {
                return;
            }

            if (_uiInputPaused)
            {
                NormalizedSpeed = 0f;
                return;
            }

            if (_poseMovementHold)
            {
                if (_controller != null && _controller.enabled && !_controller.isGrounded)
                {
                    _verticalVelocity = Mathf.Min(_verticalVelocity, -2f);
                    _controller.Move(Vector3.down * (2f * dt));
                    _wasGroundedLastFrame = _controller.isGrounded;
                }

                NormalizedSpeed = 0f;
                return;
            }

            if (_dodgeCooldownRemaining > 0f)
            {
                _dodgeCooldownRemaining = Mathf.Max(0f, _dodgeCooldownRemaining - dt);
            }

            if (_dodgeIFramesRemaining > 0f)
            {
                _dodgeIFramesRemaining = Mathf.Max(0f, _dodgeIFramesRemaining - dt);
            }

            if (_perfectDodgeRemaining > 0f)
            {
                _perfectDodgeRemaining = Mathf.Max(0f, _perfectDodgeRemaining - dt);
            }

            if (_speedBoostRemaining > 0f)
            {
                _speedBoostRemaining = Mathf.Max(0f, _speedBoostRemaining - dt);
                if (_speedBoostRemaining <= 0f) _speedBoostMultiplier = 1f;
            }

            Vector2 moveInput = _externalInputEnabled ? _externalMoveInput : ReadMoveInput();
            Vector3 desiredWorldDir = ComputeCameraRelativeDirection(moveInput);

            bool dodgePressed = _allowCombatDodge && (_externalInputEnabled ? ConsumeExternalDodge() : ReadDodgePressed());
            bool dailySprintHeld = !_allowCombatDodge && !_externalInputEnabled && ReadShiftHeld();
            if (!_allowCombatDodge)
            {
                Keyboard kb = Keyboard.current;
                if (!_externalInputEnabled && kb != null && kb.cKey.wasPressedThisFrame)
                {
                    _dailySlowWalkToggled = !_dailySlowWalkToggled;
                }

                bool ctrlHeld = !_externalInputEnabled && kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);
                IsDailySlowWalkActive = !dailySprintHeld && (_dailySlowWalkToggled || ctrlHeld);
            }
            else
            {
                IsDailySlowWalkActive = false;
            }
            if (dodgePressed && _dodgeRemaining <= 0f && _dodgeCooldownRemaining <= 0f)
            {
                _dodgeDirection = desiredWorldDir.sqrMagnitude > 0.01f ? desiredWorldDir : transform.forward;
                BeginDodge();
            }

            Vector3 horizontalDisplacement;
            if (_dodgeRemaining > 0f)
            {
                // Split final dodge frame so total dodge distance stays invariant across all framerates
                // (including exact divisors of _dodgeDuration such as 80 Hz / dt = 0.0125s).
                float dodgeStep = Mathf.Min(_dodgeRemaining, dt);
                float normalStep = dt - dodgeStep;
                _dodgeRemaining = Mathf.Max(0f, _dodgeRemaining - dodgeStep);

                horizontalDisplacement = _dodgeDirection * (_dodgeSpeed * dodgeStep);
                RotateToward(_dodgeDirection, dodgeStep * 1.5f);

                if (_dodgeRemaining <= 1e-6f)
                {
                    _dodgeRemaining = 0f;
                    _currentHorizontalVelocity = desiredWorldDir.sqrMagnitude < 0.0001f
                        ? Vector3.zero
                        : desiredWorldDir * _moveSpeed;

                    if (normalStep > 0f && desiredWorldDir.sqrMagnitude >= 0.0001f)
                    {
                        horizontalDisplacement += _currentHorizontalVelocity * normalStep;
                        RotateToward(desiredWorldDir, normalStep);
                    }
                }
                else
                {
                    _currentHorizontalVelocity = _dodgeDirection * _dodgeSpeed;
                }
            }
            else if (_attackMovementPaused)
            {
                _currentHorizontalVelocity = Vector3.zero;
                horizontalDisplacement = Vector3.zero;
            }
            else
            {
                float baseSpeed = IsDailySlowWalkActive && !_isGliding ? DailySlowWalkSpeed : (_isGliding ? _glideHorizontalSpeed : _moveSpeed);
                float sprintMult = (dailySprintHeld && !_isGliding && desiredWorldDir.sqrMagnitude > 0.0001f) ? DailySprintMultiplier : 1f;
                float activeSpeed = baseSpeed * _speedBoostMultiplier * sprintMult;
                Vector3 targetHorizontalVelocity = desiredWorldDir * activeSpeed;
                float decel = _allowCombatDodge ? _groundDeceleration : DailyGroundDeceleration;
                float accel = desiredWorldDir.sqrMagnitude > 0.0001f ? _groundAcceleration : decel;
                _currentHorizontalVelocity = Vector3.MoveTowards(_currentHorizontalVelocity, targetHorizontalVelocity, accel * dt);
                horizontalDisplacement = _currentHorizontalVelocity * dt;

                if (desiredWorldDir.sqrMagnitude > 0.001f)
                {
                    RotateToward(desiredWorldDir, dt);
                }
            }

            if (_dodgeRemaining <= 0f && _activeLungeRemaining > 0f)
            {
                float lungeStep = Mathf.Min(_activeLungeRemaining, dt);
                horizontalDisplacement += _activeLungeVelocity * lungeStep;
                _activeLungeRemaining = Mathf.Max(0f, _activeLungeRemaining - lungeStep);
                if (_activeLungeRemaining <= 1e-6f)
                {
                    _activeLungeRemaining = 0f;
                    _activeLungeVelocity = Vector3.zero;
                }
            }

            if (_queuedLungeDisplacement.sqrMagnitude > 0.000001f)
            {
                horizontalDisplacement += _queuedLungeDisplacement;
                _queuedLungeDisplacement = Vector3.zero;
            }

            bool isGroundedNow = _controller.isGrounded;
            if (_justReleasedPoseHold)
            {
                _justReleasedPoseHold = false;
                if (!isGroundedNow && !_hasJumpedSinceGrounded && IsGroundedByShortProbe())
                {
                    isGroundedNow = true;
                }
            }

            if (isGroundedNow && _verticalVelocity <= 0.1f)
            {
                _verticalVelocity = -2f;
                _isGliding = false;
                _hasJumpedSinceGrounded = false;
                _coyoteTimeRemaining = CoyoteTimeSeconds;
                _airborneSeconds = 0f;
            }
            else if (!isGroundedNow)
            {
                _coyoteTimeRemaining = Mathf.Max(0f, _coyoteTimeRemaining - dt);
                _airborneSeconds += dt;
            }

            // Evaluate ground/coyote jump strictly before glide so downhill slope jumps never misclassify as glide.
            bool canGroundJump = isGroundedNow || (_coyoteTimeRemaining > 0f && !_hasJumpedSinceGrounded);
            bool jumpPressed = _externalInputEnabled ? ConsumeExternalJump() : ReadJumpPressed();
            bool jumpedThisFrame = false;
            if (canGroundJump && jumpPressed)
            {
                _verticalVelocity = _jumpVelocity;
                _isGliding = false;
                _coyoteTimeRemaining = 0f;
                _hasJumpedSinceGrounded = true;
                _airborneSeconds = 0f;
                jumpedThisFrame = true;
                Jumped?.Invoke();
            }

            _verticalVelocity += _gravity * dt;

            // Floating-island glider: holding Space while genuinely falling caps descent for smooth traversal.
            bool jumpHeld = _externalInputEnabled ? _externalJumpHeld : ReadJumpHeld();
            bool canEngageGlide = !isGroundedNow
                && !jumpedThisFrame
                && !canGroundJump
                && _verticalVelocity < -0.5f
                && _airborneSeconds >= MinGlideAirborneSeconds
                && _dodgeRemaining <= 0f;
            _isGliding = canEngageGlide && jumpHeld;
            if (_isGliding && _verticalVelocity < _glideMaxFallSpeed)
            {
                _verticalVelocity = _glideMaxFallSpeed;
            }

            float verticalMove = _verticalVelocity * dt;
            bool eligibleForDownhillStick = (isGroundedNow || (_wasGroundedLastFrame && !_hasJumpedSinceGrounded))
                && !jumpedThisFrame
                && !_hasJumpedSinceGrounded
                && _verticalVelocity <= 0f
                && _dodgeRemaining <= 0f
                && !_isGliding;
            if (eligibleForDownhillStick && TryComputeDownhillSlopeStick(horizontalDisplacement, out float stickMoveY))
            {
                if (verticalMove > stickMoveY)
                {
                    verticalMove = stickMoveY;
                }
            }

            Vector3 displacement = horizontalDisplacement + Vector3.up * verticalMove;
            _controller.Move(displacement);
            _wasGroundedLastFrame = _controller.isGrounded;
            if (_controller.isGrounded && transform.position.y > _killPlaneY + 0.5f)
            {
                _lastSafeGroundedPosition = transform.position;
                _hasSafeGroundedPosition = true;
            }

            float speedForAnim = _dodgeRemaining > 0f ? _moveSpeed : _currentHorizontalVelocity.magnitude;
            NormalizedSpeed = _moveSpeed > 0.001f ? Mathf.Clamp01(speedForAnim / _moveSpeed) : 0f;

            if (_enableKillPlaneReset && transform.position.y < _killPlaneY)
            {
                ResetToSpawn();
            }
        }

        private void StepPassiveGravity(float dt)
        {
            if (_controller == null || !_controller.enabled) return;

            _currentHorizontalVelocity = Vector3.MoveTowards(_currentHorizontalVelocity, Vector3.zero, 28f * dt);
            bool grounded = _controller.isGrounded;
            if (grounded && _verticalVelocity <= 0.1f)
            {
                _verticalVelocity = -2f;
                _hasJumpedSinceGrounded = false;
                if (transform.position.y > _killPlaneY + 0.5f)
                {
                    _lastSafeGroundedPosition = transform.position;
                    _hasSafeGroundedPosition = true;
                }
            }
            else
            {
                _verticalVelocity += _gravity * dt;
            }

            _controller.Move(_currentHorizontalVelocity * dt + Vector3.up * (_verticalVelocity * dt));
            _wasGroundedLastFrame = _controller.isGrounded;
            NormalizedSpeed = _moveSpeed > 0.001f ? Mathf.Clamp01(_currentHorizontalVelocity.magnitude / _moveSpeed) : 0f;

            if (_enableKillPlaneReset && transform.position.y < _killPlaneY)
            {
                Vector3 safePos = _hasSafeGroundedPosition ? _lastSafeGroundedPosition : _spawnPosition;
                _controller.enabled = false;
                transform.position = safePos + Vector3.up * 0.08f;
                _verticalVelocity = -2f;
                _currentHorizontalVelocity = Vector3.zero;
                _hasJumpedSinceGrounded = false;
                _controller.enabled = true;
                Physics.SyncTransforms();
            }
        }

        private bool IsGroundedByShortProbe()
        {
            if (_controller == null) return false;
            float castRadius = Mathf.Max(0.05f, _controller.radius * 0.85f);
            Vector3 worldCenter = transform.TransformPoint(_controller.center);
            float bottomOffset = Mathf.Max(0f, _controller.height * 0.5f - _controller.radius);
            Vector3 origin = worldCenter - Vector3.up * bottomOffset + Vector3.up * 0.10f;
            int count = Physics.SphereCastNonAlloc(origin, castRadius, Vector3.down, _groundProbeHits, 0.24f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _groundProbeHits[i];
                if (hit.collider == null || hit.collider == _controller || hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.normal.y >= 0.64f) return true;
            }

            return false;
        }

        public void ResetToSpawn()
        {
            _controller.enabled = false;
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            _verticalVelocity = 0f;
            _currentHorizontalVelocity = Vector3.zero;
            _dodgeRemaining = 0f;
            _dodgeCooldownRemaining = 0f;
            _dodgeIFramesRemaining = 0f;
            _perfectDodgeRemaining = 0f;
            _attackMovementPaused = false;
            _queuedLungeDisplacement = Vector3.zero;
            _activeLungeRemaining = 0f;
            _isGliding = false;
            _wasGroundedLastFrame = false;
            _hasJumpedSinceGrounded = false;
            _coyoteTimeRemaining = 0f;
            _airborneSeconds = 0f;
            NormalizedSpeed = 0f;
            _controller.enabled = true;
            Physics.SyncTransforms();
        }

        private bool TryComputeDownhillSlopeStick(Vector3 horizontalDisplacement, out float stickMoveY)
        {
            stickMoveY = 0f;
            if (_controller == null || horizontalDisplacement.sqrMagnitude < 1e-8f)
            {
                return false;
            }

            float castRadius = Mathf.Max(0.05f, _controller.radius * 0.85f);
            float maxSnapDistance = Mathf.Max(_controller.stepOffset, 0.35f) + 0.15f;
            Vector3 worldCenter = transform.TransformPoint(_controller.center);
            float bottomOffset = Mathf.Max(0f, _controller.height * 0.5f - _controller.radius);
            Vector3 bottomSphereCenter = worldCenter - Vector3.up * bottomOffset;
            Vector3 probeOrigin = bottomSphereCenter + horizontalDisplacement + Vector3.up * SlopeSnapProbeLift;
            float castDistance = SlopeSnapProbeLift + (_controller.radius - castRadius) + _controller.skinWidth + maxSnapDistance + 0.10f;

            int hitCount = Physics.SphereCastNonAlloc(
                probeOrigin,
                castRadius,
                Vector3.down,
                _groundProbeHits,
                castDistance,
                ~0,
                QueryTriggerInteraction.Ignore);
            if (hitCount <= 0)
            {
                return false;
            }

            bool found = false;
            float closestDist = float.PositiveInfinity;
            RaycastHit bestHit = default;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _groundProbeHits[i];
                if (hit.collider == null || hit.distance <= 0.0001f || hit.collider == _controller || hit.collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    bestHit = hit;
                    found = true;
                }
            }

            if (!found || bestHit.normal.y <= 0.05f)
            {
                return false;
            }

            if (Vector3.Angle(bestHit.normal, Vector3.up) > _controller.slopeLimit + 1.5f)
            {
                return false;
            }

            float downhillDot = Vector3.Dot(horizontalDisplacement, bestHit.normal);
            if (downhillDot <= 0.0001f)
            {
                return false;
            }

            float slopeDrop = downhillDot / bestHit.normal.y;
            float planeYAtProbe = bestHit.point.y
                - (bestHit.normal.x * (probeOrigin.x - bestHit.point.x) + bestHit.normal.z * (probeOrigin.z - bestHit.point.z))
                / bestHit.normal.y;
            float targetSphereCenterY = planeYAtProbe + (_controller.radius + _controller.skinWidth) / bestHit.normal.y;
            float surfaceGap = Mathf.Max(0f, bottomSphereCenter.y - targetSphereCenterY);
            float desiredDrop = Mathf.Max(slopeDrop, surfaceGap);
            if (desiredDrop > maxSnapDistance)
            {
                return false;
            }

            stickMoveY = -(desiredDrop + SlopeSnapSkinMargin);
            return true;
        }

        private void BeginDodge()
        {
            _attackMovementPaused = false;
            CancelAttackLunge();
            _dodgeRemaining = _dodgeDuration;
            _dodgeCooldownRemaining = _dodgeCooldown;
            _dodgeIFramesRemaining = _dodgeIFrameDuration;
            _perfectDodgeRemaining = _perfectDodgeWindow;
            _currentDodgeId++;
            Dodged?.Invoke();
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

        private bool ConsumeExternalJump()
        {
            bool value = _externalJumpQueued;
            _externalJumpQueued = false;
            return value;
        }

        private bool ConsumeExternalDodge()
        {
            bool value = _externalDodgeQueued;
            _externalDodgeQueued = false;
            return value;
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

        private static bool ReadJumpHeld()
        {
            Keyboard kb = Keyboard.current;
            return kb != null && kb.spaceKey.isPressed;
        }

        private static bool ReadDodgePressed()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool shift = kb != null && (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame);
            bool rightClick = mouse != null && mouse.rightButton.wasPressedThisFrame;
            return shift || rightClick;
        }

        private static bool ReadShiftHeld()
        {
            Keyboard kb = Keyboard.current;
            return kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
        }
    }
}
