using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Executes the zero-deadlock R key Context Handoff against any <see cref="ICombatTarget"/>:
    /// Refactor Detonate (teleport strike + optional EchoRefactorBlades / WideGoldenWindow mod hooks),
    /// Homing Barrage (multi-target missile distribution), and Zone Collapse (AoE vortex pull + nuke).
    /// </summary>
    public sealed class CombatHandoffExecutor
    {
        private static readonly float[] TeleportAngleCandidates = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        private const float TeleportStandOffMeters = 2.1f;

        private readonly CombatEncounterController _host;
        private readonly CombatEventBus _bus;
        private readonly TimeScaleManager _timeScale;
        private readonly ThirdPersonMover _mover;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly CombatOrbVisualTracker _orbs;
        private readonly CharacterLocomotionAnimator _animator;
        private readonly CharacterWeaponRig _weaponRig;
        private readonly List<ICombatTarget> _hitBuffer = new List<ICombatTarget>(16);
        private readonly List<ICombatTarget> _queryBuffer = new List<ICombatTarget>(16);

        public CombatHandoffExecutor(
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

        public int CountCollapsibleFieldZoneTargets(ContextPayload payload, out Vector3 zoneCenter, out bool inReach)
        {
            zoneCenter = Vector3.zero;
            inReach = false;
            if (_mover == null || payload == null || !payload.IsActive || payload.Type != PayloadType.FieldZone) return 0;
            if (!_orbs.TryGetAnchor(payload.Id, out zoneCenter)) return 0;

            inReach = CombatTargetRegistry.FlatDistance(zoneCenter, _mover.transform.position) <= 24f
                && Mathf.Abs(zoneCenter.y - _mover.transform.position.y) <= 4.5f;
            if (!inReach) return 0;

            float pullRadius = CombatModEffectRunner.FieldZoneRadius * 1.25f;
            return _host.Targets.FindAliveInRadius(zoneCenter, pullRadius, _queryBuffer, maxVerticalDelta: 3.5f);
        }

        public HandoffResult Execute()
        {
            if (_mover == null) return HandoffResult.Failed();
            ContextPayload preview = _host.ContextManager.GetEligiblePayload();
            if (preview == null) return HandoffResult.Failed();

            ICombatTarget primary = _host.GetPrimaryTarget();
            bool isZoneCollapse = preview.Type == PayloadType.FieldZone;
            if (isZoneCollapse)
            {
                int zoneTargets = CountCollapsibleFieldZoneTargets(preview, out _, out bool zoneInReach);
                if (zoneTargets <= 0)
                {
                    Banner(zoneInReach
                        ? "领域范围内无有效目标，请按 [E] 铺设新载体"
                        : "距离深渊领域过远，无法坍缩");
                    return HandoffResult.Failed();
                }
            }
            else if (primary == null || !primary.IsAlive || !primary.IsCombatEligible)
            {
                return HandoffResult.Failed();
            }

            EffortTier tier = preview.EffortTier;
            float maturity = preview.Maturity;
            var markTargets = new List<int>(preview.TargetEntityIds);
            bool bossInGold = primary != null && primary.IsInGoldTelegraph;

            HandoffResult result = _host.ContextManager.TryExecuteHandoff(
                _host.ActiveCharacterId,
                _host.PartnerCharacterId,
                _host.TokenPool,
                bossInGold,
                _host.Mods.GoldenWindowMin,
                _host.Mods.GoldenWindowMax);
            if (!result.Succeeded) return result;

            _host.CancelPendingActionsForHandoff();
            if (result.DidSwap)
            {
                _host.PerformHandoffCharacterSwap(
                    string.Equals(result.ExecutorId, CharacterIds.Claude, StringComparison.Ordinal) ? 1 : 0);
            }

            if (_animator != null) _animator.PlaySkill();
            _host.RecordHandoffExecuted(result);

            int totalDamage = 0;
            switch (result.ActionType)
            {
                case HandoffActionType.RefactorDetonate:
                    totalDamage = ResolveRefactorDetonate(result, primary, tier, maturity);
                    break;
                case HandoffActionType.HomingBarrage:
                    totalDamage = LaunchHomingBarrage(result, primary, tier, markTargets);
                    break;
                case HandoffActionType.ZoneCollapse:
                    totalDamage = ResolveZoneCollapse(result, primary);
                    break;
            }

            if (_bus != null) _bus.PublishHandoffExecuted(result, totalDamage);
            return result;
        }

        private int ResolveRefactorDetonate(HandoffResult result, ICombatTarget target, EffortTier tier, float maturity)
        {
            Vector3 targetPos = target.Position;
            Vector3 burstPos = _orbs.Consume(result.ConsumedPayloadId, targetPos + Vector3.up);
            Vector3 toTarget = targetPos - _mover.transform.position;
            toTarget.y = 0f;

            if (toTarget.magnitude > 2.4f)
            {
                Vector3 landing = ComputeSafeTeleportPosition(targetPos, _mover.transform.position, target.TargetTransform);
                _mover.TeleportTo(landing, targetPos - landing);
            }
            else
            {
                _mover.ForceFaceDirection(toTarget);
            }

            _host.LockMovementBriefly(0.14f);

            if (result.IsGolden) _host.RecordGoldenHandoff();

            int damage = CombatDamageCalculator.ComputeRefactorDetonateDamage(tier, maturity, result.IsGolden, target.CurrentBreakKind);
            bool broke = _host.ApplyDamageToTarget(
                target,
                damage,
                result.IsGolden ? 45f : 32f,
                result.InterruptedBoss,
                result.IsGolden ? DamagePopKind.GoldenHandoff : DamagePopKind.Skill,
                suppressBreakDialogue: result.IsGolden);

            // Splash nearby mobs within 4.2m on Refactor Detonate.
            int nearby = _host.Targets.FindAliveInRadius(targetPos, 4.2f, _hitBuffer);
            for (int i = 0; i < nearby; i++)
            {
                ICombatTarget extra = _hitBuffer[i];
                if (extra == target) continue;
                int splash = Mathf.RoundToInt(damage * 0.75f);
                _host.ApplyDamageToTarget(extra, splash, 24f, extra.IsInGoldTelegraph, DamagePopKind.Skill);
            }

            int extraGoldenRefund = 0;
            if (result.IsGolden && _host.Mods.GoldenHandoffExtraHitRefund > 0
                && _host.TokenPool.TryGainFromOrbRefund(result.ConsumedPayloadId, true, _host.Mods.GoldenHandoffExtraHitRefund))
            {
                extraGoldenRefund = _host.Mods.GoldenHandoffExtraHitRefund;
                _host.RecordModTriggered(ContextIsles.Domain.Progression.PromptModIds.WideGoldenWindow);
            }

            if (_host.Mods.HasEchoRefactorBlades)
            {
                _host.ScheduleEchoRefactorBlades(target, damage);
                _host.RecordModTriggered(ContextIsles.Domain.Progression.PromptModIds.EchoRefactorBlades);
                _mover.TriggerSpeedBoost(1.30f, 2.0f);
            }

            if (target.IsAlive)
            {
                damage += _host.TryConsumeClaudeOverflowBurst(target);
            }

            Color ringCol = result.IsGolden ? new Color(1.0f, 0.84f, 0.18f, 1f) : new Color(0.24f, 0.72f, 1.0f, 1f);
            CombatVfxPrimitives.SpawnExpandingRing(burstPos, new Color(0.24f, 0.72f, 1.0f, 1f), 0.5f, 3.6f, 0.26f);
            CombatVfxPrimitives.SpawnExpandingRing(targetPos + Vector3.up * 0.45f, result.IsGolden ? ringCol : new Color(1.0f, 0.50f, 0.20f, 1f), 0.6f, 6.2f, 0.34f);
            CombatVfxPrimitives.SpawnSlashArc(targetPos + Vector3.up * 1.15f, _mover.transform.rotation, result.IsGolden ? ringCol : new Color(1.0f, 0.50f, 0.20f, 1f), 3.2f, 0.22f);
            if (_weaponRig != null) _weaponRig.BeginMeleeSwingTrail(3, 0.26f, isGolden: result.IsGolden);

            if (result.IsGolden)
            {
                CombatVfxPrimitives.SpawnGoldenPillarBurst(targetPos, 0.38f);
                if (_cameraRig != null) _cameraRig.TriggerImpactZoom(-9f, 0.30f);
            }

            if (_timeScale != null) _timeScale.TriggerHitstop(result.IsGolden ? 0.06f : 0.08f, broke ? 0.105f : (result.IsGolden ? 0.085f : 0.045f));
            if (_cameraRig != null) _cameraRig.TriggerShake(result.IsGolden ? 0.28f : 0.14f, result.IsGolden ? 0.20f : 0.16f);

            int totalToken = result.TokenAwarded + extraGoldenRefund;
            if (result.IsGolden && result.InterruptedBoss)
            {
                // Keep one crisp unified banner; Boss HUD break strip already displays the Overload Break countdown.
                Banner($"★ 黄金打断！+{totalToken} Token ({damage})");
                if (target.IsAlive) _host.TryPublishDialogue(DialogueTrigger.GoldenHandoff);
            }
            else if (result.IsGolden)
            {
                Banner($"★ 黄金接力！+{totalToken} Token ({damage})");
                if (target.IsAlive) _host.TryPublishDialogue(DialogueTrigger.GoldenHandoff);
            }
            else if (result.InterruptedBoss)
            {
                Banner($"接力打断！({damage})");
            }
            else if (broke)
            {
                Banner($"重构破防！({damage})");
            }
            else
            {
                Banner($"重构引爆 ({damage})");
            }

            return damage;
        }

        private int ResolveZoneCollapse(HandoffResult result, ICombatTarget primary)
        {
            Vector3 fallbackPos = primary != null ? primary.Position : _mover.transform.position;
            Vector3 zoneCenter = _orbs.Consume(result.ConsumedPayloadId, fallbackPos);
            float pullRadius = CombatModEffectRunner.FieldZoneRadius * 1.25f;

            int count = _host.Targets.FindAliveInRadius(zoneCenter, pullRadius, _hitBuffer, maxVerticalDelta: 3.5f);
            bool zoneInReach = CombatTargetRegistry.FlatDistance(zoneCenter, _mover.transform.position) <= 24f
                && Mathf.Abs(zoneCenter.y - _mover.transform.position.y) <= 4.5f;
            if (zoneInReach && count > 0)
            {
                Transform ignoreTr = primary != null ? primary.TargetTransform : null;
                Vector3 landing = ComputeSafeTeleportPosition(zoneCenter, _mover.transform.position, ignoreTr);
                if (_weaponRig != null) _weaponRig.CancelActiveEffects();
                _mover.TeleportTo(landing, zoneCenter - landing);
                _host.LockMovementBriefly(0.16f);
            }

            int total = 0;
            for (int i = 0; i < count; i++)
            {
                ICombatTarget t = _hitBuffer[i];
                t.ApplyPull(zoneCenter, 5.2f);
                int dmg = CombatDamageCalculator.ComputeRefactorDetonateDamage(EffortTier.Medium, 0.85f, false, t.CurrentBreakKind);
                total += dmg;
                _host.ApplyDamageToTarget(t, dmg, 28f, t.IsInGoldTelegraph, DamagePopKind.GoldenHandoff);
            }

            if (count > 0 && primary != null && primary.IsAlive)
            {
                total += _host.TryConsumeClaudeOverflowBurst(primary);
            }

            CombatVfxPrimitives.SpawnExpandingRing(zoneCenter + Vector3.up * 0.25f, new Color(1.0f, 0.62f, 0.20f, 1f), pullRadius * 1.6f, 0.6f, 0.34f);
            CombatVfxPrimitives.SpawnExpandingRing(zoneCenter + Vector3.up * 0.35f, new Color(0.24f, 0.82f, 1.0f, 1f), 0.8f, pullRadius * 1.4f, 0.36f);
            if (count == 0)
            {
                Banner("领域范围内无目标，坍缩落空");
                return 0;
            }

            if (_timeScale != null) _timeScale.TriggerHitstop(0.08f, 0.07f);
            if (_cameraRig != null) _cameraRig.TriggerShake(0.24f, 0.18f);
            Banner($"★ 领域坍缩聚怪斩杀！命中 {count} 目标 ({total})");
            return total;
        }

        private int LaunchHomingBarrage(HandoffResult result, ICombatTarget primary, EffortTier tier, List<int> markTargetIds)
        {
            _host.LockMovementBriefly(0.14f);
            var validTargets = new List<ICombatTarget>(4);
            for (int i = 0; i < markTargetIds.Count; i++)
            {
                ICombatTarget candidate = _host.Targets.FindByEntityId(markTargetIds[i]);
                if (candidate != null && candidate.IsAlive) validTargets.Add(candidate);
            }

            if (validTargets.Count == 0 && primary.IsAlive) validTargets.Add(primary);
            if (validTargets.Count == 0) return 0;

            float dmgMult = _host.Mods.HomingMissileDamageMultiplier;
            if (dmgMult > 1.01f) _host.RecordModTriggered(ContextIsles.Domain.Progression.PromptModIds.PerfectDodgeMark);
            int consumedPayloadId = result.ConsumedPayloadId;
            int missileCount = result.MissileCount;
            Vector3 launchOrigin = _mover.transform.position + Vector3.up * 1.4f;
            int totalEst = 0;

            for (int i = 0; i < missileCount; i++)
            {
                ICombatTarget target = validTargets[i % validTargets.Count];
                int perMissile = Mathf.RoundToInt(CombatDamageCalculator.ComputeHomingMissileDamage(tier, target.CurrentBreakKind) * dmgMult);
                totalEst += perMissile;
                float sign = (i % 2 == 0 ? 1f : -1f) * (0.6f + 0.25f * i);
                HomingMissileVisual missile = CombatVfxPrimitives.SpawnHomingMissile(
                    launchOrigin,
                    target.TargetTransform,
                    perMissile,
                    sign,
                    (dmg, hitPos) =>
                    {
                        if (target != null && target.IsAlive)
                        {
                            _host.ApplyDamageToTarget(target, dmg, 6f, false, DamagePopKind.Skill, hitPos);
                            _host.TryGrantHomingBarrageTokenRefund(consumedPayloadId, missileCount);
                        }
                    });
                _orbs.TrackMissile(missile);
            }

            Banner($"深度推演 · 升维追踪！发射 {missileCount} 发蓝鲸导弹");
            return totalEst;
        }

        private Vector3 ComputeSafeTeleportPosition(Vector3 targetPos, Vector3 playerPos, Transform targetTransform)
        {
            Vector3 towardPlayer = playerPos - targetPos;
            towardPlayer.y = 0f;
            Vector3 baseDir = towardPlayer.sqrMagnitude > 0.01f ? towardPlayer.normalized : Vector3.back;
            float baseY = Mathf.Max(0.05f, targetPos.y + 0.05f);

            Vector3 fallback = targetPos + baseDir * TeleportStandOffMeters;
            fallback.y = baseY;

            for (int i = 0; i < TeleportAngleCandidates.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, TeleportAngleCandidates[i], 0f) * baseDir;
                Vector3 candidate = targetPos + dir * TeleportStandOffMeters;
                candidate.y = baseY;

                if (IsLandingSpotClear(candidate, targetTransform)) return candidate;
            }

            return fallback;
        }

        private bool IsLandingSpotClear(Vector3 point, Transform targetTransform)
        {
            if (!Physics.Raycast(point + Vector3.up * 1.6f, Vector3.down, 4.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            Collider[] overlaps = Physics.OverlapCapsule(
                point + Vector3.up * 0.35f,
                point + Vector3.up * 1.45f,
                0.32f,
                ~0,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < overlaps.Length; i++)
            {
                Transform t = overlaps[i].transform;
                if (t == _mover.transform || t.IsChildOf(_mover.transform)) continue;
                if (targetTransform != null && (t == targetTransform || t.IsChildOf(targetTransform))) continue;
                return false;
            }

            return true;
        }

        private void Banner(string text)
        {
            if (_bus != null) _bus.PublishStatusBanner(text);
        }
    }
}
