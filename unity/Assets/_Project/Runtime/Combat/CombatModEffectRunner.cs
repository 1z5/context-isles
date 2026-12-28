using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Progression;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Runs time-sliced M2 combat effects extracted from <see cref="CombatEncounterController"/>:
    /// - DeepSeek Q FieldZone DoT + slow ticks
    /// - EchoRefactorBlades delayed dual sword-wave follow-ups
    /// - PerfectDodgeMark passive (HandoffEligible = false) surrounding TargetMark application
    /// </summary>
    public sealed class CombatModEffectRunner
    {
        private struct PendingEchoBlade
        {
            public ICombatTarget Target;
            public int Damage;
            public float RemainingSeconds;
        }

        private const float FieldZoneTickInterval = 0.75f;
        private const int FieldZoneTickDamage = 28;
        public const float FieldZoneRadius = 6.5f;

        private readonly CombatEncounterController _host;
        private readonly CombatOrbVisualTracker _orbs;
        private readonly List<PendingEchoBlade> _echoBlades = new List<PendingEchoBlade>(6);
        private readonly List<ICombatTarget> _scratchTargets = new List<ICombatTarget>(16);
        private float _fieldZoneTickAccum;

        public CombatModEffectRunner(CombatEncounterController host, CombatOrbVisualTracker orbs)
        {
            _host = host;
            _orbs = orbs;
        }

        public void Clear()
        {
            _echoBlades.Clear();
            _fieldZoneTickAccum = 0f;
        }

        public void ScheduleEchoRefactorBlades(ICombatTarget target, int baseRefactorDamage)
        {
            if (target == null || !target.IsAlive) return;
            int perBlade = Mathf.Max(25, Mathf.RoundToInt(baseRefactorDamage * 0.225f));
            _echoBlades.Add(new PendingEchoBlade { Target = target, Damage = perBlade, RemainingSeconds = 0.16f });
            _echoBlades.Add(new PendingEchoBlade { Target = target, Damage = perBlade, RemainingSeconds = 0.32f });
        }

        public void TriggerPerfectDodgePassiveMark(Vector3 playerPos)
        {
            if (!_host.Mods.HasPerfectDodgePassiveMark) return;
            int count = _host.Targets.FindAliveInRadius(playerPos, 9.5f, _scratchTargets);
            if (count == 0) return;

            var entityIds = new int[count];
            for (int i = 0; i < count; i++) entityIds[i] = _scratchTargets[i].EntityId;

            var passiveMark = new ContextPayload(
                _host.AllocatePayloadId(),
                PayloadType.TargetMark,
                CharacterIds.Claude,
                "claude_sonnet",
                EffortTier.Low,
                6.0f,
                0f,
                2,
                _host.Mods.MarkMaxStacks,
                entityIds);
            // Strictly passive: never steals HandoffEligible from the player's active ChargeOrb (docs/01 §五).
            _host.ContextManager.RegisterPayload(passiveMark, isPassiveOrPluginDerived: true);
            _host.RecordModTriggered(PromptModIds.PerfectDodgeMark);
        }

        public void Tick(float scaledDt)
        {
            if (scaledDt <= 0f) return;
            TickEchoBlades(scaledDt);
            TickActiveFieldZones(scaledDt);
        }

        private void TickEchoBlades(float dt)
        {
            for (int i = _echoBlades.Count - 1; i >= 0; i--)
            {
                PendingEchoBlade blade = _echoBlades[i];
                blade.RemainingSeconds -= dt;
                if (blade.RemainingSeconds > 0f)
                {
                    _echoBlades[i] = blade;
                    continue;
                }

                _echoBlades.RemoveAt(i);
                if (blade.Target != null && blade.Target.IsAlive)
                {
                    _host.ApplyDamageToTarget(blade.Target, blade.Damage, 8f, false, DamagePopKind.Skill);
                    CombatVfxPrimitives.SpawnSlashArc(
                        blade.Target.Position + Vector3.up * 1.15f,
                        Quaternion.Euler(0f, i * 65f + 25f, 0f),
                        new Color(1.0f, 0.72f, 0.18f, 1f),
                        3.0f,
                        0.18f);
                }
            }
        }

        private void TickActiveFieldZones(float dt)
        {
            IReadOnlyList<ContextPayload> active = _host.ContextManager.ActivePayloads;
            bool hasZone = false;
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i].IsActive && active[i].Type == PayloadType.FieldZone)
                {
                    hasZone = true;
                    break;
                }
            }

            if (!hasZone)
            {
                _fieldZoneTickAccum = 0f;
                return;
            }

            _fieldZoneTickAccum += dt;
            if (_fieldZoneTickAccum < FieldZoneTickInterval) return;
            _fieldZoneTickAccum -= FieldZoneTickInterval;

            for (int i = 0; i < active.Count; i++)
            {
                ContextPayload payload = active[i];
                if (!payload.IsActive || payload.Type != PayloadType.FieldZone) continue;
                if (!_orbs.TryGetAnchor(payload.Id, out Vector3 center)) continue;

                int hitCount = _host.Targets.FindAliveInRadius(center, FieldZoneRadius, _scratchTargets);
                for (int t = 0; t < hitCount; t++)
                {
                    ICombatTarget target = _scratchTargets[t];
                    target.ApplySlow(1.0f);
                    _host.ApplyDamageToTarget(target, FieldZoneTickDamage, 4f, false, DamagePopKind.Normal);
                }
            }
        }
    }
}
