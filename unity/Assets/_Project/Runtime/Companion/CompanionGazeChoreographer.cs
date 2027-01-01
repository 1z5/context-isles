using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.World;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Stop choreography (brief eye contact, then shared scenery gaze) and autonomous camp
    /// notice/return-home facing for an IslandCharacterActor. Turn speed is rate-clamped to avoid snaps.
    /// </summary>
    internal sealed class CompanionGazeChoreographer
    {
        private const float AutonomousNoticeDistance = 5.5f;
        private const float AutonomousReturnHomeRotDistance = 6.4f;
        private const float HomeTurnAreaRadius = 2.2f;
        private const float StopLookLeaderSeconds = 3.5f;
        private const float MaxStopTurnDegPerSec = 260f;
        private const float MaxAutonomousTurnDegPerSec = 240f;

        private float _stoppedSeconds;

        public void Reset() => _stoppedSeconds = 0f;

        public void UpdateStopChoreographyAndGaze(
            IslandCharacterActor actor,
            Vector3 leaderPos,
            Vector3 smoothedLeaderForward,
            bool isMovingTowardLeader,
            float leaderFlatSpeed,
            float dt)
        {
            if (actor == null) return;
            Transform t = actor.transform;

            if (!isMovingTowardLeader && leaderFlatSpeed < 0.2f)
            {
                _stoppedSeconds += dt;
                Vector3 toLeader = leaderPos - t.position;
                toLeader.y = 0f;
                Quaternion faceLeader = toLeader.sqrMagnitude > 0.04f
                    ? Quaternion.LookRotation(toLeader.normalized, Vector3.up)
                    : t.rotation;

                if (_stoppedSeconds <= StopLookLeaderSeconds)
                {
                    RotateSmoothClamped(t, faceLeader, 4.5f, MaxStopTurnDegPerSec, dt);
                    if (actor.Expression != null)
                    {
                        actor.Expression.SetBaseMood(CharacterEmotion.Relaxed);
                        actor.Expression.SetLookWorldPoint(leaderPos + Vector3.up * 1.46f, 0.85f);
                    }
                }
                else
                {
                    Quaternion lookAhead = Quaternion.LookRotation(smoothedLeaderForward, Vector3.up);
                    Quaternion relaxedRot = Quaternion.Slerp(faceLeader, lookAhead, 0.65f);
                    RotateSmoothClamped(t, relaxedRot, 2.2f, MaxStopTurnDegPerSec, dt);
                    if (actor.Expression != null)
                    {
                        actor.Expression.SetBaseMood(CharacterEmotion.Relaxed);
                        actor.Expression.SetLookWorldPoint(leaderPos + smoothedLeaderForward * 12f + Vector3.up * 1.6f, 0.75f);
                    }
                }

                return;
            }

            _stoppedSeconds = 0f;
            if (actor.Expression != null)
            {
                actor.Expression.SetBaseMood(CharacterEmotion.Relaxed);
                actor.Expression.ClearLookTarget();
            }
        }

        public void UpdateAutonomousTurn(IslandCharacterActor actor, IslandCharacterActor observer, float dt)
        {
            if (actor == null || observer == null || !observer.gameObject.activeInHierarchy) return;
            Transform t = actor.transform;

            float flatDist = FlatDist(t.position, observer.transform.position);
            CampPartnerPerformanceDirector perf = actor.PerformanceDirector;
            bool engaged = perf != null
                && (perf.CurrentState == CampPerformanceState.Chatting || perf.CurrentState == CampPerformanceState.Greeting);

            if (flatDist <= AutonomousNoticeDistance || engaged)
            {
                Vector3 toObserver = observer.transform.position - t.position;
                toObserver.y = 0f;
                if (toObserver.sqrMagnitude > 0.04f)
                {
                    Quaternion faceObs = Quaternion.LookRotation(toObserver.normalized, Vector3.up);
                    RotateSmoothClamped(t, faceObs, 4.0f, MaxAutonomousTurnDegPerSec, dt);
                }

                return;
            }

            if (flatDist >= AutonomousReturnHomeRotDistance
                && FlatDist(t.position, actor.HomePosition) <= HomeTurnAreaRadius)
            {
                RotateSmoothClamped(t, actor.HomeRotation, 2.2f, MaxAutonomousTurnDegPerSec, dt);
            }
        }

        private static void RotateSmoothClamped(Transform t, Quaternion target, float expRate, float maxDegPerSec, float dt)
        {
            Quaternion blended = Quaternion.Slerp(t.rotation, target, 1f - Mathf.Exp(-expRate * dt));
            t.rotation = Quaternion.RotateTowards(t.rotation, blended, maxDegPerSec * dt);
        }

        private static float FlatDist(Vector3 a, Vector3 b)
            => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
