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
        private static readonly float[] TeleportAngleCandidates = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
        private const float TeleportStandOffMeters = 2.1f;
        private const float ArenaHalfExtent = 18.5f;

        private readonly CombatEncounterController _host;
        private readonly CombatEventBus _bus;
        private readonly TimeScaleManager _timeScale;
        private readonly ThirdPersonMover _mover;
        private readonly SimpleOrbitCameraRig _cameraRig;
        private readonly BossHallucinationController _boss;
        private readonly CombatOrbVisualTracker _orbs;
        private readonly CharacterLocomotionAnimator _animator;

        public CombatHandoffExecutor(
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

            _host.CancelPendingActionsForHandoff();
            if (result.DidSwap)
            {
                _host.PerformHandoffCharacterSwap(
                    string.Equals(result.ExecutorId, CharacterIds.Claude, StringComparison.Ordinal) ? 1 : 0);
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
                    totalDamage = CombatDamageCalculator.ComputeRefactorDetonateDamage(EffortTier.Medium, 0.8f, false, _boss.CurrentBreakKind);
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
            Vector3 bossPos = _boss.transform.position;
            Vector3 toBoss = bossPos - _mover.transform.position;
            toBoss.y = 0f;

            // True teleport strike (docs/01: 瞬移劈核必中): blink Claude right beside the Boss even after a 13m Boss
            // blink so visual impact matches and an immediate Break -> Q burst is always in melee range.
            if (toBoss.magnitude > 2.4f)
            {
                Vector3 landing = ComputeSafeTeleportPosition(bossPos, _mover.transform.position);
                _mover.TeleportTo(landing, bossPos - landing);
            }
            else
            {
                _mover.ForceFaceDirection(toBoss);
            }

            _host.LockMovementBriefly(0.14f);

            // Record golden stat BEFORE ApplyBossDamage so a killing Golden Handoff is reflected in BossDefeated lines.
            if (result.IsGolden) _host.RecordGoldenHandoff();

            int damage = CombatDamageCalculator.ComputeRefactorDetonateDamage(tier, maturity, result.IsGolden, _boss.CurrentBreakKind);
            bool broke = _host.ApplyBossDamage(
                damage,
                result.IsGolden ? 45f : 32f,
                result.InterruptedBoss,
                result.IsGolden ? DamagePopKind.GoldenHandoff : DamagePopKind.Skill,
                suppressBreakDialogue: result.IsGolden);

            Color ringCol = result.IsGolden ? new Color(1.0f, 0.84f, 0.18f, 1f) : new Color(1.0f, 0.50f, 0.20f, 1f);
            Vector3 bossBurstPos = bossPos + Vector3.up * 0.45f;
            CombatVfxPrimitives.SpawnExpandingRing(burstPos, new Color(0.24f, 0.72f, 1.0f, 1f), 0.5f, 3.6f, 0.26f);
            CombatVfxPrimitives.SpawnExpandingRing(bossBurstPos, ringCol, 0.6f, 6.2f, 0.34f);
            CombatVfxPrimitives.SpawnSlashArc(bossPos + Vector3.up * 1.15f, _mover.transform.rotation, ringCol, 3.2f, 0.22f);

            if (_timeScale != null) _timeScale.TriggerHitstop(0.08f, broke ? 0.095f : (result.IsGolden ? 0.075f : 0.045f));
            if (_cameraRig != null) _cameraRig.TriggerShake(result.IsGolden ? 0.24f : 0.14f, 0.16f);

            // Keep Golden timing reward and Gold Charge interrupt messaging strictly distinct so a late handoff
            // after taking Gold Blast damage never misleads the player into thinking the Boss was interrupted.
            if (result.IsGolden && result.InterruptedBoss)
            {
                Banner($"★ 黄金接力 · 完美打断金光！+{result.TokenAwarded} Token ({damage})");
                if (!_boss.IsDefeated) _host.TryPublishDialogue(DialogueTrigger.GoldenHandoff);
            }
            else if (result.IsGolden)
            {
                Banner($"★ 黄金接力！+{result.TokenAwarded} Token ({damage})");
                if (!_boss.IsDefeated) _host.TryPublishDialogue(DialogueTrigger.GoldenHandoff);
            }
            else if (result.InterruptedBoss)
            {
                Banner($"接力打断金光 · 过载破防！({damage})");
            }
            else
            {
                Banner($"重构引爆 ({damage})");
            }

            return damage;
        }

        private int LaunchHomingBarrage(HandoffResult result, EffortTier tier)
        {
            _host.LockMovementBriefly(0.14f);
            int perMissile = CombatDamageCalculator.ComputeHomingMissileDamage(tier, _boss.CurrentBreakKind);
            int consumedPayloadId = result.ConsumedPayloadId;
            int missileCount = result.MissileCount;
            Vector3 launchOrigin = _mover.transform.position + Vector3.up * 1.4f;
            for (int i = 0; i < missileCount; i++)
            {
                float sign = (i % 2 == 0 ? 1f : -1f) * (0.6f + 0.25f * i);
                HomingMissileVisual missile = CombatVfxPrimitives.SpawnHomingMissile(
                    launchOrigin,
                    _boss.transform,
                    perMissile,
                    sign,
                    (dmg, hitPos) =>
                    {
                        _host.ApplyBossDamage(dmg, 6f, false, DamagePopKind.Skill, hitPos);
                        _host.TryGrantHomingBarrageTokenRefund(consumedPayloadId, missileCount);
                    });
                _orbs.TrackMissile(missile);
            }

            Banner($"深度推演 · 升维追踪！发射 {missileCount} 发蓝鲸导弹");
            return perMissile * missileCount;
        }

        private Vector3 ComputeSafeTeleportPosition(Vector3 bossPos, Vector3 playerPos)
        {
            Vector3 towardPlayer = playerPos - bossPos;
            towardPlayer.y = 0f;
            Vector3 baseDir = towardPlayer.sqrMagnitude > 0.01f ? towardPlayer.normalized : Vector3.back;
            float baseY = Mathf.Max(0.05f, playerPos.y);

            Vector3 fallback = bossPos + baseDir * TeleportStandOffMeters;
            fallback.x = Mathf.Clamp(fallback.x, -ArenaHalfExtent, ArenaHalfExtent);
            fallback.z = Mathf.Clamp(fallback.z, -ArenaHalfExtent, ArenaHalfExtent);
            fallback.y = baseY;

            for (int i = 0; i < TeleportAngleCandidates.Length; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, TeleportAngleCandidates[i], 0f) * baseDir;
                Vector3 candidate = bossPos + dir * TeleportStandOffMeters;
                candidate.x = Mathf.Clamp(candidate.x, -ArenaHalfExtent, ArenaHalfExtent);
                candidate.z = Mathf.Clamp(candidate.z, -ArenaHalfExtent, ArenaHalfExtent);
                candidate.y = baseY;

                if (IsLandingSpotClear(candidate)) return candidate;
            }

            return fallback;
        }

        private bool IsLandingSpotClear(Vector3 point)
        {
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
                if (t == _boss.transform || t.IsChildOf(_boss.transform)) continue;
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
