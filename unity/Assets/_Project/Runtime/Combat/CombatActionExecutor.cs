using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Executes concrete M1/M2 player combat actions (strike-frame-synced 3-hit normals with cleave,
    /// EffortTier E skills, AoE Q bursts + DeepSeek FieldZone, and natural orb detonations) against
    /// any <see cref="ICombatTarget"/> via <see cref="CombatTargetRegistry"/>.
    /// </summary>
    public sealed class CombatActionExecutor
    {
        public const float ClaudeNormalReach = 4.4f;
        public const float ClaudeMaxLunge = 1.6f;
        public const float DeepSeekNormalReach = 12.5f;
        public const float DeepSeekSkillMaxRange = 15.0f;
        public const float ClaudeSkillMaxRange = 8.0f;
        public const float ClaudeBurstMaxRange = 9.0f;
        public const float OrbBlastRadius = 4.0f;
        public const float BossBodyRadius = 1.0f;

        public const float ClaudeStrike12Delay = 0.11f;
        public const float ClaudeStrike3Delay = 0.14f;
        public const float DeepSeekStrikeDelay = 0.12f;

        private readonly CombatEncounterController _host;
        private readonly CombatEventBus _bus;
        private readonly TimeScaleManager _timeScale;
        private readonly ThirdPersonMover _mover;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly CombatOrbVisualTracker _orbs;
        private readonly CharacterLocomotionAnimator _animator;
        private readonly List<ICombatTarget> _hitBuffer = new List<ICombatTarget>(16);

        private bool _hasPendingStrike;
        private string _pendingStrikeCharacterId;
        private int _pendingStrikeComboStep;
        private float _pendingStrikeRemaining;
        private bool _notifiedHardenedShell;

        public CombatActionExecutor(
            CombatEncounterController host,
            CombatEventBus bus,
            TimeScaleManager timeScale,
            ThirdPersonMover mover,
            SimpleOrbitCameraRig cameraRig,
            CombatOrbVisualTracker orbs,
            CharacterLocomotionAnimator animator)
        {
            _host = host;
            _bus = bus;
            _timeScale = timeScale;
            _mover = mover;
            _cameraRig = cameraRig;
            _orbs = orbs;
            _animator = animator;
        }

        public bool HasPendingNormalStrike => _hasPendingStrike;
        public bool LastNormalStrikeHit { get; private set; }

        private bool ActiveIsClaude => string.Equals(_host.ActiveCharacterId, CharacterIds.Claude, StringComparison.Ordinal);

        public void CancelPendingStrike() => _hasPendingStrike = false;
        public void ResetEncounterHints() => _notifiedHardenedShell = false;

        public void Tick(float scaledDt)
        {
            if (!_hasPendingStrike || scaledDt <= 0f) return;

            _pendingStrikeRemaining -= scaledDt;
            if (_pendingStrikeRemaining > 0f) return;

            _hasPendingStrike = false;
            ResolvePendingNormalStrike(_pendingStrikeCharacterId, _pendingStrikeComboStep);
        }

        public bool ExecuteNormalSwing(int comboStep, out float attackLockSeconds, out float movementLockSeconds)
        {
            attackLockSeconds = 0f;
            movementLockSeconds = 0f;
            ICombatTarget target = _host.GetPrimaryTarget();
            if (target == null || !target.IsAlive || _mover == null) return false;

            bool isClaude = ActiveIsClaude;
            float strikeDelay = isClaude
                ? (comboStep == 3 ? ClaudeStrike3Delay : ClaudeStrike12Delay)
                : DeepSeekStrikeDelay;
            movementLockSeconds = isClaude ? (comboStep == 3 ? 0.18f : 0.15f) : (comboStep == 3 ? 0.18f : 0.16f);
            attackLockSeconds = isClaude ? (comboStep == 3 ? 0.28f : 0.20f) : (comboStep == 3 ? 0.38f : 0.28f);

            Vector3 toTarget = FlatTo(target.Position);
            float dist = toTarget.magnitude;
            if (dist > 0.1f)
            {
                _mover.SetAttackMovementPaused(true);
                _mover.ForceFaceDirection(toTarget);
                if (isClaude && dist > 2.2f && dist <= ClaudeNormalReach + ClaudeMaxLunge)
                {
                    _mover.ApplyAttackLunge(toTarget, Mathf.Min(ClaudeMaxLunge, dist - 2.0f));
                }
            }

            if (_animator != null) _animator.PlayAttack(comboStep);

            _hasPendingStrike = true;
            _pendingStrikeCharacterId = _host.ActiveCharacterId;
            _pendingStrikeComboStep = comboStep;
            _pendingStrikeRemaining = strikeDelay;
            LastNormalStrikeHit = false;
            return true;
        }

        private void ResolvePendingNormalStrike(string characterId, int comboStep)
        {
            ICombatTarget primary = _host.GetPrimaryTarget();
            if (primary == null || !primary.IsAlive || _mover == null) return;

            bool isClaude = string.Equals(characterId, CharacterIds.Claude, StringComparison.Ordinal);
            Color fxColor = isClaude ? new Color(1.0f, 0.56f, 0.22f, 1f) : new Color(0.24f, 0.72f, 1.0f, 1f);
            CombatVfxPrimitives.SpawnSlashArc(
                _mover.transform.position + _mover.transform.forward * 1.15f + Vector3.up * 1.0f,
                _mover.transform.rotation, fxColor, comboStep == 3 ? 2.4f : 1.6f, 0.16f);

            float reach = isClaude ? ClaudeNormalReach : DeepSeekNormalReach;
            if (FlatTo(primary.Position).magnitude > reach) return;

            LastNormalStrikeHit = true;
            _host.TokenPool.GainFromNormalSwing(comboStep);
            if (!isClaude) _host.IncrementDeepSeekChainFocus();

            float toughness = CombatDamageCalculator.ComputeNormalSwingToughness(comboStep);
            int dmg = CombatDamageCalculator.ComputeNormalSwingDamage(characterId, comboStep, primary.CurrentBreakKind);
            if (primary.HasHardenedShell)
            {
                BossHardenedShellRules.ApplyToNormalAttack(dmg, toughness, true, primary.IsBroken, out dmg, out toughness);
                if (!_notifiedHardenedShell)
                {
                    _notifiedHardenedShell = true;
                    Banner("⚠ Boss 过载外壳减伤（普攻 45%）！用 [E] 铺水核 → [R] 接力破防打出 1.55x 爆发！");
                }
            }

            _host.ApplyDamageToTarget(primary, dmg, toughness, false, DamagePopKind.Normal);
            _host.TriggerLocalHitstop(comboStep == 3 ? 0.042f : 0.020f, primary);

            // Cleave nearby enemies (Claude melee sweep or DeepSeek 3rd-hit whale splash).
            float cleaveRadius = isClaude ? 2.8f : (comboStep == 3 ? 2.6f : 0f);
            if (cleaveRadius > 0f)
            {
                int nearby = _host.Targets.FindAliveInRadius(primary.Position, cleaveRadius, _hitBuffer);
                for (int i = 0; i < nearby; i++)
                {
                    ICombatTarget extra = _hitBuffer[i];
                    if (extra == primary) continue;
                    int splashDmg = CombatDamageCalculator.ComputeNormalSwingDamage(characterId, comboStep, extra.CurrentBreakKind);
                    _host.ApplyDamageToTarget(extra, splashDmg, toughness * 0.75f, false, DamagePopKind.Normal);
                }
            }

            if (isClaude && primary.IsAlive) TryApplyMarkStackOrFinisher(primary);
        }

        public bool ExecuteSkillE(EffortTier tier)
        {
            ICombatTarget target = _host.GetPrimaryTarget();
            if (target == null || !target.IsAlive || _mover == null) return false;
            return ActiveIsClaude ? CastClaudeMark(tier, target) : CastDeepSeekOrb(tier, target);
        }

        public bool ExecuteBurstQ()
        {
            ICombatTarget primary = _host.GetPrimaryTarget();
            if (primary == null || !primary.IsAlive || _mover == null) return false;

            bool isClaude = ActiveIsClaude;
            Vector3 toTarget = FlatTo(primary.Position);
            if (isClaude && toTarget.magnitude > ClaudeBurstMaxRange)
            {
                Banner($"目标超出 Claude 绝刃距离（{ClaudeBurstMaxRange:F0}m），靠近后再按 Q");
                return false;
            }

            int qCost = _host.Lab != null
                ? _host.Lab.ScaleSkillTokenCost(CombatBalanceDefaults.BurstQTokenCost)
                : CombatBalanceDefaults.BurstQTokenCost;
            if (!_host.TokenPool.TrySpend(qCost))
            {
                _host.NotifyLowToken();
                return false;
            }

            CancelPendingStrike();
            if (isClaude && toTarget.magnitude > 2.2f) _mover.ApplyAttackLunge(toTarget, toTarget.magnitude - 1.8f);
            else _mover.ForceFaceDirection(toTarget);
            _host.LockMovementBriefly(0.20f);
            if (_animator != null) _animator.PlaySkill();

            Vector3 center = primary.Position;
            float aoeRadius = isClaude ? 6.2f : 9.5f;
            int primaryDmg = CombatDamageCalculator.ComputeBurstQDamage(_host.ActiveCharacterId, primary.CurrentBreakKind);
            if (_host.Lab != null) primaryDmg = _host.Lab.ScaleSkillDamage(primaryDmg);
            int count = _host.Targets.FindAliveInRadius(center, aoeRadius, _hitBuffer);
            bool hitPrimary = false;
            for (int i = 0; i < count; i++)
            {
                ICombatTarget t = _hitBuffer[i];
                if (t == primary) hitPrimary = true;
                int d = CombatDamageCalculator.ComputeBurstQDamage(_host.ActiveCharacterId, t.CurrentBreakKind);
                if (_host.Lab != null) d = _host.Lab.ScaleSkillDamage(d);
                _host.ApplyDamageToTarget(t, d, 35f, false, DamagePopKind.BurstQ);
            }

            if (!hitPrimary && primary.IsAlive)
            {
                _host.ApplyDamageToTarget(primary, primaryDmg, 35f, false, DamagePopKind.BurstQ);
            }

            if (isClaude && primary.IsAlive)
            {
                _host.TryConsumeClaudeOverflowBurst(primary);
            }

            Color burstColor = isClaude ? new Color(1.0f, 0.68f, 0.18f, 1f) : new Color(0.18f, 0.66f, 1.0f, 1f);
            CombatVfxPrimitives.SpawnExpandingRing(center + Vector3.up * 0.4f, burstColor, 0.8f, 9.5f, 0.48f);
            _host.TriggerBurstCinematic(_host.ActiveCharacterId, center);
            if (_host.BurstCinematic == null && _timeScale != null) _timeScale.TriggerHitstop(0.08f, 0.085f);
            if (_cameraRig != null) _cameraRig.TriggerShake(0.30f, 0.22f);

            // DeepSeek Q spawns a visible slow+DoT FieldZone (7s). If a ChargeOrb is already eligible, register as
            // passive so it NEVER steals handoff eligibility from the active ChargeOrb; otherwise R triggers ZoneCollapse.
            if (!isClaude)
            {
                ContextPayload existing = _host.ContextManager.GetEligiblePayload();
                bool keepExistingOrb = existing != null && existing.Type == PayloadType.ChargeOrb;
                var zone = new ContextPayload(
                    _host.AllocatePayloadId(), PayloadType.FieldZone, CharacterIds.DeepSeek, "deepseek_r1",
                    EffortTier.Medium, 7.0f);
                _host.ContextManager.RegisterPayload(zone, isPassiveOrPluginDerived: keepExistingOrb);
                _orbs.SpawnZone(zone, center, CombatModEffectRunner.FieldZoneRadius);
            }

            Banner(isClaude ? $"Q · 架构重构绝刃！({primaryDmg})" : $"Q · 开源洪流！({primaryDmg})");
            return true;
        }

        public void HandleNaturalOrbDetonation(ContextPayload payload)
        {
            ICombatTarget fallbackTarget = _host.GetPrimaryTarget();
            Vector3 fallback = fallbackTarget != null ? fallbackTarget.Position + Vector3.up : Vector3.zero;
            Vector3 pos = _orbs.Consume(payload.Id, fallback);
            int focusStacks = _host.ConsumeDeepSeekChainFocus();
            int focusCap = _host.Mods.MaxChainFocusStacks;

            CombatVfxPrimitives.SpawnExpandingRing(pos, new Color(0.18f, 0.62f, 1.0f, 1f), 0.8f, OrbBlastRadius * 2f, 0.42f);
            if (_cameraRig != null) _cameraRig.TriggerShake(0.22f, 0.16f);

            int hitCount = _host.Targets.FindAliveInRadius(pos, OrbBlastRadius, _hitBuffer);
            if (hitCount == 0)
            {
                Banner("水核自然爆炸落空——目标已离开爆炸范围（可改用 R 截断）");
                return;
            }

            int displayDmg = 0;
            if (focusStacks > CombatDamageCalculator.MaxChainFocusStacks)
            {
                _host.RecordModTriggered(ContextIsles.Domain.Progression.PromptModIds.DeepChainFocus);
            }

            for (int i = 0; i < hitCount; i++)
            {
                ICombatTarget t = _hitBuffer[i];
                int dmg = CombatDamageCalculator.ComputeNaturalOrbDetonationDamage(payload.EffortTier, focusStacks, t.CurrentBreakKind, focusCap);
                if (dmg > displayDmg) displayDmg = dmg;
                _host.ApplyDamageToTarget(t, dmg, 24f, false, DamagePopKind.NaturalDetonation, pos);

                if (_host.Mods.HasWhaleBonusSplash && t.IsAlive)
                {
                    int bonus = Mathf.RoundToInt(dmg * 0.35f);
                    _host.ApplyDamageToTarget(t, bonus, 10f, false, DamagePopKind.NaturalDetonation, t.Position + Vector3.up * 1.4f);
                }
            }

            if (_host.Mods.HasWhaleBonusSplash)
            {
                CombatVfxPrimitives.SpawnExpandingRing(pos + Vector3.up * 0.25f, new Color(0.32f, 0.88f, 1.0f, 1f), 1.2f, OrbBlastRadius * 2.4f, 0.50f);
                _host.RecordModTriggered(ContextIsles.Domain.Progression.PromptModIds.WhaleRefundCore);
            }

            int refund = _host.Mods.NaturalOrbHitRefund;
            if (refund > 0 && _host.TokenPool.TryGainFromOrbRefund(payload.Id, hitValidEnemy: true, refundAmount: refund))
            {
                Banner($"回流鲸核满蓄力核爆！({displayDmg}) +{refund} Token");
            }
            else
            {
                Banner($"蓝鲸满蓄力自然核爆！({displayDmg})");
            }
        }

        private bool CastDeepSeekOrb(EffortTier tier, ICombatTarget primary)
        {
            Vector3 toTarget = FlatTo(primary.Position);
            float dist = toTarget.magnitude;
            if (dist > DeepSeekSkillMaxRange)
            {
                Banner($"目标超出蓝鲸水核射程（{DeepSeekSkillMaxRange:F0}m，当前 {dist:F0}m），靠近后再按 E");
                return false;
            }

            EffortSpec spec = CombatBalanceDefaults.GetDeepSeekSpec(tier == EffortTier.Max ? EffortTier.High : tier);
            int cost = _host.Lab != null ? _host.Lab.ScaleSkillTokenCost(spec.TokenCost) : spec.TokenCost;
            if (!_host.TokenPool.TrySpend(cost))
            {
                _host.NotifyLowToken();
                return false;
            }

            CancelPendingStrike();
            float duration = spec.PostReleaseDetonationSeconds * _host.Mods.OrbDurationMultiplier;
            if (_host.Mods.OrbDurationMultiplier < 0.99f)
            {
                _host.RecordModTriggered(ContextIsles.Domain.Progression.PromptModIds.DeepChainFocus);
            }
            var orb = new ContextPayload(
                _host.AllocatePayloadId(), PayloadType.ChargeOrb, CharacterIds.DeepSeek, "deepseek_r1",
                spec.Tier, duration, spec.InitialMaturity,
                targetEntityIds: new[] { primary.EntityId });
            _host.ContextManager.RegisterPayload(orb);

            Vector3 orbDir = dist > 0.05f ? toTarget / dist : _mover.transform.forward;
            float standOff = Mathf.Min(dist * 0.30f, 2.2f);
            Vector3 orbPos = primary.Position - orbDir * standOff + Vector3.up * 1.15f;
            _orbs.Spawn(orb, orbPos, _host.Mods.GoldenWindowMin, _host.Mods.GoldenWindowMax);
            _mover.ForceFaceDirection(toTarget);
            _host.LockMovementBriefly(0.18f);
            if (_animator != null) _animator.PlaySkill();
            Banner($"DeepSeek 释放 [{spec.Tier}] 蓄力核 (-{spec.TokenCost} Token)");
            return true;
        }

        private bool CastClaudeMark(EffortTier tier, ICombatTarget primary)
        {
            Vector3 toTarget = FlatTo(primary.Position);
            float dist = toTarget.magnitude;
            if (dist > ClaudeSkillMaxRange)
            {
                Banner($"目标超出 Claude 突进距离（{ClaudeSkillMaxRange:F0}m），靠近后再按 E");
                return false;
            }

            ClaudeMarkSpec spec = CombatDamageCalculator.GetClaudeMarkSpec(tier);
            int cost = _host.Lab != null ? _host.Lab.ScaleSkillTokenCost(spec.TokenCost) : spec.TokenCost;
            if (!_host.TokenPool.TrySpend(cost))
            {
                _host.NotifyLowToken();
                return false;
            }

            CancelPendingStrike();
            if (dist > 2.2f) _mover.ApplyAttackLunge(toTarget, dist - 1.8f);
            else _mover.ForceFaceDirection(toTarget);
            _host.LockMovementBriefly(0.16f);
            if (_animator != null) _animator.PlaySkill();

            int count = _host.Targets.FindAliveInRadius(primary.Position, 3.4f, _hitBuffer);
            var aliveMarkedIds = new List<int>(Mathf.Max(1, count));
            bool hitPrimary = false;
            for (int i = 0; i < count; i++)
            {
                ICombatTarget t = _hitBuffer[i];
                if (t == primary) hitPrimary = true;
                int d = CombatDamageCalculator.ComputeClaudeSkillDashDamage(spec.Tier, t.CurrentBreakKind);
                if (_host.Lab != null) d = _host.Lab.ScaleSkillDamage(d);
                _host.ApplyDamageToTarget(t, d, 14f, false, DamagePopKind.Skill);
                if (t.IsAlive) aliveMarkedIds.Add(t.EntityId);
            }

            if (!hitPrimary && primary.IsAlive)
            {
                int d = CombatDamageCalculator.ComputeClaudeSkillDashDamage(spec.Tier, primary.CurrentBreakKind);
                if (_host.Lab != null) d = _host.Lab.ScaleSkillDamage(d);
                _host.ApplyDamageToTarget(primary, d, 14f, false, DamagePopKind.Skill);
                if (primary.IsAlive) aliveMarkedIds.Add(primary.EntityId);
            }

            CombatVfxPrimitives.SpawnSlashArc(primary.Position + Vector3.up * 1.2f, _mover.transform.rotation, new Color(1.0f, 0.65f, 0.20f, 1f), 2.8f, 0.22f);

            // Never attach a fresh TargetMark onto defeated targets.
            if (aliveMarkedIds.Count == 0) return true;

            var mark = new ContextPayload(
                _host.AllocatePayloadId(), PayloadType.TargetMark, CharacterIds.Claude, "claude_sonnet",
                spec.Tier, spec.DurationSeconds, 0f, spec.InitialStacks,
                _host.Mods.MarkMaxStacks, aliveMarkedIds);
            _host.ContextManager.RegisterPayload(mark);
            Banner($"Claude 断点标记 [{spec.Tier}] (初始 {spec.InitialStacks}/{_host.Mods.MarkMaxStacks} 层)");
            return true;
        }

        private void TryApplyMarkStackOrFinisher(ICombatTarget target)
        {
            ContextPayload activeMark = _host.FindActiveTargetMark();
            if (activeMark == null) return;

            int stacksBefore = activeMark.RecordedHits;
            int gain = _host.Mods.MarkStacksPerHit;
            if (gain > 1) _host.RecordModTriggered(ContextIsles.Domain.Progression.PromptModIds.DoubleBreakpoint);
            if (activeMark.ApplyNormalHit(gain) != MarkHitOutcome.MeleeFinisherTriggered) return;

            int finDmg = CombatDamageCalculator.ComputeMarkMeleeFinisherDamage(stacksBefore, target.CurrentBreakKind);
            _host.ApplyDamageToTarget(target, finDmg, 20f, false, DamagePopKind.MeleeFinisher);
            CombatVfxPrimitives.SpawnExpandingRing(target.Position + Vector3.up, new Color(1.0f, 0.45f, 0.18f, 1f), 0.5f, 4.5f, 0.30f);
            _host.TriggerLocalHitstop(0.055f, target);
            Banner($"Claude 满层断点近战终结！({finDmg})");
        }

        private Vector3 FlatTo(Vector3 targetPos)
        {
            Vector3 v = targetPos - _mover.transform.position;
            v.y = 0f;
            return v;
        }

        private void Banner(string text)
        {
            if (_bus != null) _bus.PublishStatusBanner(text);
        }
    }
}
