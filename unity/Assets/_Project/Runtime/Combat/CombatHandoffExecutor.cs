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
    /// Executes the zero-deadlock R key Context Handoff (docs/01 §二): resolves the Domain HandoffResult, swaps the
    /// active character when required, and plays the Transformer outcome — Refactor Detonate (guaranteed teleport
    /// strike that can interrupt Gold Charge), Homing Barrage (tracking missiles), or Zone Collapse.
    /// </summary>
    public sealed class CombatHandoffExecutor
    {
        private readonly CombatEncounterController _host;
        private readonly CombatEventBus _bus;
        private readonly TimeScaleManager _timeScale;
        private readonly ThirdPersonMover _mover;
        private readonly PartyCharacterSwitcher _switcher;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly BossHallucinationController _boss;
        private readonly CombatOrbVisualTracker _orbs;
        private readonly CharacterLocomotionAnimator _animator;

        public CombatHandoffExecutor(
            CombatEncounterController host,
            CombatEventBus bus,
            TimeScaleManager timeScale,
            ThirdPersonMover mover,
            PartyCharacterSwitcher switcher,
            SimpleOrbitCameraRig cameraRig,
            BossHallucinationController boss,
            CombatOrbVisualTracker orbs,
            CharacterLocomotionAnimator animator)
        {
            _host = host;
            _bus = bus;
            _timeScale = timeScale;
            _mover = mover;
            _switcher = switcher;
            _cameraRig = cameraRig;
            _boss = boss;
            _orbs = orbs;
            _animator = animator;
        }

        public HandoffResult Execute()
        {
            if (_boss == null || _boss.IsDefeated || _mover == null) return HandoffResult.Failed();

            ContextPayload preview = _host.ContextManager.GetEligiblePayload();
            if (preview == null) return HandoffResult.Failed();

            EffortTier tier = preview.EffortTier;
            float maturity = preview.Maturity;
            HandoffResult result = _host.ContextManager.TryExecuteHandoff(
                _host.ActiveCharacterId, _host.PartnerCharacterId, _host.TokenPool, _boss.IsInGoldTelegraph);
            if (!result.Succeeded) return result;

            if (result.DidSwap && _switcher != null)
            {
                _switcher.SwitchToIndex(string.Equals(result.ExecutorId, CharacterIds.Claude, StringComparison.Ordinal) ? 1 : 0);
            }

            if (_animator != null) _animator.PlaySkill();

            int totalDamage = 0;
            switch (result.ActionType)
            {
                case HandoffActionType.RefactorDetonate:
                    totalDamage = ResolveRefactorDetonate(result, tier, maturity);
                    break;
                case HandoffActionType.HomingBarrage:
                    totalDamage = LaunchHomingBarrage(result, tier);
                    break;
                case HandoffActionType.ZoneCollapse:
                    totalDamage = CombatDamageCalculator.ComputeRefactorDetonateDamage(EffortTier.Medium, 0.8f, false, _boss.IsBroken);
                    _host.ApplyBossDamage(totalDamage, 25f, false, DamagePopKind.Skill);
                    CombatVfxPrimitives.SpawnExpandingRing(_boss.transform.position + Vector3.up * 0.2f, new Color(1.0f, 0.62f, 0.20f, 1f), 6.0f, 0.5f, 0.32f);
                    Banner($"领域坍缩爆发！({totalDamage})");
                    break;
            }

            if (_bus != null) _bus.PublishHandoffExecuted(result, totalDamage);
            return result;
        }

        private int ResolveRefactorDetonate(HandoffResult result, EffortTier tier, float maturity)
        {
            Vector3 burstPos = _orbs.Consume(result.ConsumedPayloadId, _boss.transform.position + Vector3.up);
            Vector3 toBoss = _boss.transform.position - _mover.transform.position;
            toBoss.y = 0f;
            if (toBoss.magnitude > 2.4f) _mover.ApplyAttackLunge(toBoss, Mathf.Min(3.0f, toBoss.magnitude - 2.0f));
            else _mover.ForceFaceDirection(toBoss);

            int damage = CombatDamageCalculator.ComputeRefactorDetonateDamage(tier, maturity, result.IsGolden, _boss.IsBroken);
            bool broke = _host.ApplyBossDamage(damage, result.IsGolden ? 45f : 32f, result.InterruptedBoss,
                result.IsGolden ? DamagePopKind.GoldenHandoff : DamagePopKind.Skill);

            Color ringCol = result.IsGolden ? new Color(1.0f, 0.84f, 0.18f, 1f) : new Color(1.0f, 0.50f, 0.20f, 1f);
            CombatVfxPrimitives.SpawnExpandingRing(burstPos, ringCol, 0.6f, 6.2f, 0.34f);
            if (_timeScale != null) _timeScale.TriggerHitstop(0.08f, broke ? 0.095f : (result.IsGolden ? 0.075f : 0.045f));
            if (_cameraRig != null) _cameraRig.TriggerShake(result.IsGolden ? 0.24f : 0.14f, 0.16f);

            if (result.IsGolden)
            {
                _host.RecordGoldenHandoff();
                Banner($"黄金接力 · 重构截断！+{result.TokenAwarded} Token ({damage})");
                _host.TryPublishDialogue(DialogueTrigger.GoldenHandoff);
            }
            else
            {
                Banner(result.InterruptedBoss ? $"接力截断打断金光！({damage})" : $"重构截断 ({damage})");
            }

            return damage;
        }

        private int LaunchHomingBarrage(HandoffResult result, EffortTier tier)
        {
            int perMissile = CombatDamageCalculator.ComputeHomingMissileDamage(tier, _boss.IsBroken);
            Vector3 launchOrigin = _mover.transform.position + Vector3.up * 1.4f;
            for (int i = 0; i < result.MissileCount; i++)
            {
                float sign = (i % 2 == 0 ? 1f : -1f) * (0.6f + 0.25f * i);
                CombatVfxPrimitives.SpawnHomingMissile(launchOrigin, _boss.transform, perMissile, sign,
                    (dmg, hitPos) => _host.ApplyBossDamage(dmg, 6f, false, DamagePopKind.Skill, hitPos));
            }

            Banner($"深度推演 · 升维追踪！发射 {result.MissileCount} 发蓝鲸导弹");
            return perMissile * result.MissileCount;
        }

        private void Banner(string text)
        {
            if (_bus != null) _bus.PublishStatusBanner(text);
        }
    }
}
