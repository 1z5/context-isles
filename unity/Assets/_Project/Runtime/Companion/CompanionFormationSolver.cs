using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Ground-, clearance-, and cliff-aware dynamic slot solver for companion strolling.
    /// Prefers an oblique side-by-side position on wide paths/ramps, staggers on narrow routes,
    /// yields away from walls/cliffs with sticky-side hysteresis, and finds verified rescue spots.
    /// </summary>
    internal static class CompanionFormationSolver
    {
        private const float WalkableNormalMinY = 0.64f;
        private const float SideFlipCooldownSeconds = 0.65f;
        private const float GroundProbeUp = 1.8f;
        private const float GroundProbeDist = 4.6f;
        private const float MaxElevationDelta = 2.8f;
        private const float ClearanceRadius = 0.22f;
        private const float StepSafetyLookahead = 0.42f;

        private static readonly RaycastHit[] s_rayHits = new RaycastHit[32];
        private static readonly Collider[] s_overlaps = new Collider[32];

        public static bool TryFindSafeGroundAt(
            Vector3 candidate,
            float refY,
            float killPlaneY,
            Transform selfRoot,
            Transform leaderRoot,
            out Vector3 groundedPos)
        {
            groundedPos = candidate;
            Vector3 origin = new Vector3(candidate.x, refY + GroundProbeUp, candidate.z);
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, s_rayHits, GroundProbeDist, ~0, QueryTriggerInteraction.Ignore);

            bool found = false;
            float bestDist = float.PositiveInfinity;
            RaycastHit bestHit = default;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = s_rayHits[i];
                if (h.collider == null || IsIgnored(h.collider.transform, selfRoot, leaderRoot)) continue;
                if (h.normal.y < WalkableNormalMinY) continue;
                if (h.point.y <= killPlaneY + 0.5f) continue;
                if (Mathf.Abs(h.point.y - refY) > MaxElevationDelta) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestHit = h;
                    found = true;
                }
            }

            if (!found) return false;

            // Lift bottom hemisphere center so walkable ramps up to 45 deg never self-block the clearance capsule.
            Vector3 p0 = bestHit.point + Vector3.up * 0.62f;
            Vector3 p1 = bestHit.point + Vector3.up * 1.48f;
            int overlapCount = Physics.OverlapCapsuleNonAlloc(p0, p1, ClearanceRadius, s_overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlapCount; i++)
            {
                Collider c = s_overlaps[i];
                if (c != null && !IsIgnored(c.transform, selfRoot, leaderRoot)) return false;
            }

            groundedPos = bestHit.point;
            return true;
        }

        public static bool IsStepGroundSafe(
            Vector3 currentPos,
            Vector3 horizStep,
            float killPlaneY,
            Transform selfRoot,
            Transform leaderRoot)
        {
            horizStep.y = 0f;
            if (horizStep.sqrMagnitude < 1e-6f) return true;
            Vector3 probe = currentPos + horizStep.normalized * Mathf.Max(StepSafetyLookahead, horizStep.magnitude);
            return TryFindSafeGroundAt(probe, currentPos.y, killPlaneY, selfRoot, leaderRoot, out _);
        }

        public static bool IsPathClear(Vector3 fromPos, Vector3 toPos, Transform selfRoot, Transform leaderRoot)
        {
            Vector3 a = fromPos + Vector3.up * 0.95f;
            Vector3 b = toPos + Vector3.up * 0.95f;
            Vector3 diff = b - a;
            float dist = diff.magnitude;
            if (dist < 0.05f) return true;

            int hitCount = Physics.RaycastNonAlloc(a, diff / dist, s_rayHits, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = s_rayHits[i].collider;
                if (c != null && !IsIgnored(c.transform, selfRoot, leaderRoot)) return false;
            }

            return true;
        }

        public static bool SelectDynamicSlot(
            Vector3 leaderPos,
            Vector3 smoothedForward,
            float preferredSide,
            ref float activeSide,
            ref float sideLockTimer,
            float dt,
            bool sharpTurnBufferActive,
            float killPlaneY,
            Transform selfRoot,
            Transform leaderRoot,
            out Vector3 slotPos)
        {
            if (sideLockTimer > 0f) sideLockTimer = Mathf.Max(0f, sideLockTimer - dt);

            Vector3 fwd = smoothedForward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            float wideBack = sharpTurnBufferActive ? 0.95f : 0.35f;
            float oppSide = -activeSide;

            // Allow returning to preferred side cleanly once cooldown expires and preferred side is safe.
            if (sideLockTimer <= 0f && activeSide * preferredSide < 0f)
            {
                Vector3 prefCandidate = leaderPos + right * (preferredSide * 1.12f) - fwd * wideBack;
                if (TryFindSafeGroundAt(prefCandidate, leaderPos.y, killPlaneY, selfRoot, leaderRoot, out Vector3 prefGround)
                    && IsPathClear(leaderPos, prefGround, selfRoot, leaderRoot))
                {
                    activeSide = preferredSide;
                    oppSide = -activeSide;
                }
            }

            float[] sideOptions = { activeSide * 1.12f, oppSide * 1.12f, activeSide * 0.70f, oppSide * 0.70f, 0f };
            float[] backOptions = { wideBack, wideBack, 1.05f, 1.05f, 1.25f };

            for (int i = 0; i < sideOptions.Length; i++)
            {
                Vector3 candidate = leaderPos + right * sideOptions[i] - fwd * backOptions[i];
                if (!TryFindSafeGroundAt(candidate, leaderPos.y, killPlaneY, selfRoot, leaderRoot, out Vector3 grounded)) continue;
                if (!IsPathClear(leaderPos, grounded, selfRoot, leaderRoot)) continue;

                if (Mathf.Abs(sideOptions[i]) > 0.01f && sideOptions[i] * activeSide < 0f)
                {
                    activeSide = Mathf.Sign(sideOptions[i]);
                    sideLockTimer = SideFlipCooldownSeconds;
                }

                slotPos = grounded;
                return true;
            }

            slotPos = leaderPos - fwd * 0.85f;
            return false;
        }

        public static Vector3 FindSafeRescuePoint(
            Vector3 leaderPos,
            Vector3 smoothedForward,
            float preferredSide,
            Vector3 leaderSafePos,
            Vector3 selfSafePos,
            Vector3 homePos,
            float killPlaneY,
            Transform selfRoot,
            Transform leaderRoot)
        {
            Vector3 fwd = smoothedForward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

            Vector3[] candidates =
            {
                leaderPos - right * (preferredSide * 1.05f) - fwd * 0.75f,
                leaderPos + right * (preferredSide * 1.05f) - fwd * 0.75f,
                leaderPos - fwd * 1.25f,
                leaderSafePos - fwd * 0.65f,
                leaderSafePos,
                selfSafePos,
                homePos
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                Vector3 c = candidates[i];
                float refY = i <= 2 ? leaderPos.y : c.y;
                if (TryFindSafeGroundAt(c, refY, killPlaneY, selfRoot, leaderRoot, out Vector3 grounded))
                {
                    return grounded + Vector3.up * 0.08f;
                }
            }

            return homePos + Vector3.up * 0.08f;
        }

        private static bool IsIgnored(Transform candidate, Transform selfRoot, Transform leaderRoot)
        {
            if (candidate == null) return true;
            if (selfRoot != null && candidate.IsChildOf(selfRoot)) return true;
            if (leaderRoot != null && candidate.IsChildOf(leaderRoot)) return true;
            return false;
        }
    }
}
