using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Target abstraction decoupling player skills, AoE, TargetMark, and HomingBarrage from any
    /// single enemy class (implemented by 404 Slimes, Drift Drones, Ruin Elites, and OOM Boss).
    /// </summary>
    public interface ICombatTarget
    {
        int EntityId { get; }
        string DisplayName { get; }
        bool IsAlive { get; }
        bool IsCombatEligible { get; }
        bool IsBoss { get; }
        bool IsElite { get; }
        bool HasHardenedShell { get; }
        bool IsBroken { get; }
        BossBreakKind CurrentBreakKind { get; }
        bool IsInGoldTelegraph { get; }
        Vector3 Position { get; }
        float BodyRadius { get; }
        float AimHeight { get; }
        Transform TargetTransform { get; }

        bool ApplyDamage(int damage, float toughnessDamage, bool interruptGoldTelegraph);
        void PauseVisualForHitstop(float unscaledSeconds);
        void UpdateMarkVisual(int activeStacks);
        void ApplyPull(Vector3 pullCenter, float maxPullMeters);
        void ApplySlow(float durationSeconds);
    }

    /// <summary>
    /// Lightweight per-scene registry of active <see cref="ICombatTarget"/> instances.
    /// Supports both CombatSandbox (1 Boss) and MainIsland (multiple waves, elites, and Boss).
    /// </summary>
    public sealed class CombatTargetRegistry
    {
        private readonly List<ICombatTarget> _targets = new List<ICombatTarget>(16);

        public IReadOnlyList<ICombatTarget> AllTargets => _targets;

        public void Register(ICombatTarget target)
        {
            if (target == null || _targets.Contains(target)) return;
            _targets.Add(target);
        }

        public void Unregister(ICombatTarget target)
        {
            if (target != null) _targets.Remove(target);
        }

        public void Clear() => _targets.Clear();

        public bool HasAnyAlive()
        {
            for (int i = 0; i < _targets.Count; i++)
            {
                if (_targets[i] != null && _targets[i].IsAlive) return true;
            }

            return false;
        }

        public ICombatTarget FindByEntityId(int entityId)
        {
            for (int i = 0; i < _targets.Count; i++)
            {
                ICombatTarget t = _targets[i];
                if (t != null && t.EntityId == entityId) return t;
            }

            return null;
        }

        public ICombatTarget FindPrimaryTarget(
            Vector3 from,
            float maxSearchRange = 32f,
            ICombatTarget preferred = null,
            float maxVerticalDelta = 4.5f)
        {
            if (IsEligibleInRange(preferred, from, maxSearchRange, maxVerticalDelta))
            {
                return preferred;
            }

            ICombatTarget nearest = null;
            float bestDist = float.PositiveInfinity;
            for (int i = 0; i < _targets.Count; i++)
            {
                ICombatTarget t = _targets[i];
                if (!IsEligibleInRange(t, from, maxSearchRange, maxVerticalDelta)) continue;
                float d = FlatDistance(from, t.Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    nearest = t;
                }
            }

            return nearest;
        }

        public bool HasAnyEngagedNearby(Vector3 from, float maxRange = 22f, float maxVerticalDelta = 4.5f)
        {
            for (int i = 0; i < _targets.Count; i++)
            {
                if (IsEligibleInRange(_targets[i], from, maxRange, maxVerticalDelta)) return true;
            }

            return false;
        }

        public int FindAliveInRadius(Vector3 center, float radius, List<ICombatTarget> results, float maxVerticalDelta = 3.5f)
        {
            results.Clear();
            for (int i = 0; i < _targets.Count; i++)
            {
                ICombatTarget t = _targets[i];
                if (t == null || !t.IsAlive || !t.IsCombatEligible) continue;
                if (Mathf.Abs(center.y - t.Position.y) > maxVerticalDelta) continue;
                if (FlatDistance(center, t.Position) <= radius + t.BodyRadius)
                {
                    results.Add(t);
                }
            }

            return results.Count;
        }

        private static bool IsEligibleInRange(ICombatTarget t, Vector3 from, float maxRange, float maxVerticalDelta)
        {
            if (t == null || !t.IsAlive || !t.IsCombatEligible) return false;
            if (Mathf.Abs(from.y - t.Position.y) > maxVerticalDelta) return false;
            return FlatDistance(from, t.Position) <= maxRange;
        }

        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
