using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.World;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Lightweight C1a autonomous companion brain attached to each IslandCharacterActor.
    /// Drives elastic side-rear following on slopes/porches, idle turn-and-gaze when waiting,
    /// and clean locomotion Animator telemetry without hijacking camera or player input.
    /// </summary>
    [RequireComponent(typeof(IslandCharacterActor))]
    public sealed class CompanionActorBrain : MonoBehaviour
    {
        private const float StopBandDistance = 1.85f;
        private const float StartFollowDistance = 2.65f;
        private const float SideOffsetMeters = 1.15f;
        private const float BackOffsetMeters = 1.85f;
        private const float NormalFollowSpeed = 5.4f;
        private const float CatchUpSpeed = 6.8f;
        private const float Gravity = -20f;
        private const float SafetyTeleportDistance = 22.0f;
        private const float KillPlaneY = -3.5f;
        private const float AutonomousNoticeDistance = 5.5f;
        private const float AutonomousReturnHomeRotDistance = 6.4f;
        private const float HomeTurnAreaRadius = 2.2f;

        [SerializeField] private DailyPossessionController _possession;

        private IslandCharacterActor _actor;
        private CharacterController _controller;
        private bool _isMovingTowardLeader;
        private float _verticalVelocity = -2f;
        private float _currentHorizSpeed;
        private float _sideSign = 1f;

        public bool IsMovingTowardLeader => _isMovingTowardLeader;
        public float CurrentHorizontalSpeed => _currentHorizSpeed;
        public IslandCharacterActor FollowTarget =>
            _possession != null && _possession.PossessedActor != null && !ReferenceEquals(_possession.PossessedActor, _actor)
                ? _possession.PossessedActor
                : null;

        public void ConfigurePossession(DailyPossessionController possession) => _possession = possession;

        private void Awake()
        {
            _actor = GetComponent<IslandCharacterActor>();
            _controller = GetComponent<CharacterController>();
            _sideSign = (string.Equals(_actor.CharacterId, ContextIsles.Domain.Combat.CharacterIds.Claude, System.StringComparison.Ordinal))
                ? 1f : -1f;
        }

        private void Update()
        {
            if (_actor == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (_actor.BehaviorMode != CompanionBehaviorMode.FollowingPartner)
            {
                _isMovingTowardLeader = false;
                _currentHorizSpeed = 0f;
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

            UpdateFollow(leader, dt);
        }

        private void UpdateFollow(IslandCharacterActor leader, float dt)
        {
            Vector3 leaderPos = leader.transform.position;
            Vector3 myPos = transform.position;
            float flatDistToLeader = FlatDist(myPos, leaderPos);

            // Extreme fallback only when dropped off island or hopelessly separated.
            if (myPos.y < KillPlaneY || flatDistToLeader > SafetyTeleportDistance)
            {
                Vector3 recoverPos = leaderPos - leader.transform.forward * BackOffsetMeters + leader.transform.right * (SideOffsetMeters * _sideSign);
                recoverPos.y = leaderPos.y + 0.2f;
                _actor.TeleportQuietly(recoverPos, leader.transform.rotation);
                _verticalVelocity = -2f;
                _currentHorizSpeed = 0f;
                _isMovingTowardLeader = false;
                if (_actor.Mover != null) _actor.Mover.SetExternalNormalizedSpeed(0f);
                if (_actor.Locomotion != null) _actor.Locomotion.SetExternalLocomotionTelemetry(true, 0f, true, 0f);
                return;
            }

            Vector3 desiredPoint = ComputeSideRearTarget(leader);
            Vector3 toTarget = desiredPoint - myPos;
            toTarget.y = 0f;
            float distToSlot = toTarget.magnitude;

            if (_isMovingTowardLeader)
            {
                if (distToSlot <= 0.45f || flatDistToLeader <= StopBandDistance)
                {
                    _isMovingTowardLeader = false;
                }
            }
            else if (flatDistToLeader >= StartFollowDistance)
            {
                _isMovingTowardLeader = true;
            }

            Vector3 horizMove = Vector3.zero;
            if (_isMovingTowardLeader && distToSlot > 0.05f)
            {
                Vector3 dir = toTarget / distToSlot;
                float targetSpeed = flatDistToLeader > 5.8f ? CatchUpSpeed : NormalFollowSpeed;
                float slowFactor = Mathf.Clamp01(distToSlot / 1.4f);
                targetSpeed *= Mathf.Max(0.45f, slowFactor);
                _currentHorizSpeed = Mathf.MoveTowards(_currentHorizSpeed, targetSpeed, 22f * dt);
                horizMove = dir * (_currentHorizSpeed * dt);

                Quaternion lookRot = Quaternion.LookRotation(dir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, lookRot, 1f - Mathf.Exp(-10f * dt));
            }
            else
            {
                _currentHorizSpeed = Mathf.MoveTowards(_currentHorizSpeed, 0f, 26f * dt);
                if (_currentHorizSpeed > 0.05f && distToSlot > 0.05f)
                {
                    horizMove = (toTarget / distToSlot) * (_currentHorizSpeed * dt);
                }

                Vector3 toLeader = leaderPos - myPos;
                toLeader.y = 0f;
                if (toLeader.sqrMagnitude > 0.09f)
                {
                    Quaternion faceLeader = Quaternion.LookRotation(toLeader.normalized, Vector3.up);
                    transform.rotation = Quaternion.Slerp(transform.rotation, faceLeader, 1f - Mathf.Exp(-4.5f * dt));
                }
            }

            if (_controller != null && _controller.enabled)
            {
                if (_controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -3.5f;
                else _verticalVelocity += Gravity * dt;
                float vertMove = _verticalVelocity * dt;
                // Keep extra downward stick when descending walkable ramps so follower never bounces mid-slope.
                if (_controller.isGrounded && horizMove.sqrMagnitude > 1e-6f) vertMove = Mathf.Min(vertMove, -0.18f);
                _controller.Move(horizMove + Vector3.up * vertMove);
            }

            float normSpeed = Mathf.Clamp01(_currentHorizSpeed / NormalFollowSpeed);
            bool grounded = _controller == null || _controller.isGrounded;
            if (_actor.Mover != null) _actor.Mover.SetExternalNormalizedSpeed(normSpeed);
            if (_actor.Locomotion != null)
            {
                _actor.Locomotion.SetExternalLocomotionTelemetry(true, normSpeed, grounded, _verticalVelocity);
            }

            if (_actor.Expression != null)
            {
                _actor.Expression.SetBaseMood(CharacterEmotion.Relaxed);
                if (!_isMovingTowardLeader)
                {
                    _actor.Expression.SetLookWorldPoint(leaderPos + Vector3.up * 1.46f, 0.85f);
                }
                else
                {
                    _actor.Expression.ClearLookTarget();
                }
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

        private Vector3 ComputeSideRearTarget(IslandCharacterActor leader)
        {
            Vector3 back = -leader.transform.forward;
            back.y = 0f;
            if (back.sqrMagnitude < 0.001f) back = Vector3.back;
            back.Normalize();
            Vector3 side = leader.transform.right * _sideSign;
            side.y = 0f;
            side.Normalize();

            Vector3 desired = leader.transform.position + back * BackOffsetMeters + side * SideOffsetMeters;
            Vector3 origin = leader.transform.position + Vector3.up * 0.9f;
            Vector3 dir = desired + Vector3.up * 0.9f - origin;
            RaycastHit[] hits = Physics.RaycastAll(origin, dir.normalized, dir.magnitude, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null || col.transform.IsChildOf(transform) || col.transform.IsChildOf(leader.transform)) continue;
                // Flip to opposite shoulder if the preferred side sits against a railing or column.
                return leader.transform.position + back * BackOffsetMeters - side * SideOffsetMeters;
            }

            return desired;
        }

        private static float FlatDist(Vector3 a, Vector3 b)
            => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
