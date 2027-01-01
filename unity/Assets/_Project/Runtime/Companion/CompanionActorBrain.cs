using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.World;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Dynamic side-by-side autonomous companion brain attached to each IslandCharacterActor.
    /// Drives cliff- and obstacle-aware oblique-abreast strolling, sharp-turn buffering,
    /// synced vertical gravity across switch/dismiss handoffs, anti-loop safe recovery,
    /// and alive stop choreography (brief eye contact, then looking out over scenery together).
    /// </summary>
    [RequireComponent(typeof(IslandCharacterActor))]
    public sealed class CompanionActorBrain : MonoBehaviour
    {
        private const float StopBandDistance = 0.92f;
        private const float StartFollowDistance = 1.50f;
        private const float SlotResumeThreshold = 0.42f;
        private const float SlotArriveThreshold = 0.22f;
        private const float NormalFollowSpeed = 5.6f;
        private const float CatchUpSpeed = 6.9f;
        private const float MinLeaderSeparation = 0.82f;
        private const float Gravity = -20f;
        private const float SafetyTeleportDistance = 22.0f;
        private const float KillPlaneY = -3.5f;
        private const float RescueCooldownSeconds = 0.55f;
        private const float AutonomousNoticeDistance = 5.5f;
        private const float AutonomousReturnHomeRotDistance = 6.4f;
        private const float HomeTurnAreaRadius = 2.2f;
        private const float StopLookLeaderSeconds = 3.5f;

        [SerializeField] private DailyPossessionController _possession;

        private IslandCharacterActor _actor;
        private CharacterController _controller;
        private bool _isMovingTowardLeader;
        private bool _wasFollowingLastFrame;
        private bool _hasSmoothedSlot;
        private bool _hasSafeSelfPos;
        private bool _hasSafeLeaderPos;
        private float _verticalVelocity = -2f;
        private float _currentHorizSpeed;
        private float _preferredSide = 1f;
        private float _activeSide = 1f;
        private float _sideLockTimer;
        private float _sharpTurnBufferTimer;
        private float _rescueCooldownTimer;
        private float _stoppedSeconds;
        private Vector3 _smoothedLeaderForward = Vector3.forward;
        private Vector3 _smoothedSlotPos;
        private Vector3 _lastSafeSelfPos;
        private Vector3 _lastSafeLeaderPos;

        public bool IsMovingTowardLeader => _isMovingTowardLeader;
        public float CurrentHorizontalSpeed => _currentHorizSpeed;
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
                _isMovingTowardLeader = false;
                _currentHorizSpeed = 0f;
                _stoppedSeconds = 0f;
                if (_actor.Locomotion != null)
                {
                    _actor.Locomotion.SetExternalLocomotionTelemetry(false, 0f, true, 0f);
                }

                if (_actor.BehaviorMode == CompanionBehaviorMode.AutonomousCamp)
                {
                    UpdateAutonomousTurn(dt);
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
                _activeSide = _preferredSide;
                _hasSmoothedSlot = false;
                _stoppedSeconds = 0f;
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

            Vector3 horizMove = ComputeHorizontalStep(leader, leaderPos, myPos, toTarget, distToSlot, flatDistToLeader, dt);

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

            UpdateStopChoreographyAndGaze(leaderPos, leaderFlatSpeed, dt);
        }

        private Vector3 ComputeHorizontalStep(
            IslandCharacterActor leader,
            Vector3 leaderPos,
            Vector3 myPos,
            Vector3 toTarget,
            float distToSlot,
            float flatDistToLeader,
            float dt)
        {
            Vector3 horizMove = Vector3.zero;
            if (_isMovingTowardLeader && distToSlot > 0.05f)
            {
                Vector3 dir = toTarget / distToSlot;
                float targetSpeed = (flatDistToLeader > 3.2f || distToSlot > 0.85f) ? CatchUpSpeed : NormalFollowSpeed;
                float slowFactor = Mathf.Clamp01(distToSlot / 0.72f);
                targetSpeed *= Mathf.Max(0.24f, slowFactor);
                _currentHorizSpeed = Mathf.MoveTowards(_currentHorizSpeed, targetSpeed, 30f * dt);
                horizMove = dir * (_currentHorizSpeed * dt);

                Quaternion lookRot = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, 1f - Mathf.Exp(-10f * dt));
            }
            else
            {
                _currentHorizSpeed = Mathf.MoveTowards(_currentHorizSpeed, 0f, 34f * dt);
                if (_currentHorizSpeed > 0.05f && distToSlot > 0.05f)
                {
                    horizMove = (toTarget / distToSlot) * (_currentHorizSpeed * dt);
                }
            }

            // Gentle separation so dresses/capsules never clip on sudden stops.
            Vector3 away = myPos + horizMove - leaderPos;
            away.y = 0f;
            float sep = away.magnitude;
            if (sep > 0.001f && sep < MinLeaderSeparation)
            {
                Vector3 push = (away / sep) * Mathf.Min((MinLeaderSeparation - sep), 3.0f * dt);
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
            if (leaderFlatSpeed <= 0.35f) return;

            Vector3 fwd = leader.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) return;
            fwd.Normalize();

            if (Vector3.Dot(_smoothedLeaderForward, fwd) < -0.25f)
            {
                _sharpTurnBufferTimer = 0.45f;
            }

            _smoothedLeaderForward = Vector3.Slerp(_smoothedLeaderForward, fwd, 1f - Mathf.Exp(-6.5f * dt)).normalized;
        }

        private void UpdateStopChoreographyAndGaze(Vector3 leaderPos, float leaderFlatSpeed, float dt)
        {
            if (!_isMovingTowardLeader && leaderFlatSpeed < 0.2f)
            {
                _stoppedSeconds += dt;
                Vector3 toLeader = leaderPos - transform.position;
                toLeader.y = 0f;
                Quaternion faceLeader = toLeader.sqrMagnitude > 0.04f
                    ? Quaternion.LookRotation(toLeader.normalized, Vector3.up)
                    : transform.rotation;

                if (_stoppedSeconds <= StopLookLeaderSeconds)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, faceLeader, 1f - Mathf.Exp(-4.5f * dt));
                    if (_actor.Expression != null)
                    {
                        _actor.Expression.SetBaseMood(CharacterEmotion.Relaxed);
                        _actor.Expression.SetLookWorldPoint(leaderPos + Vector3.up * 1.46f, 0.85f);
                    }
                }
                else
                {
                    // Relax gently and gaze out over the sky-sea scenery together.
                    Quaternion lookAhead = Quaternion.LookRotation(_smoothedLeaderForward, Vector3.up);
                    Quaternion relaxedRot = Quaternion.Slerp(faceLeader, lookAhead, 0.65f);
                    transform.rotation = Quaternion.Slerp(transform.rotation, relaxedRot, 1f - Mathf.Exp(-2.2f * dt));
                    if (_actor.Expression != null)
                    {
                        _actor.Expression.SetBaseMood(CharacterEmotion.Relaxed);
                        _actor.Expression.SetLookWorldPoint(leaderPos + _smoothedLeaderForward * 12f + Vector3.up * 1.6f, 0.75f);
                    }
                }

                return;
            }

            _stoppedSeconds = 0f;
            if (_actor.Expression != null)
            {
                _actor.Expression.SetBaseMood(CharacterEmotion.Relaxed);
                _actor.Expression.ClearLookTarget();
            }
        }

        private void UpdateAutonomousTurn(float dt)
        {
            IslandCharacterActor observer = FollowTarget;
            if (observer == null || !observer.gameObject.activeInHierarchy) return;

            float flatDist = FlatDist(transform.position, observer.transform.position);
            CampPartnerPerformanceDirector perf = _actor.PerformanceDirector;
            bool engaged = perf != null
                && (perf.CurrentState == CampPerformanceState.Chatting || perf.CurrentState == CampPerformanceState.Greeting);

            if (flatDist <= AutonomousNoticeDistance || engaged)
            {
                Vector3 toObserver = observer.transform.position - transform.position;
                toObserver.y = 0f;
                if (toObserver.sqrMagnitude > 0.04f)
                {
                    Quaternion faceObs = Quaternion.LookRotation(toObserver.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, faceObs, 1f - Mathf.Exp(-4.0f * dt));
                }

                return;
            }

            if (flatDist >= AutonomousReturnHomeRotDistance
                && FlatDist(transform.position, _actor.HomePosition) <= HomeTurnAreaRadius)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, _actor.HomeRotation, 1f - Mathf.Exp(-2.2f * dt));
            }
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
