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

        private const float ClaudeCrescentLeadSeconds = 0.052f;
        private const float ClaudeMidRangeSurfaceThreshold = 2.05f;

        private readonly CombatEncounterController _host;
        private readonly CombatEventBus _bus;
        private readonly TimeScaleManager _timeScale;
        private readonly ThirdPersonMover _mover;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly CombatOrbVisualTracker _orbs;
        private readonly CharacterLocomotionAnimator _animator;
        private readonly CharacterWeaponRig _weaponRig;
        private readonly List<ICombatTarget> _hitBuffer = new List<ICombatTarget>(16);

        private bool _hasPendingStrike;
        private string _pendingStrikeCharacterId;
        private int _pendingStrikeComboStep;
        private float _pendingStrikeRemaining;
        private float _pendingLungeDistance;
        private Vector3 _pendingLungeStartPos;
        private Vector3 _pendingLungeDir;
        private bool _pendingCrescentLaunched;
        private float _pendingCrescentFlightDuration;
        private FlyingSwordCrescent _activeCrescent;
        private ICombatTarget _pendingStrikeTarget;
        private bool _notifiedHardenedShell;

        public CombatActionExecutor(
            CombatEncounterController host,
            CombatEventBus bus,
            TimeScaleManager timeScale,
            ThirdPersonMover mover,
            SimpleOrbitCameraRig cameraRig,
            CombatOrbVisualTracker orbs,
            CharacterLocomotionAnimator animator,
            CharacterWeaponRig weaponRig = null)
        {
            _host = host;
            _bus = bus;
            _timeScale = timeScale;
            _mover = mover;
            _cameraRig = cameraRig;
            _orbs = orbs;
            _animator = animator;
            _weaponRig = weaponRig;
        }

        public bool HasPendingNormalStrike => _hasPendingStrike;
        public bool LastNormalStrikeHit { get; private set; }

        private bool ActiveIsClaude => string.Equals(_host.ActiveCharacterId, CharacterIds.Claude, StringComparison.Ordinal);

        public void CancelPendingStrike()
        {
            _hasPendingStrike = false;
            _pendingStrikeTarget = null;
            _pendingCrescentLaunched = false;
            _pendingCrescentFlightDuration = 0f;
            CancelActiveCrescent();
            if (_mover != null) _mover.CancelAttackLunge();
            if (_weaponRig != null) _weaponRig.CancelActiveEffects();
        }
        public void ResetEncounterHints() => _notifiedHardenedShell = false;

        public void Tick(float scaledDt)
        {
            if (!_hasPendingStrike || scaledDt <= 0f) return;

            _pendingStrikeRemaining -= scaledDt;
            if (_pendingStrikeRemaining > 0f)
            {
                UpdateClaudeFlyingCrescentPreImpact();
                return;
            }

            _hasPendingStrike = false;
            ResolvePendingNormalStrike(_pendingStrikeCharacterId, _pendingStrikeComboStep);
        }

        public bool ExecuteNormalSwing(int comboStep, out float attackLockSeconds, out float movementLockSeconds)
        {
            attackLockSeconds = 0f;
            movementLockSeconds = 0f;
            ICombatTarget target = _host.GetPrimaryTarget();
            if (target == null || !target.IsAlive || _mover == null) return false;

            CancelActiveCrescent();

            bool isClaude = ActiveIsClaude;
            float strikeDelay = isClaude
                ? (comboStep == 3 ? ClaudeStrike3Delay : ClaudeStrike12Delay)
                : DeepSeekStrikeDelay;
            movementLockSeconds = isClaude ? (comboStep == 3 ? 0.18f : 0.15f) : (comboStep == 3 ? 0.18f : 0.16f);
            attackLockSeconds = isClaude ? (comboStep == 3 ? 0.28f : 0.20f) : (comboStep == 3 ? 0.38f : 0.28f);

            float lungeDist = 0f;
            Vector3 lungeDir = Vector3.zero;
            Vector3 toTarget = FlatTo(target.Position);
            float dist = toTarget.magnitude;
            if (dist > 0.1f)
            {
                _mover.SetAttackMovementPaused(true);
                _mover.ForceFaceDirection(toTarget);
                if (isClaude && dist > 2.2f && dist <= ClaudeNormalReach + ClaudeMaxLunge)
                {
                    lungeDist = Mathf.Min(ClaudeMaxLunge, dist - 2.0f);
                    lungeDir = toTarget / dist;
                    _mover.ApplyAttackLunge(toTarget, lungeDist, strikeDelay * 0.85f);
                }
            }

            if (_animator != null) _animator.PlayAttack(comboStep);
            if (isClaude)
            {
                if (_weaponRig != null) _weaponRig.BeginMeleeSwingTrail(comboStep, strikeDelay + (comboStep == 3 ? 0.18f : 0.12f));
                if (_bus != null) _bus.PublishStrikeAudio(comboStep == 3 ? CombatStrikeAudioKind.MeleeWhooshHeavy : CombatStrikeAudioKind.MeleeWhooshLight);
            }
            else
            {
                if (_weaponRig != null) _weaponRig.PlayCastGather(comboStep, strikeDelay);
                if (_bus != null) _bus.PublishStrikeAudio(CombatStrikeAudioKind.WaterCastWhoosh);
            }

            _hasPendingStrike = true;
            _pendingStrikeCharacterId = _host.ActiveCharacterId;
            _pendingStrikeComboStep = comboStep;
            _pendingStrikeRemaining = strikeDelay;
            _pendingLungeDistance = lungeDist;
            _pendingLungeStartPos = _mover.transform.position;
            _pendingLungeDir = lungeDir;
            _pendingCrescentLaunched = false;
            _pendingCrescentFlightDuration = 0f;
            _pendingStrikeTarget = target;
            LastNormalStrikeHit = false;
            return true;
        }

        private void UpdateClaudeFlyingCrescentPreImpact()
        {
            if (_mover == null || !string.Equals(_pendingStrikeCharacterId, CharacterIds.Claude, StringComparison.Ordinal))
            {
                return;
            }

            ICombatTarget target = _pendingStrikeTarget;
            bool targetValid = target != null && target.IsAlive && target.IsCombatEligible;
            float remainingLunge = 0f;
            if (_pendingLungeDistance > 0.001f && _pendingLungeDir.sqrMagnitude > 0.01f)
            {
                // Derive remaining lunge from actual mover displacement so checks are invariant to Update() order.
                Vector3 movedFlat = _mover.transform.position - _pendingLungeStartPos;
                movedFlat.y = 0f;
                float appliedLunge = Mathf.Clamp(Vector3.Dot(movedFlat, _pendingLungeDir), 0f, _pendingLungeDistance);
                remainingLunge = Mathf.Max(0f, _pendingLungeDistance - appliedLunge);
            }

            float currentFlatDist = targetValid ? FlatTo(target.Position).magnitude : float.PositiveInfinity;
            float expectedDistAtImpact = Mathf.Max(0f, currentFlatDist - remainingLunge);
            float expectedSurfaceDist = targetValid
                ? Mathf.Max(0f, expectedDistAtImpact - target.BodyRadius)
                : float.PositiveInfinity;

            if (_activeCrescent != null)
            {
                if (!targetValid || expectedDistAtImpact > ClaudeNormalReach + 0.20f)
                {
                    CancelActiveCrescent();
                    return;
                }

                float progress = _pendingCrescentFlightDuration > 0.001f
                    ? Mathf.Clamp01(1f - (_pendingStrikeRemaining / _pendingCrescentFlightDuration))
                    : 1f;
                Vector3 updatedImpact = ComputeSurfaceImpactPoint(_activeCrescent.LaunchOrigin, target);
                _activeCrescent.UpdateFlight(progress, updatedImpact);
                return;
            }

            if (_pendingCrescentLaunched || _pendingStrikeRemaining > ClaudeCrescentLeadSeconds) return;
            _pendingCrescentLaunched = true;

            if (!targetValid
                || expectedDistAtImpact > ClaudeNormalReach + 0.05f
                || expectedSurfaceDist <= ClaudeMidRangeSurfaceThreshold)
            {
                return;
            }

            Vector3 launchOrigin = _weaponRig != null
                ? _weaponRig.GetBladeTipWorld()
                : (_mover.transform.position + _mover.transform.forward * 1.0f + Vector3.up * 1.15f);
            Vector3 impactPoint = ComputeSurfaceImpactPoint(launchOrigin, target);
            _pendingCrescentFlightDuration = Mathf.Max(0.016f, _pendingStrikeRemaining);
            _activeCrescent = CombatStrikeVfx.SpawnClaudeFlyingCrescent(launchOrigin, impactPoint, _pendingStrikeComboStep);
        }

        private void CancelActiveCrescent()
        {
            if (_activeCrescent != null)
            {
                _activeCrescent.CancelImmediate();
                _activeCrescent = null;
            }
        }

        private void ResolvePendingNormalStrike(string characterId, int comboStep)
        {
            ICombatTarget lockedTarget = _pendingStrikeTarget;
            _pendingStrikeTarget = null;
            FlyingSwordCrescent activeCrescent = _activeCrescent;
            _activeCrescent = null;
            _pendingCrescentLaunched = false;
            _pendingCrescentFlightDuration = 0f;

            if (_mover == null)
            {
                if (activeCrescent != null) activeCrescent.CancelImmediate();
                return;
            }

            ICombatTarget primary = (lockedTarget != null && lockedTarget.IsAlive && lockedTarget.IsCombatEligible)
                ? lockedTarget
                : _host.GetPrimaryTarget();

            bool isClaude = string.Equals(characterId, CharacterIds.Claude, StringComparison.Ordinal);
            float reach = isClaude ? ClaudeNormalReach : DeepSeekNormalReach;
            Vector3 origin = _weaponRig != null
                ? _weaponRig.GetWeaponOriginWorld(isClaude, comboStep)
                : (_mover.transform.position + _mover.transform.forward * 0.6f + Vector3.up * 1.15f);

            if (primary == null || !primary.IsAlive || FlatTo(primary.Position).magnitude > reach)
            {
                // Clean whiff: cancel any in-flight crescent immediately; subtle air streak or palm mist ONLY.
                if (activeCrescent != null) activeCrescent.CancelImmediate();
                if (isClaude) CombatStrikeVfx.SpawnMeleeWhiffSlash(origin, _mover.transform.rotation, comboStep);
                else CombatStrikeVfx.SpawnHydroWhiffMist(origin, _mover.transform.forward, comboStep);
                return;
            }

            LastNormalStrikeHit = true;
            Vector3 impactPoint = ComputeSurfaceImpactPoint(origin, primary);
            if (isClaude)
            {
                float surfaceDist = Mathf.Max(0f, FlatTo(primary.Position).magnitude - primary.BodyRadius);
                bool extendedWave = surfaceDist > ClaudeMidRangeSurfaceThreshold;
                bool hasCrescentImpact = activeCrescent != null;
                if (activeCrescent != null) activeCrescent.CompleteImpact(impactPoint);
                CombatStrikeVfx.SpawnMeleeHitContactVfx(
                    origin, impactPoint, _mover.transform.forward, comboStep, extendedWave, hasCrescentImpact);
                if (_bus != null)
                {
                    _bus.PublishStrikeAudio(comboStep == 3
                        ? CombatStrikeAudioKind.MeleeHitHeavy
                        : (comboStep == 2 ? CombatStrikeAudioKind.MeleeHitMedium : CombatStrikeAudioKind.MeleeHitLight));
                }
            }
            else
            {
                CombatStrikeVfx.SpawnHydroStreamStrike(origin, impactPoint, comboStep);
                if (_bus != null) _bus.PublishStrikeAudio(comboStep == 3 ? CombatStrikeAudioKind.WaterHitHeavy : CombatStrikeAudioKind.WaterHitLight);
            }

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
                    Banner("Boss 过载外壳减伤：金光蓄力时用水核接力打断");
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
                    if (!isClaude) CombatStrikeVfx.SpawnHydroSplash(extra.Position + Vector3.up * extra.AimHeight, Vector3.up, 5, 0.85f);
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

            if (_bus != null) _bus.PublishSkillCastSucceeded(isClaude ? "claude_q" : "deepseek_q");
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

            if (_bus != null) _bus.PublishSkillCastSucceeded("deepseek_e");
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

            if (_bus != null) _bus.PublishSkillCastSucceeded("claude_e");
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
            if (_weaponRig != null) _weaponRig.BeginMeleeSwingTrail(3, 0.24f, isGolden: false);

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

        private static Vector3 ComputeSurfaceImpactPoint(Vector3 origin, ICombatTarget target)
        {
            Vector3 center = target.Position + Vector3.up * Mathf.Max(0.45f, target.AimHeight * 0.85f);
            Vector3 toOrigin = origin - center;
            toOrigin.y = 0f;
            float flatDist = toOrigin.magnitude;
            if (flatDist < 0.05f) return center;
            float surfaceOffset = Mathf.Min(target.BodyRadius * 0.72f, flatDist * 0.45f);
            return center + (toOrigin / flatDist) * surfaceOffset;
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
