using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Arena positioning & blink helper extracted from <see cref="BossHallucinationController"/>
    /// to keep Boss AI and spatial math decoupled and concise.
    /// </summary>
    internal static class BossArenaNavigation
    {
        private static readonly float[] BlinkAngleCandidates = { 0f, 50f, -50f, 100f, -100f, 150f, -150f };

        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        public static Vector3 ComputeGapClosePosition(
            Vector3 bossPos,
            Vector3 playerPos,
            Vector3 arenaCenter,
            float standOffMeters,
            float arenaHalfExtent)
        {
            Vector3 towardBoss = bossPos - playerPos;
            towardBoss.y = 0f;
            Vector3 dir = towardBoss.sqrMagnitude > 0.01f ? towardBoss.normalized : Vector3.forward;
            Vector3 landing = playerPos + dir * standOffMeters;
            return ClampToArena(landing, arenaCenter, arenaHalfExtent, bossPos.y);
        }

        /// <summary>
        /// Repositions relative to the PLAYER (not the world origin): tries the direction away from the player first,
        /// then fans out, clamped to the arena around arenaCenter, keeping the candidate farthest from the player.
        /// </summary>
        public static Vector3 ComputeEscapeBlinkPosition(
            Vector3 bossPos,
            Vector3 playerPos,
            Vector3 arenaCenter,
            float blinkDistance,
            float arenaHalfExtent)
        {
            Vector3 flatPlayer = new Vector3(playerPos.x, 0f, playerPos.z);
            Vector3 away = bossPos - playerPos;
            away.y = 0f;
            Vector3 baseDir = away.sqrMagnitude > 0.25f ? away.normalized : Vector3.forward;

            Vector3 best = bossPos;
            float bestDist = -1f;
            for (int i = 0; i < BlinkAngleCandidates.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, BlinkAngleCandidates[i], 0f) * baseDir;
                Vector3 candidate = ClampToArena(playerPos + dir * blinkDistance, arenaCenter, arenaHalfExtent, bossPos.y);
                float d = Vector3.Distance(new Vector3(candidate.x, 0f, candidate.z), flatPlayer);
                if (d > bestDist + 0.01f)
                {
                    best = candidate;
                    bestDist = d;
                }

                if (d >= blinkDistance - 0.01f) break;
            }

            return best;
        }

        private static Vector3 ClampToArena(Vector3 pos, Vector3 arenaCenter, float halfExtent, float y)
        {
            pos.x = Mathf.Clamp(pos.x, arenaCenter.x - halfExtent, arenaCenter.x + halfExtent);
            pos.z = Mathf.Clamp(pos.z, arenaCenter.z - halfExtent, arenaCenter.z + halfExtent);
            pos.y = y;
            return pos;
        }
    }
}
