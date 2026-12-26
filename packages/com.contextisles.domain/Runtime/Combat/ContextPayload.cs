using System;
using System.Collections.Generic;

namespace ContextIsles.Domain.Combat
{
    public sealed class ContextPayload
    {
        private readonly List<int> _targetEntityIds;

        public ContextPayload(
            int id,
            PayloadType type,
            string ownerId,
            string variantId,
            EffortTier effortTier,
            float durationSeconds,
            float initialMaturity = 0f,
            int initialRecordedHits = 0,
            int maxRecordedHits = CombatBalanceDefaults.DefaultMarkMaxStacks,
            IEnumerable<int> targetEntityIds = null)
        {
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                throw new ArgumentException("Owner ID cannot be null or empty.", nameof(ownerId));
            }

            if (string.IsNullOrWhiteSpace(variantId))
            {
                throw new ArgumentException("Variant ID cannot be null or empty.", nameof(variantId));
            }

            if (durationSeconds < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(durationSeconds), "Duration cannot be negative.");
            }

            if (initialMaturity < 0f || initialMaturity > 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(initialMaturity), "Initial maturity must be within [0, 1].");
            }

            if (maxRecordedHits < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxRecordedHits), "Max recorded hits cannot be negative.");
            }

            Id = id;
            Type = type;
            OwnerId = ownerId;
            VariantId = variantId;
            EffortTier = effortTier;
            Duration = durationSeconds;
            RemainingTime = durationSeconds;
            InitialMaturity = initialMaturity;
            Maturity = initialMaturity;
            MaxRecordedHits = maxRecordedHits;
            RecordedHits = Math.Max(0, Math.Min(maxRecordedHits, initialRecordedHits));
            _targetEntityIds = targetEntityIds != null ? new List<int>(targetEntityIds) : new List<int>();

            if (Duration <= 0f)
            {
                RemainingTime = 0f;
                Maturity = 1f;
                IsExpired = true;
            }
        }

        public int Id { get; }
        public PayloadType Type { get; }
        public string OwnerId { get; }
        public string VariantId { get; }
        public EffortTier EffortTier { get; }
        public float InitialMaturity { get; }
        public float Maturity { get; private set; }
        public int RecordedHits { get; private set; }
        public int MaxRecordedHits { get; }
        public float Duration { get; }
        public float RemainingTime { get; private set; }
        public bool HandoffEligible { get; internal set; }
        public bool IsConsumed { get; private set; }
        public bool IsExpired { get; private set; }
        public bool IsActive => !IsConsumed && !IsExpired;
        public IReadOnlyList<int> TargetEntityIds => _targetEntityIds;

        public void AdvanceTime(float scaledDeltaSeconds)
        {
            if (!IsActive || scaledDeltaSeconds <= 0f)
            {
                return;
            }

            RemainingTime = Math.Max(0f, RemainingTime - scaledDeltaSeconds);

            if (RemainingTime <= 0f)
            {
                Maturity = 1f;
                IsExpired = true;
                HandoffEligible = false;
                return;
            }

            float elapsed = Duration - RemainingTime;
            float progress = Duration > 0f ? Math.Max(0f, Math.Min(1f, elapsed / Duration)) : 1f;
            Maturity = InitialMaturity + (1f - InitialMaturity) * progress;
        }

        public bool IsInGoldenWindow(
            float goldenMin = CombatBalanceDefaults.GoldenWindowMin,
            float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            return IsActive
                && Type == PayloadType.ChargeOrb
                && Maturity >= goldenMin
                && Maturity <= goldenMax;
        }

        /// <summary>
        /// Applies a normal hit to a TargetMark payload.
        /// Rule (v1.4): the Nth valid hit fills and retains the mark;
        /// a subsequent (N+1)th hit triggers the melee finisher and consumes it.
        /// </summary>
        public MarkHitOutcome ApplyNormalHit(int stacksToAdd = 1)
        {
            if (stacksToAdd < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(stacksToAdd), "Stacks to add cannot be negative.");
            }

            if (!IsActive || Type != PayloadType.TargetMark)
            {
                return MarkHitOutcome.IgnoredInactive;
            }

            if (RecordedHits >= MaxRecordedHits)
            {
                MarkConsumed();
                return MarkHitOutcome.MeleeFinisherTriggered;
            }

            RecordedHits = Math.Min(MaxRecordedHits, RecordedHits + stacksToAdd);
            return MarkHitOutcome.StackAdded;
        }

        public void RemoveTargetEntity(int entityId)
        {
            _targetEntityIds.RemoveAll(id => id == entityId);

            if (IsActive && Type == PayloadType.TargetMark && _targetEntityIds.Count == 0)
            {
                IsExpired = true;
                HandoffEligible = false;
            }
        }

        public void MarkConsumed()
        {
            IsConsumed = true;
            HandoffEligible = false;
        }
    }
}
