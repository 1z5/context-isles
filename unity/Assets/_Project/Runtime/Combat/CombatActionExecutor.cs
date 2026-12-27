using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Executes concrete M1 player combat actions (strike-frame-synced 3-hit normals, EffortTier E skills, Q bursts,
    /// natural orb detonations) on behalf of <see cref="CombatEncounterController"/>; R handoffs live in
    /// <see cref="CombatHandoffExecutor"/>.
    /// Range rules: Claude normals evaluate reach at the impact frame (post-lunge); Claude E/Q require the Boss within
    /// lunge range; natural orb detonation only hits inside its blast radius; R "Refactor Detonate" teleports to Boss.
    /// </summary>
    public sealed class CombatActionExecutor
    {
        public const float ClaudeNormalReach = 4.4f;
        public const float ClaudeMaxLunge = 1.6f;
        public const float DeepSeekNormalReach = 12.5f;
        public const float ClaudeSkillMaxRange = 8.0f;
        public const float ClaudeBurstMaxRange = 9.0f;
        public const float OrbBlastRadius = 4.0f;
        public const float BossBodyRadius = 1.0f;

        // Aligned with MixamoCombatLayerBuilder strike latency (0.11s / 0.14s melee, 0.12s cast) so damage,
        // slash VFX, post-lunge reach, and local Animator.speed=0 hitstop all land on the true impact pose.
        public const float ClaudeStrike12Delay = 0.11f;
        public const float ClaudeStrike3Delay = 0.14f;
        public const float DeepSeekStrikeDelay = 0.12f;

        private readonly CombatEncounterController _host;
        private readonly CombatEventBus _bus;
        private readonly TimeScaleManager _timeScale;
        private readonly ThirdPersonMover _mover;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly BossHallucinationController _boss;
        private readonly CombatOrbVisualTracker _orbs;
        private readonly CharacterLocomotionAnimator _animator;

        private bool _hasPendingStrike;
        private string _pendingStrikeCharacterId;
        private int _pendingStrikeComboStep;
        private float _pendingStrikeRemaining;

        public CombatActionExecutor(
            CombatEncounterController host,
            CombatEventBus bus,
            TimeScaleManager timeScale,
            ThirdPersonMover mover,
            SimpleOrbitCameraRig cameraRig,
            BossHallucinationController boss,
            CombatOrbVisualTracker orbs,
            CharacterLocomotionAnimator animator)
        {
            _host = host;
            _bus = bus;
            _timeScale = timeScale;
            _mover = mover;
            _cameraRig = cameraRig;
            _boss = boss;
            _orbs = orbs;
            _animator = animator;
        }

        public bool HasPendingNormalStrike => _hasPendingStrike;
        public bool LastNormalStrikeHit { get; private set; }

        private bool BossAlive => _boss != null && !_boss.IsDefeated;
        private bool ActiveIsClaude => string.Equals(_host.ActiveCharacterId, CharacterIds.Claude, StringComparison.Ordinal);

        public void CancelPendingStrike() => _hasPendingStrike = false;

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
            if (!BossAlive || _mover == null) return false;

            bool isClaude = ActiveIsClaude;
            float strikeDelay = isClaude
                ? (comboStep == 3 ? ClaudeStrike3Delay : ClaudeStrike12Delay)
                : DeepSeekStrikeDelay;
            // Movement unlocks shortly after the impact frame so WASD genuinely cancels the animation tail;
            // Claude's faster 3-hit cadence (0.68s vs DeepSeek 0.94s) yields ~38% higher Token/s (docs/01 §六.2).
            movementLockSeconds = isClaude ? (comboStep == 3 ? 0.18f : 0.15f) : (comboStep == 3 ? 0.18f : 0.16f);
            attackLockSeconds = isClaude ? (comboStep == 3 ? 0.28f : 0.20f) : (comboStep == 3 ? 0.38f : 0.28f);

            Vector3 toBoss = FlatToBoss();
            float dist = toBoss.magnitude;
            if (dist > 0.1f)
            {
                _mover.SetAttackMovementPaused(true);
                _mover.ForceFaceDirection(toBoss);
                if (isClaude && dist > 2.2f && dist <= ClaudeNormalReach + ClaudeMaxLunge)
                {
                    _mover.ApplyAttackLunge(toBoss, Mathf.Min(ClaudeMaxLunge, dist - 2.0f));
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
            if (!BossAlive || _mover == null) return;

            bool isClaude = string.Equals(characterId, CharacterIds.Claude, StringComparison.Ordinal);
            Color fxColor = isClaude ? new Color(1.0f, 0.56f, 0.22f, 1f) : new Color(0.24f, 0.72f, 1.0f, 1f);
            CombatVfxPrimitives.SpawnSlashArc(
                _mover.transform.position + _mover.transform.forward * 1.15f + Vector3.up * 1.0f,
                _mover.transform.rotation, fxColor, comboStep == 3 ? 2.4f : 1.6f, 0.16f);

            float dist = FlatToBoss().magnitude;
            if (dist > (isClaude ? ClaudeNormalReach : DeepSeekNormalReach)) return;

            LastNormalStrikeHit = true;
            _host.TokenPool.GainFromNormalSwing(comboStep);
            if (!isClaude) _host.IncrementDeepSeekChainFocus();

            int dmg = CombatDamageCalculator.ComputeNormalSwingDamage(characterId, comboStep, _boss.CurrentBreakKind);
            _host.ApplyBossDamage(dmg, CombatDamageCalculator.ComputeNormalSwingToughness(comboStep), false, DamagePopKind.Normal);
            _host.TriggerLocalHitstop(comboStep == 3 ? 0.042f : 0.020f);

            if (isClaude) TryApplyMarkStackOrFinisher();
        }

        public bool ExecuteSkillE(EffortTier tier)
        {
            if (!BossAlive || _mover == null) return false;
            return ActiveIsClaude ? CastClaudeMark(tier) : CastDeepSeekOrb(tier);
        }

        public bool ExecuteBurstQ()
        {
            if (!BossAlive || _mover == null) return false;

            bool isClaude = ActiveIsClaude;
            Vector3 toBoss = FlatToBoss();
            if (isClaude && toBoss.magnitude > ClaudeBurstMaxRange)
            {
                Banner($"目标超出 Claude 绝刃距离（{ClaudeBurstMaxRange:F0}m），靠近后再按 Q");
                return false;
            }

            if (!_host.TokenPool.TrySpend(CombatBalanceDefaults.BurstQTokenCost))
            {
                _host.NotifyLowToken();
                return false;
            }

            CancelPendingStrike();
            if (isClaude && toBoss.magnitude > 2.2f) _mover.ApplyAttackLunge(toBoss, toBoss.magnitude - 1.8f);
            else _mover.ForceFaceDirection(toBoss);
            _host.LockMovementBriefly(0.20f);
            if (_animator != null) _animator.PlaySkill();

            int dmg = CombatDamageCalculator.ComputeBurstQDamage(_host.ActiveCharacterId, _boss.CurrentBreakKind);
            _host.ApplyBossDamage(dmg, 35f, false, DamagePopKind.BurstQ);

            Color burstColor = isClaude ? new Color(1.0f, 0.68f, 0.18f, 1f) : new Color(0.18f, 0.66f, 1.0f, 1f);
            CombatVfxPrimitives.SpawnExpandingRing(_boss.transform.position + Vector3.up * 0.4f, burstColor, 0.8f, 9.5f, 0.48f);
            if (_timeScale != null) _timeScale.TriggerHitstop(0.08f, 0.085f);
            if (_cameraRig != null) _cameraRig.TriggerShake(0.30f, 0.22f);

            // Both Q secondary payloads (DeepSeek FIELD_ZONE slow/DoT and Claude AoE TARGET_MARK) are deferred to M2
            // mob packs so Q bursts never silently steal handoff eligibility from an active single-target ChargeOrb.
            Banner(isClaude ? $"Q · 架构重构绝刃！({dmg})" : $"Q · 开源洪流！({dmg})");
            return true;
        }

        public void HandleNaturalOrbDetonation(ContextPayload payload)
        {
            Vector3 fallback = _boss != null ? _boss.transform.position + Vector3.up : Vector3.zero;
            Vector3 pos = _orbs.Consume(payload.Id, fallback);
            int focusStacks = _host.ConsumeDeepSeekChainFocus();

            CombatVfxPrimitives.SpawnExpandingRing(pos, new Color(0.18f, 0.62f, 1.0f, 1f), 0.8f, OrbBlastRadius * 2f, 0.42f);
            if (_cameraRig != null) _cameraRig.TriggerShake(0.22f, 0.16f);

            if (!BossAlive) return;
            if (FlatDistance(pos, _boss.transform.position) > OrbBlastRadius + BossBodyRadius)
            {
                Banner("水核自然爆炸落空——Boss 已离开爆炸范围（可改用 R 截断）");
                return;
            }

            int dmg = CombatDamageCalculator.ComputeNaturalOrbDetonationDamage(payload.EffortTier, focusStacks, _boss.CurrentBreakKind);
            _host.ApplyBossDamage(dmg, 24f, false, DamagePopKind.NaturalDetonation, pos);
            Banner($"蓝鲸满蓄力自然核爆！({dmg})");
        }

        private bool CastDeepSeekOrb(EffortTier tier)
        {
            EffortSpec spec = CombatBalanceDefaults.GetDeepSeekSpec(tier == EffortTier.Max ? EffortTier.High : tier);
            if (!_host.TokenPool.TrySpend(spec.TokenCost))
            {
                _host.NotifyLowToken();
                return false;
            }

            CancelPendingStrike();
            var orb = new ContextPayload(_host.AllocatePayloadId(), PayloadType.ChargeOrb, CharacterIds.DeepSeek, "deepseek_r1",
                spec.Tier, spec.PostReleaseDetonationSeconds, spec.InitialMaturity,
                targetEntityIds: new[] { BossHallucinationController.BossEntityId });
            _host.ContextManager.RegisterPayload(orb);

            Vector3 orbPos = Vector3.Lerp(_mover.transform.position, _boss.transform.position, 0.65f) + Vector3.up * 1.15f;
            _orbs.Spawn(orb, orbPos);
            _mover.ForceFaceDirection(_boss.transform.position - _mover.transform.position);
            _host.LockMovementBriefly(0.18f);
            if (_animator != null) _animator.PlaySkill();
            Banner($"DeepSeek 释放 [{spec.Tier}] 蓄力核 (-{spec.TokenCost} Token)");
            return true;
        }

        private bool CastClaudeMark(EffortTier tier)
        {
            Vector3 toBoss = FlatToBoss();
            float dist = toBoss.magnitude;
            if (dist > ClaudeSkillMaxRange)
            {
                Banner($"目标超出 Claude 突进距离（{ClaudeSkillMaxRange:F0}m），靠近后再按 E");
                return false;
            }

            ClaudeMarkSpec spec = CombatDamageCalculator.GetClaudeMarkSpec(tier);
            if (!_host.TokenPool.TrySpend(spec.TokenCost))
            {
                _host.NotifyLowToken();
                return false;
            }

            CancelPendingStrike();
            if (dist > 2.2f) _mover.ApplyAttackLunge(toBoss, dist - 1.8f);
            else _mover.ForceFaceDirection(toBoss);
            _host.LockMovementBriefly(0.16f);
            if (_animator != null) _animator.PlaySkill();

            int dashDmg = CombatDamageCalculator.ComputeClaudeSkillDashDamage(spec.Tier, _boss.CurrentBreakKind);
            _host.ApplyBossDamage(dashDmg, 14f, false, DamagePopKind.Skill);
            CombatVfxPrimitives.SpawnSlashArc(_boss.transform.position + Vector3.up * 1.2f, _mover.transform.rotation, new Color(1.0f, 0.65f, 0.20f, 1f), 2.8f, 0.22f);

            // Never attach a fresh TargetMark onto a Boss defeated by the dash strike itself.
            if (!BossAlive) return true;

            var mark = new ContextPayload(_host.AllocatePayloadId(), PayloadType.TargetMark, CharacterIds.Claude, "claude_sonnet",
                spec.Tier, spec.DurationSeconds, 0f, spec.InitialStacks,
                CombatBalanceDefaults.DefaultMarkMaxStacks, new[] { BossHallucinationController.BossEntityId });
            _host.ContextManager.RegisterPayload(mark);
            Banner($"Claude 断点标记 [{spec.Tier}] (初始 {spec.InitialStacks} 层)");
            return true;
        }

        private void TryApplyMarkStackOrFinisher()
        {
            ContextPayload activeMark = _host.FindActiveTargetMark();
            if (activeMark == null) return;

            int stacksBefore = activeMark.RecordedHits;
            if (activeMark.ApplyNormalHit(1) != MarkHitOutcome.MeleeFinisherTriggered) return;

            int finDmg = CombatDamageCalculator.ComputeMarkMeleeFinisherDamage(stacksBefore, _boss.CurrentBreakKind);
            _host.ApplyBossDamage(finDmg, 20f, false, DamagePopKind.MeleeFinisher);
            CombatVfxPrimitives.SpawnExpandingRing(_boss.transform.position + Vector3.up, new Color(1.0f, 0.45f, 0.18f, 1f), 0.5f, 4.5f, 0.30f);
            _host.TriggerLocalHitstop(0.055f);
            Banner($"Claude 满层断点近战终结！({finDmg})");
        }

        private Vector3 FlatToBoss()
        {
            Vector3 v = _boss.transform.position - _mover.transform.position;
            v.y = 0f;
            return v;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void Banner(string text)
        {
            if (_bus != null) _bus.PublishStatusBanner(text);
        }
    }
}
