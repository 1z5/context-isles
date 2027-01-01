using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Characters;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Dynamic side-by-side autonomous companion brain attached to each IslandCharacterActor.
    /// Drives cliff- and obstacle-aware oblique-abreast strolling, sharp-turn buffering,
    /// synced vertical gravity across switch/dismiss handoffs, anti-loop safe recovery,
    /// and delegates stop choreography / autonomous facing to CompanionGazeChoreographer.
    /// </summary>
    [RequireComponent(typeof(IslandCharacterActor))]
    public sealed class CompanionActorBrain : MonoBehaviour
    {
        private const float StopBandDistance = 0.92f;
        private const float StartFollowDistance = 1.50f;
        private const float SlotResumeThreshold = 0.42f;
        private const float SlotArriveThreshold = 0.22f;
        private const float NormalFollowSpeed = 5.6f;
        private const float CatchUpSpeed = 7.5f;
        private const float MinLeaderSeparation = 0.90f;
        private const float MaxFollowTurnDegPerSec = 420f;
        private const float Gravity = -20f;
        private const float SafetyTeleportDistance = 22.0f;
        private const float KillPlaneY = -3.5f;
        private const float RescueCooldownSeconds = 0.55f;

        [SerializeField] private DailyPossessionController _possession;

        private readonly CompanionGazeChoreographer _gaze = new CompanionGazeChoreographer();
        private IslandCharacterActor _actor;
        private CharacterController _controller;
        private bool _isMovingTowardLeader;
        private bool _wasFollowingLastFrame;
        private bool _hasSmoothedSlot;
        private bool _hasSafeSelfPos;
        private bool _hasSafeLeaderPos;
        private bool _hasPrevLeaderPos;
        private float _verticalVelocity = -2f;
        private float _currentHorizSpeed;
        private float _preferredSide = 1f;
        private float _activeSide = 1f;
        private float _sideLockTimer;
        private float _sharpTurnBufferTimer;
        private float _rescueCooldownTimer;
        private Vector3 _smoothedLeaderForward = Vector3.forward;
        private Vector3 _smoothedSlotPos;
        private Vector3 _prevLeaderPos;
        private Vector3 _lastSafeSelfPos;
        private Vector3 _lastSafeLeaderPos;

        public bool IsMovingTowardLeader => _isMovingTowardLeader;
        public float CurrentHorizontalSpeed => _currentHorizSpeed;
        public Vector3 SmoothedLeaderForward => _smoothedLeaderForward;
        public int RescueCount { get; private set; }
        public IslandCharacterActor FollowTarget =>
            _possession != null && _possession.PossessedActor != null && !ReferenceEquals(_possession.PossessedActor, _actor)
                ? _possession.PossessedActor
                : null;

        public void ConfigurePossession(DailyPossessionController possession) => _possession = possession;

        private void Awake()
        {
            _actor = GetComponent<IslandCharacterActor>();
            _controller = GetComponent<CharacterController>();
            _preferredSide = string.Equals(_actor.CharacterId, CharacterIds.Claude, System.StringComparison.Ordinal) ? 1f : -1f;
            _activeSide = _preferredSide;
            _lastSafeSelfPos = transform.position;
            _hasSafeSelfPos = true;
            _smoothedLeaderForward = transform.forward.sqrMagnitude > 0.01f ? transform.forward : Vector3.forward;
            _smoothedLeaderForward.y = 0f;
            _smoothedLeaderForward.Normalize();
        }

        private void Update()
        {
            if (_actor == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_rescueCooldownTimer > 0f) _rescueCooldownTimer = Mathf.Max(0f, _rescueCooldownTimer - dt);

            if (_actor.BehaviorMode != CompanionBehaviorMode.FollowingPartner)
            {
                _wasFollowingLastFrame = false;
                _hasSmoothedSlot = false;
                _hasPrevLeaderPos = false;
                _isMovingTowardLeader = false;
                _currentHorizSpeed = 0f;
                _gaze.Reset();
                if (_actor.Locomotion != null)
                {
                    _actor.Locomotion.SetExternalLocomotionTelemetry(false, 0f, true, 0f);
                }

                if (_actor.BehaviorMode == CompanionBehaviorMode.AutonomousCamp)
                {
                    if (_actor.PerformanceDirector == null || !_actor.PerformanceDirector.IsSharingBook)
                    {
                        _gaze.UpdateAutonomousTurn(_actor, FollowTarget, dt);
                    }
                }

                return;
            }

            IslandCharacterActor leader = FollowTarget;
            if (leader == null || !leader.gameObject.activeInHierarchy)
            {
                StopAndIdle(dt);
                return;
            }

            if (!_wasFollowingLastFrame)
            {
                _wasFollowingLastFrame = true;
                _verticalVelocity = _actor.Mover != null ? _actor.Mover.VerticalVelocity : -2f;
                _smoothedLeaderForward = leader.transform.forward;
                _smoothedLeaderForward.y = 0f;
                if (_smoothedLeaderForward.sqrMagnitude < 0.001f) _smoothedLeaderForward = Vector3.forward;
                _smoothedLeaderForward.Normalize();
                Vector3 leaderRight = Vector3.Cross(Vector3.up, _smoothedLeaderForward).normalized;
                float currentLat = Vector3.Dot(transform.position - leader.transform.position, leaderRight);
                _activeSide = Mathf.Abs(currentLat) > 0.15f ? Mathf.Sign(currentLat) : _preferredSide;
                _prevLeaderPos = leader.transform.position;
                _hasPrevLeaderPos = true;
                _hasSmoothedSlot = false;
                _gaze.Reset();
            }

            UpdateFollow(leader, dt);
        }

        private void UpdateFollow(IslandCharacterActor leader, float dt)
        {
            Vector3 leaderPos = leader.transform.position;
            Vector3 myPos = transform.position;
            float flatDistToLeader = FlatDist(myPos, leaderPos);
            float leaderFlatSpeed = leader.Mover != null ? leader.Mover.NormalizedSpeed : 0f;

            if (leader.Mover != null && leader.Mover.IsGrounded && leaderPos.y > KillPlaneY + 0.5f)
            {
                _lastSafeLeaderPos = leaderPos;
                _hasSafeLeaderPos = true;
            }

            if (_controller != null && _controller.isGrounded && myPos.y > KillPlaneY + 0.5f)
            {
                _lastSafeSelfPos = myPos;
                _hasSafeSelfPos = true;
            }

            // Anti-loop cliff/distance recovery to verified solid ground without polluting respawn point.
            if ((myPos.y < KillPlaneY || flatDistToLeader > SafetyTeleportDistance) && _rescueCooldownTimer <= 0f)
            {
                Vector3 rescue = CompanionFormationSolver.FindSafeRescuePoint(
                    leaderPos,
                    _smoothedLeaderForward,
                    _preferredSide,
                    _hasSafeLeaderPos ? _lastSafeLeaderPos : leaderPos,
                    _hasSafeSelfPos ? _lastSafeSelfPos : _actor.HomePosition,
                    _actor.HomePosition,
                    KillPlaneY,
                    transform,
                    leader.transform);
                _actor.TeleportQuietly(rescue, leader.transform.rotation, updateSpawnPoint: false);
                _verticalVelocity = -2f;
                _currentHorizSpeed = 0f;
                _isMovingTowardLeader = false;
                _hasSmoothedSlot = false;
                _hasPrevLeaderPos = false;
                _rescueCooldownTimer = RescueCooldownSeconds;
                RescueCount++;
                if (_actor.Mover != null) _actor.Mover.SetExternalNormalizedSpeed(0f);
                if (_actor.Locomotion != null) _actor.Locomotion.SetExternalLocomotionTelemetry(true, 0f, true, 0f);
                return;
            }

            UpdateSmoothedLeaderHeading(leader, leaderFlatSpeed, dt);

            CompanionFormationSolver.SelectDynamicSlot(
                leaderPos,
                _smoothedLeaderForward,
                _preferredSide,
                ref _activeSide,
                ref _sideLockTimer,
                dt,
                _sharpTurnBufferTimer > 0f,
                KillPlaneY,
                transform,
                leader.transform,
                out Vector3 rawSlot);

            if (!_hasSmoothedSlot || Vector3.Distance(_smoothedSlotPos, rawSlot) > 4.0f)
            {
                _smoothedSlotPos = rawSlot;
                _hasSmoothedSlot = true;
            }
            else
            {
                _smoothedSlotPos = Vector3.Lerp(_smoothedSlotPos, rawSlot, 1f - Mathf.Exp(-9.5f * dt));
            }

            Vector3 toTarget = _smoothedSlotPos - myPos;
            toTarget.y = 0f;
            float distToSlot = toTarget.magnitude;

            if (_isMovingTowardLeader)
            {
                if (distToSlot <= SlotArriveThreshold || (flatDistToLeader <= StopBandDistance && distToSlot <= 0.35f))
                {
                    _isMovingTowardLeader = false;
                }
            }
            else if (flatDistToLeader >= StartFollowDistance || distToSlot > SlotResumeThreshold)
            {
                _isMovingTowardLeader = true;
            }

            Vector3 horizMove = ComputeHorizontalStep(leader, leaderPos, myPos, toTarget, distToSlot, flatDistToLeader, leaderFlatSpeed, dt);

            // Prevent walking off open cliffs even when cutting across corners.
            if (horizMove.sqrMagnitude > 1e-6f
                && _controller != null
                && _controller.isGrounded
                && !CompanionFormationSolver.IsStepGroundSafe(myPos, horizMove, KillPlaneY, transform, leader.transform))
            {
                Vector3 toSafe = (_hasSafeLeaderPos ? _lastSafeLeaderPos : leaderPos) - myPos;
                toSafe.y = 0f;
                Vector3 safeStep = toSafe.sqrMagnitude > 0.04f ? toSafe.normalized * horizMove.magnitude : Vector3.zero;
                horizMove = safeStep.sqrMagnitude > 1e-6f
                    && CompanionFormationSolver.IsStepGroundSafe(myPos, safeStep, KillPlaneY, transform, leader.transform)
                    ? safeStep
                    : Vector3.zero;
                if (horizMove.sqrMagnitude < 1e-6f) _currentHorizSpeed = 0f;
            }

            if (_controller != null && _controller.enabled)
            {
                if (_controller.isGrounded && _verticalVelocity <= 0.1f) _verticalVelocity = -3.5f;
                else _verticalVelocity += Gravity * dt;
                float vertMove = _verticalVelocity * dt;
                if (_controller.isGrounded && horizMove.sqrMagnitude > 1e-6f && _verticalVelocity <= 0f)
                {
                    vertMove = Mathf.Min(vertMove, -0.18f);
                }

                _controller.Move(horizMove + Vector3.up * vertMove);
            }

            bool grounded = _controller == null || _controller.isGrounded;
            if (_actor.Mover != null) _actor.Mover.SyncVerticalState(_verticalVelocity, grounded);

            float normSpeed = Mathf.Clamp01(_currentHorizSpeed / NormalFollowSpeed);
            if (_actor.Mover != null) _actor.Mover.SetExternalNormalizedSpeed(normSpeed);
            if (_actor.Locomotion != null)
            {
                _actor.Locomotion.SetExternalLocomotionTelemetry(true, normSpeed, grounded, _verticalVelocity);
            }

            _gaze.UpdateStopChoreographyAndGaze(_actor, leaderPos, _smoothedLeaderForward, _isMovingTowardLeader, leaderFlatSpeed, dt);
        }

        private Vector3 ComputeHorizontalStep(
            IslandCharacterActor leader,
            Vector3 leaderPos,
            Vector3 myPos,
            Vector3 toTarget,
            float distToSlot,
            float flatDistToLeader,
            float leaderFlatSpeed,
            float dt)
        {
            Vector3 horizMove = Vector3.zero;
            if (_isMovingTowardLeader && distToSlot > 0.05f)
            {
                Vector3 dir = toTarget / distToSlot;
                float targetSpeed = (flatDistToLeader > 2.6f || distToSlot > 0.65f) ? CatchUpSpeed : NormalFollowSpeed;
                if (leaderFlatSpeed >= 0.08f && leaderFlatSpeed <= 0.42f && flatDistToLeader < 2.6f && distToSlot < 1.35f)
                {
                    targetSpeed = Mathf.Min(targetSpeed, 1.65f);
                }
                float slowFactor = Mathf.Clamp01(distToSlot / 0.72f);
                targetSpeed *= Mathf.Max(0.24f, slowFactor);
                _currentHorizSpeed = Mathf.MoveTowards(_currentHorizSpeed, targetSpeed, 30f * dt);
                horizMove = dir * (_currentHorizSpeed * dt);

                Quaternion lookRot = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, lookRot, MaxFollowTurnDegPerSec * dt);
            }
            else
            {
                _currentHorizSpeed = Mathf.MoveTowards(_currentHorizSpeed, 0f, 34f * dt);
                if (_currentHorizSpeed > 0.05f && distToSlot > 0.05f)
                {
                    horizMove = (toTarget / distToSlot) * (_currentHorizSpeed * dt);
                }
            }

            // Sidestep & firm separation so 180-degree reversals never clip avatars together.
            Vector3 away = myPos + horizMove - leaderPos;
            away.y = 0f;
            float sep = away.magnitude;
            if (sep > 0.001f && sep < MinLeaderSeparation)
            {
                Vector3 awayDir = away / sep;
                float inward = Vector3.Dot(horizMove, awayDir);
                if (inward < 0f) horizMove -= awayDir * inward;
                Vector3 push = awayDir * Mathf.Min(MinLeaderSeparation - sep, 12.0f * dt);
                if (CompanionFormationSolver.IsStepGroundSafe(myPos, horizMove + push, KillPlaneY, transform, leader.transform))
                {
                    horizMove += push;
                }
            }

            return horizMove;
        }

        private void UpdateSmoothedLeaderHeading(IslandCharacterActor leader, float leaderFlatSpeed, float dt)
        {
            if (_sharpTurnBufferTimer > 0f) _sharpTurnBufferTimer = Mathf.Max(0f, _sharpTurnBufferTimer - dt);
            Vector3 leaderPos = leader.transform.position;
            Vector3 disp = _hasPrevLeaderPos ? (leaderPos - _prevLeaderPos) : Vector3.zero;
            disp.y = 0f;
            _prevLeaderPos = leaderPos;
            _hasPrevLeaderPos = true;

            float dispMag = disp.magnitude;
            if (dispMag < 0.010f && leaderFlatSpeed < 0.08f) return;

            Vector3 leaderFwd = leader.transform.forward;
            leaderFwd.y = 0f;
            if (leaderFwd.sqrMagnitude > 0.001f) leaderFwd.Normalize();

            Vector3 targetFwd;
            if (dispMag >= 0.015f)
            {
                Vector3 moveDir = disp / dispMag;
                targetFwd = leaderFwd.sqrMagnitude > 0.001f
                    ? (moveDir * 0.72f + leaderFwd * 0.28f).normalized
                    : moveDir;
            }
            else if (leaderFwd.sqrMagnitude > 0.001f)
            {
                targetFwd = leaderFwd;
            }
            else
            {
                return;
            }

            if (Vector3.Dot(_smoothedLeaderForward, targetFwd) < -0.25f)
            {
                _sharpTurnBufferTimer = 0.45f;
            }

            _smoothedLeaderForward = Vector3.Slerp(_smoothedLeaderForward, targetFwd, 1f - Mathf.Exp(-7.5f * dt)).normalized;
        }

        private void StopAndIdle(float dt)
        {
            _isMovingTowardLeader = false;
            _currentHorizSpeed = Mathf.MoveTowards(_currentHorizSpeed, 0f, 20f * dt);
            if (_actor.Locomotion != null)
            {
                _actor.Locomotion.SetExternalLocomotionTelemetry(true, 0f, true, 0f);
            }
        }

        private static float FlatDist(Vector3 a, Vector3 b)
            => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
