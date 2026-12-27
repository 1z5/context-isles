using System;
using System.Collections.Generic;

namespace ContextIsles.Domain.Combat
{
    public sealed class HandoffResult
    {
        private HandoffResult(
            bool succeeded,
            bool didSwap,
            string executorId,
            int consumedPayloadId,
            HandoffActionType actionType,
            bool isGolden,
            bool interruptedBoss,
            int tokenAwarded,
            int missileCount)
        {
            Succeeded = succeeded;
            DidSwap = didSwap;
            ExecutorId = executorId;
            ConsumedPayloadId = consumedPayloadId;
            ActionType = actionType;
            IsGolden = isGolden;
            InterruptedBoss = interruptedBoss;
            TokenAwarded = tokenAwarded;
            MissileCount = missileCount;
        }

        public bool Succeeded { get; }
        public bool DidSwap { get; }
        public string ExecutorId { get; }
        public int ConsumedPayloadId { get; }
        public HandoffActionType ActionType { get; }
        public bool IsGolden { get; }
        public bool InterruptedBoss { get; }
        public int TokenAwarded { get; }
        public int MissileCount { get; }

        public static HandoffResult Failed()
        {
            return new HandoffResult(false, false, string.Empty, -1, HandoffActionType.None, false, false, 0, 0);
        }

        public static HandoffResult Success(
            bool didSwap,
            string executorId,
            int consumedPayloadId,
            HandoffActionType actionType,
            bool isGolden,
            bool interruptedBoss,
            int tokenAwarded,
            int missileCount)
        {
            return new HandoffResult(
                true,
                didSwap,
                executorId,
                consumedPayloadId,
                actionType,
                isGolden,
                interruptedBoss,
                tokenAwarded,
                missileCount);
        }
    }

    public sealed class CombatContextManager
    {
        private readonly List<ContextPayload> _activePayloads = new List<ContextPayload>();
        private readonly HashSet<int> _seenPayloadIds = new HashSet<int>();

        public IReadOnlyList<ContextPayload> ActivePayloads => _activePayloads;

        public void ResetForNewEncounter()
        {
            _activePayloads.Clear();
            _seenPayloadIds.Clear();
        }

        public void RegisterPayload(ContextPayload payload, bool isPassiveOrPluginDerived = false)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (!payload.IsActive)
            {
                throw new ArgumentException("Cannot register an inactive payload.", nameof(payload));
            }

            if (payload.Type == PayloadType.TargetMark && payload.TargetEntityIds.Count == 0)
            {
                throw new ArgumentException("Cannot register a TargetMark payload without any target entities.", nameof(payload));
            }

            for (int i = 0; i < _activePayloads.Count; i++)
            {
                ContextPayload existing = _activePayloads[i];
                if (ReferenceEquals(existing, payload))
                {
                    throw new ArgumentException("Payload instance is already registered.", nameof(payload));
                }

                if (existing.IsActive && existing.Id == payload.Id)
                {
                    throw new ArgumentException("An active payload with the same ID is already registered: " + payload.Id, nameof(payload));
                }
            }

            if (_seenPayloadIds.Contains(payload.Id))
            {
                throw new ArgumentException("Payload ID has already been used in this encounter: " + payload.Id, nameof(payload));
            }

            _seenPayloadIds.Add(payload.Id);

            if (isPassiveOrPluginDerived)
            {
                payload.HandoffEligible = false;
            }
            else
            {
                for (int i = 0; i < _activePayloads.Count; i++)
                {
                    _activePayloads[i].HandoffEligible = false;
                }

                payload.HandoffEligible = true;
            }

            _activePayloads.Add(payload);
        }

        public ContextPayload GetEligiblePayload()
        {
            for (int i = 0; i < _activePayloads.Count; i++)
            {
                ContextPayload payload = _activePayloads[i];
                if (payload.IsActive && payload.HandoffEligible)
                {
                    return payload;
                }
            }

            return null;
        }

        public List<ContextPayload> Tick(float scaledDeltaSeconds)
        {
            List<ContextPayload> naturallyExpired = new List<ContextPayload>();

            for (int i = _activePayloads.Count - 1; i >= 0; i--)
            {
                ContextPayload payload = _activePayloads[i];
                if (!payload.IsActive)
                {
                    _activePayloads.RemoveAt(i);
                    continue;
                }

                payload.AdvanceTime(scaledDeltaSeconds);
                if (payload.IsExpired)
                {
                    naturallyExpired.Add(payload);
                    _activePayloads.RemoveAt(i);
                }
            }

            return naturallyExpired;
        }

        public void NotifyEntityDied(int entityId)
        {
            for (int i = _activePayloads.Count - 1; i >= 0; i--)
            {
                ContextPayload payload = _activePayloads[i];
                payload.RemoveTargetEntity(entityId);
                if (!payload.IsActive)
                {
                    _activePayloads.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Zero-deadlock R-key contract (v1.4):
        /// - No eligible payload P -> no-op.
        /// - current == P.OwnerId -> swap to partner and transform P.
        /// - current != P.OwnerId -> transform P in-place with current character (no swap).
        /// Base golden timing reward is granted on handoff; plugin hit-confirmed refunds must go
        /// through TokenPool.TryGainFromOrbRefund once hitboxes are connected in M1.
        /// </summary>
        public HandoffResult TryExecuteHandoff(
            string currentCharacterId,
            string partnerCharacterId,
            TokenPool tokenPool,
            bool bossInGoldTelegraph = false,
            float goldenMin = CombatBalanceDefaults.GoldenWindowMin,
            float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            if (string.IsNullOrWhiteSpace(currentCharacterId))
            {
                throw new ArgumentException("Current character ID cannot be null or empty.", nameof(currentCharacterId));
            }

            if (string.IsNullOrWhiteSpace(partnerCharacterId))
            {
                throw new ArgumentException("Partner character ID cannot be null or empty.", nameof(partnerCharacterId));
            }

            if (tokenPool == null)
            {
                throw new ArgumentNullException(nameof(tokenPool));
            }

            ContextPayload payload = GetEligiblePayload();
            if (payload == null)
            {
                return HandoffResult.Failed();
            }

            bool didSwap = string.Equals(currentCharacterId, payload.OwnerId, StringComparison.Ordinal);
            string executorId = didSwap ? partnerCharacterId : currentCharacterId;

            HandoffActionType actionType;
            bool isGolden = false;
            bool interruptedBoss = false;
            int tokenAwarded = 0;
            int missileCount = 0;

            switch (payload.Type)
            {
                case PayloadType.ChargeOrb:
                    actionType = HandoffActionType.RefactorDetonate;
                    isGolden = payload.IsInGoldenWindow(goldenMin, goldenMax);
                    interruptedBoss = bossInGoldTelegraph;
                    if (isGolden)
                    {
                        tokenAwarded = tokenPool.GainFromGoldenHandoff(CombatBalanceDefaults.GoldenHandoffTokenGain);
                    }
                    break;

                case PayloadType.FieldZone:
                    actionType = HandoffActionType.ZoneCollapse;
                    break;

                case PayloadType.TargetMark:
                    actionType = HandoffActionType.HomingBarrage;
                    missileCount = Math.Max(1, payload.RecordedHits);
                    break;

                default:
                    throw new InvalidOperationException("Unsupported payload type: " + payload.Type);
            }

            payload.MarkConsumed();
            _activePayloads.Remove(payload);

            return HandoffResult.Success(
                didSwap,
                executorId,
                payload.Id,
                actionType,
                isGolden,
                interruptedBoss,
                tokenAwarded,
                missileCount);
        }
    }
}
