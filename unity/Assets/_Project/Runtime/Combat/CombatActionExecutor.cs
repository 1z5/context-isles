using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Executes concrete M1 player combat actions (3-hit normals, EffortTier E skills,
    /// zero-deadlock R handoffs, Q bursts, and natural orb detonations) on behalf of CombatEncounterController.
    /// </summary>
    public sealed class CombatActionExecutor
    {
        private readonly CombatEncounterController _host;
        private readonly CombatEventBus _bus;
        private readonly TimeScaleManager _timeScale;
        private readonly ThirdPersonMover _mover;
        private readonly PartyCharacterSwitcher _switcher;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly BossHallucinationController _boss;
        private readonly CombatOrbVisualTracker _orbs;

        public CombatActionExecutor(
            CombatEncounterController host,
            CombatEventBus bus,
            TimeScaleManager timeScale,
            ThirdPersonMover mover,
            PartyCharacterSwitcher switcher,
            SimpleOrbitCameraRig cameraRig,
            BossHallucinationController boss,
            CombatOrbVisualTracker orbs)
        {
            _host = host;
            _bus = bus;
            _timeScale = timeScale;
            _mover = mover;
            _switcher = switcher;
            _cameraRig = cameraRig;
            _boss = boss;
            _orbs = orbs;
        }

        public bool ExecuteNormalSwing(int comboStep, out float attackLockSeconds)
        {
            attackLockSeconds = 0f;
            if (_boss == null || _boss.IsDefeated) return false;

            string activeId = _host.ActiveCharacterId;
            bool isClaude = string.Equals(activeId, "claude", StringComparison.Ordinal);
            attackLockSeconds = isClaude ? (comboStep == 3 ? 0.30f : 0.20f) : (comboStep == 3 ? 0.36f : 0.26f);

            Vector3 toBoss = _boss.transform.position - _mover.transform.position;
            toBoss.y = 0f;
            float dist = toBoss.magnitude;
            if (dist > 0.1f)
            {
                _mover.SetAttackMovementPaused(true);
                _mover.ForceFaceDirection(toBoss);
                if (isClaude && dist > 2.2f && dist < 8.5f)
                {
                    _mover.ApplyAttackLunge(toBoss, Mathf.Min(1.6f, dist - 2.0f));
                }
            }

            Color fxColor = isClaude ? new Color(1.0f, 0.56f, 0.22f, 1f) : new Color(0.24f, 0.72f, 1.0f, 1f);
            CombatVfxPrimitives.SpawnSlashArc(
                _mover.transform.position + _mover.transform.forward * 1.15f + Vector3.up * 1.0f,
                _mover.transform.rotation,
                fxColor,
                comboStep == 3 ? 2.4f : 1.6f,
                0.16f);

            float reach = isClaude ? 4.4f : 12.5f;
            if (dist > reach) return false;

            _host.TokenPool.GainFromNormalSwing(comboStep);
            if (!isClaude) _host.IncrementDeepSeekChainFocus();

            int dmg = CombatDamageCalculator.ComputeNormalSwingDamage(activeId, comboStep, _boss.IsBroken);
            float toughness = CombatDamageCalculator.ComputeNormalSwingToughness(comboStep);
            _host.ApplyBossDamage(dmg, toughness, false, DamagePopKind.Normal);
            _host.TriggerLocalHitstop(comboStep == 3 ? 0.042f : 0.020f);

            if (isClaude)
            {
                ContextPayload activeMark = _host.FindActiveTargetMark();
                if (activeMark != null)
                {
                    int stacksBefore = activeMark.RecordedHits;
                    if (activeMark.ApplyNormalHit(1) == MarkHitOutcome.MeleeFinisherTriggered)
                    {
                        int finDmg = CombatDamageCalculator.ComputeMarkMeleeFinisherDamage(stacksBefore, _boss.IsBroken);
                        _host.ApplyBossDamage(finDmg, 20f, false, DamagePopKind.MeleeFinisher);
                        CombatVfxPrimitives.SpawnExpandingRing(_boss.transform.position + Vector3.up, new Color(1.0f, 0.45f, 0.18f, 1f), 0.5f, 4.5f, 0.30f);
                        _host.TriggerLocalHitstop(0.055f);
                        _bus?.PublishStatusBanner($"Claude 满层断点近战终结！({finDmg})");
                    }
                }
            }

            return true;
        }

        public bool ExecuteSkillE(EffortTier tier)
        {
            if (_boss == null || _boss.IsDefeated) return false;
            bool isClaude = string.Equals(_host.ActiveCharacterId, "claude", StringComparison.Ordinal);

            if (!isClaude)
            {
                EffortSpec spec = CombatBalanceDefaults.GetDeepSeekSpec(tier == EffortTier.Max ? EffortTier.High : tier);
                if (!_host.TokenPool.TrySpend(spec.TokenCost))
                {
                    _host.NotifyLowToken();
                    return false;
                }

                int id = _host.AllocatePayloadId();
                var orb = new ContextPayload(id, PayloadType.ChargeOrb, "deepseek", "deepseek_r1",
                    spec.Tier, spec.PostReleaseDetonationSeconds, spec.InitialMaturity,
                    targetEntityIds: new[] { BossHallucinationController.BossEntityId });
                _host.ContextManager.RegisterPayload(orb);

                Vector3 orbPos = Vector3.Lerp(_mover.transform.position, _boss.transform.position, 0.65f) + Vector3.up * 1.15f;
                _orbs.Spawn(orb, orbPos);
                _mover.ForceFaceDirection(_boss.transform.position - _mover.transform.position);
                _bus?.PublishStatusBanner($"DeepSeek 释放 [{spec.Tier}] 蓄力核 (-{spec.TokenCost} Token)");
                return true;
            }

            ClaudeMarkSpec markSpec = CombatDamageCalculator.GetClaudeMarkSpec(tier);
            if (!_host.TokenPool.TrySpend(markSpec.TokenCost))
            {
                _host.NotifyLowToken();
                return false;
            }

            Vector3 toBoss = _boss.transform.position - _mover.transform.position;
            toBoss.y = 0f;
            if (toBoss.magnitude > 2.2f) _mover.ApplyAttackLunge(toBoss, Mathf.Min(5.0f, toBoss.magnitude - 1.8f));

            int dashDmg = CombatDamageCalculator.ComputeClaudeSkillDashDamage(markSpec.Tier, _boss.IsBroken);
            _host.ApplyBossDamage(dashDmg, 14f, false, DamagePopKind.Skill);
            CombatVfxPrimitives.SpawnSlashArc(_boss.transform.position + Vector3.up * 1.2f, _mover.transform.rotation, new Color(1.0f, 0.65f, 0.20f, 1f), 2.8f, 0.22f);

            int markId = _host.AllocatePayloadId();
            var mark = new ContextPayload(markId, PayloadType.TargetMark, "claude", "claude_sonnet",
                markSpec.Tier, markSpec.DurationSeconds, 0f, markSpec.InitialStacks,
                CombatBalanceDefaults.DefaultMarkMaxStacks, new[] { BossHallucinationController.BossEntityId });
            _host.ContextManager.RegisterPayload(mark);
            _bus?.PublishStatusBanner($"Claude 断点标记 [{markSpec.Tier}] (初始 {markSpec.InitialStacks} 层)");
            return true;
        }

        public HandoffResult ExecuteHandoffR()
        {
            if (_boss == null || _boss.IsDefeated) return HandoffResult.Failed();

            ContextPayload preview = _host.ContextManager.GetEligiblePayload();
            if (preview == null) return HandoffResult.Failed();

            EffortTier tier = preview.EffortTier;
            float maturity = preview.Maturity;
            HandoffResult result = _host.ContextManager.TryExecuteHandoff(
                _host.ActiveCharacterId, _host.PartnerCharacterId, _host.TokenPool, _boss.IsInGoldTelegraph);

            if (!result.Succeeded) return result;

            if (result.DidSwap && _switcher != null)
            {
                int targetIndex = string.Equals(result.ExecutorId, "claude", StringComparison.Ordinal) ? 1 : 0;
                _switcher.SwitchToIndex(targetIndex);
            }

            int totalDamage = 0;
            if (result.ActionType == HandoffActionType.RefactorDetonate)
            {
                Vector3 burstPos = _orbs.Consume(result.ConsumedPayloadId, _boss.transform.position + Vector3.up);
                Vector3 toBoss = _boss.transform.position - _mover.transform.position;
                toBoss.y = 0f;
                if (toBoss.magnitude > 2.4f) _mover.ApplyAttackLunge(toBoss, Mathf.Min(3.0f, toBoss.magnitude - 2.0f));
                else _mover.ForceFaceDirection(toBoss);

                totalDamage = CombatDamageCalculator.ComputeRefactorDetonateDamage(tier, maturity, result.IsGolden, _boss.IsBroken);
                bool broke = _host.ApplyBossDamage(totalDamage, result.IsGolden ? 45f : 32f, result.InterruptedBoss,
                    result.IsGolden ? DamagePopKind.GoldenHandoff : DamagePopKind.Skill);

                Color ringCol = result.IsGolden ? new Color(1.0f, 0.84f, 0.18f, 1f) : new Color(1.0f, 0.50f, 0.20f, 1f);
                CombatVfxPrimitives.SpawnExpandingRing(burstPos, ringCol, 0.6f, 6.2f, 0.34f);
                _timeScale?.TriggerHitstop(0.08f, broke ? 0.095f : (result.IsGolden ? 0.075f : 0.045f));
                _cameraRig?.TriggerShake(result.IsGolden ? 0.24f : 0.14f, 0.16f);

                if (result.IsGolden)
                {
                    _host.RecordGoldenHandoff();
                    _bus?.PublishStatusBanner($"黄金接力 · 重构截断！+{result.TokenAwarded} Token ({totalDamage})");
                    _host.TryPublishDialogue(DialogueTrigger.GoldenHandoff);
                }
                else
                {
                    _bus?.PublishStatusBanner(result.InterruptedBoss ? $"接力截断打断金光！({totalDamage})" : $"重构截断 ({totalDamage})");
                }
            }
            else if (result.ActionType == HandoffActionType.HomingBarrage)
            {
                int perMissile = CombatDamageCalculator.ComputeHomingMissileDamage(tier, _boss.IsBroken);
                totalDamage = perMissile * result.MissileCount;
                Vector3 launchOrigin = _mover.transform.position + Vector3.up * 1.4f;
                for (int i = 0; i < result.MissileCount; i++)
                {
                    float sign = (i % 2 == 0 ? 1f : -1f) * (0.6f + 0.25f * i);
                    CombatVfxPrimitives.SpawnHomingMissile(launchOrigin, _boss.transform, perMissile, sign,
                        (dmg, hitPos) => _host.ApplyBossDamage(dmg, 6f, false, DamagePopKind.Skill, hitPos));
                }

                _bus?.PublishStatusBanner($"深度推演 · 升维追踪！发射 {result.MissileCount} 发蓝鲸导弹");
            }
            else if (result.ActionType == HandoffActionType.ZoneCollapse)
            {
                totalDamage = CombatDamageCalculator.ComputeRefactorDetonateDamage(EffortTier.Medium, 0.8f, false, _boss.IsBroken);
                _host.ApplyBossDamage(totalDamage, 25f, false, DamagePopKind.Skill);
                CombatVfxPrimitives.SpawnExpandingRing(_boss.transform.position + Vector3.up * 0.2f, new Color(1.0f, 0.62f, 0.20f, 1f), 6.0f, 0.5f, 0.32f);
                _bus?.PublishStatusBanner($"领域坍缩爆发！({totalDamage})");
            }

            _bus?.PublishHandoffExecuted(result, totalDamage);
            return result;
        }

        public bool ExecuteBurstQ()
        {
            if (_boss == null || _boss.IsDefeated) return false;
            if (!_host.TokenPool.TrySpend(CombatBalanceDefaults.BurstQTokenCost))
            {
                _host.NotifyLowToken();
                return false;
            }

            bool isClaude = string.Equals(_host.ActiveCharacterId, "claude", StringComparison.Ordinal);
            int dmg = CombatDamageCalculator.ComputeBurstQDamage(_host.ActiveCharacterId, _boss.IsBroken);
            _host.ApplyBossDamage(dmg, 35f, false, DamagePopKind.BurstQ);

            Color burstColor = isClaude ? new Color(1.0f, 0.68f, 0.18f, 1f) : new Color(0.18f, 0.66f, 1.0f, 1f);
            CombatVfxPrimitives.SpawnExpandingRing(_boss.transform.position + Vector3.up * 0.4f, burstColor, 0.8f, 9.5f, 0.48f);
            _timeScale?.TriggerHitstop(0.08f, 0.085f);
            _cameraRig?.TriggerShake(0.30f, 0.22f);

            if (!isClaude)
            {
                var zone = new ContextPayload(_host.AllocatePayloadId(), PayloadType.FieldZone, "deepseek", "deepseek_r1", EffortTier.Medium, 7.0f,
                    targetEntityIds: new[] { BossHallucinationController.BossEntityId });
                _host.ContextManager.RegisterPayload(zone);
            }

            _bus?.PublishStatusBanner(isClaude ? $"Q · 架构重构绝刃！({dmg})" : $"Q · 开源洪流！({dmg})");
            return true;
        }

        public void HandleNaturalOrbDetonation(ContextPayload payload)
        {
            Vector3 pos = _orbs.Consume(payload.Id, _boss != null ? _boss.transform.position + Vector3.up : Vector3.zero);
            int dmg = CombatDamageCalculator.ComputeNaturalOrbDetonationDamage(
                payload.EffortTier, _host.ConsumeDeepSeekChainFocus(), _boss != null && _boss.IsBroken);
            if (_boss != null && !_boss.IsDefeated)
            {
                _host.ApplyBossDamage(dmg, 24f, false, DamagePopKind.NaturalDetonation, pos);
            }

            CombatVfxPrimitives.SpawnExpandingRing(pos, new Color(0.18f, 0.62f, 1.0f, 1f), 0.8f, 7.2f, 0.42f);
            _cameraRig?.TriggerShake(0.22f, 0.16f);
            _bus?.PublishStatusBanner($"蓝鲸满蓄力自然核爆！({dmg})");
        }
    }
}
