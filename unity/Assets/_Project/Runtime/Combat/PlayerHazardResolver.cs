using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Resolves Boss hazards against the player: blast radius, CombatCover line-of-sight blocking (Gold blast),
    /// perfect-dodge reward (+25 Token, once per attack instance), dodge i-frames, and player HP.
    /// </summary>
    public sealed class PlayerHazardResolver
    {
        private const int RedSlamDamage = 140;
        private const int GoldBlastDamage = 260;

        private readonly ThirdPersonMover _mover;
        private readonly TokenPool _tokenPool;
        private readonly TimeScaleManager _timeScale;
        private readonly CombatEventBus _bus;
        private readonly SimpleOrbitCameraRig _cameraRig;

        public PlayerHazardResolver(
            int maxHp,
            ThirdPersonMover mover,
            TokenPool tokenPool,
            TimeScaleManager timeScale,
            CombatEventBus bus,
            SimpleOrbitCameraRig cameraRig)
        {
            MaxHp = Mathf.Max(1, maxHp);
            _mover = mover;
            _tokenPool = tokenPool;
            _timeScale = timeScale;
            _bus = bus;
            _cameraRig = cameraRig;
            CurrentHp = MaxHp;
        }

        public int MaxHp { get; }
        public int CurrentHp { get; private set; }
        public int PerfectDodgeCount { get; private set; }
        public bool AutoReviveOnZeroHp { get; set; } = true;
        public bool IsCinematicInvulnerable { get; set; }

        public event Action PerfectDodged;
        public event Action PlayerDowned;

        public void Reset()
        {
            CurrentHp = MaxHp;
            PerfectDodgeCount = 0;
        }

        /// <returns>True when the player actually took damage.</returns>
        public bool Resolve(int attackId, Vector3 attackerPos, float radius, bool isGoldBlast, int customDamage = -1, float maxVerticalDelta = 3.2f)
        {
            if (_mover == null) return false;

            Vector3 playerPos = _mover.transform.position;
            float verticalDelta = Mathf.Abs(attackerPos.y - playerPos.y);
            if (verticalDelta > maxVerticalDelta) return false;
            if (HorizontalDistance(attackerPos, playerPos) > radius) return false;

            if (!isGoldBlast && verticalDelta > 1.2f && IsBlockedBySolidGeometry(attackerPos, playerPos, _mover.transform))
            {
                return false;
            }

            if (isGoldBlast && IsBlockedByCover(attackerPos, playerPos))
            {
                if (_bus != null) _bus.PublishStatusBanner("掩体成功挡下金光冲击！");
                return false;
            }

            if (_mover.IsInPerfectDodgeWindow)
            {
                RewardPerfectDodge(attackId, playerPos);
                return false;
            }

            if (_mover.IsInvulnerable || IsCinematicInvulnerable) return false;

            int dmg = customDamage > 0 ? customDamage : (isGoldBlast ? GoldBlastDamage : RedSlamDamage);
            CurrentHp = Mathf.Max(0, CurrentHp - dmg);
            if (_bus != null) _bus.PublishDamagePop(playerPos + Vector3.up * 1.6f, dmg, DamagePopKind.PlayerHit);
            if (_cameraRig != null) _cameraRig.TriggerShake(0.22f, 0.18f);

            if (CurrentHp <= 0)
            {
                PlayerDowned?.Invoke();
                if (AutoReviveOnZeroHp)
                {
                    CurrentHp = MaxHp;
                    if (_bus != null) _bus.PublishStatusBanner("生命归零，自动复活继续练招（按 F5 完整重置）");
                }
            }

            return true;
        }

        private void RewardPerfectDodge(int attackId, Vector3 playerPos)
        {
            if (!_tokenPool.TryGainFromPerfectDodge(attackId)) return;

            PerfectDodgeCount++;
            if (_timeScale != null) _timeScale.TriggerPerfectDodgeSlowMo(0.25f, 0.38f);
            CombatVfxPrimitives.SpawnExpandingRing(playerPos + Vector3.up, new Color(0.25f, 0.95f, 1.0f, 1f), 0.4f, 4.0f, 0.30f);
            if (_bus != null)
            {
                _bus.PublishPerfectDodge(CombatBalanceDefaults.PerfectDodgeTokenGain);
                _bus.PublishStatusBanner("极限闪避！子弹时间 +25 Token");
            }

            PerfectDodged?.Invoke();
        }

        private static bool IsBlockedByCover(Vector3 bossPos, Vector3 playerPos)
        {
            Vector3 origin = bossPos + Vector3.up * 1.2f;
            Vector3 delta = (playerPos + Vector3.up * 1.1f) - origin;
            float dist = delta.magnitude;
            if (dist < 0.1f) return false;

            RaycastHit[] hits = Physics.RaycastAll(origin, delta / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col != null && col.GetComponentInParent<CombatCover>() != null) return true;
            }

            return false;
        }

        private static bool IsBlockedBySolidGeometry(Vector3 attackerPos, Vector3 playerPos, Transform playerRoot)
        {
            Vector3 origin = attackerPos + Vector3.up * 0.5f;
            Vector3 delta = (playerPos + Vector3.up * 0.5f) - origin;
            float dist = delta.magnitude;
            if (dist < 0.1f) return false;

            RaycastHit[] hits = Physics.RaycastAll(origin, delta / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (playerRoot != null && (col.transform == playerRoot || col.transform.IsChildOf(playerRoot))) continue;
                if (col.GetComponentInParent<BossHallucinationController>() != null || col.GetComponentInParent<IslandEnemyAgent>() != null) continue;
                return true;
            }

            return false;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
