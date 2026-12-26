using System;
using System.Collections.Generic;

namespace ContextIsles.Domain.Combat
{
    public sealed class ContextPayload
    {
        /// <summary>
        /// Sub-millisecond IEEE-754 boundary tolerance (0.01 ms, ~1/1600 of a 60 Hz frame)
        /// used only to keep exact golden-window and expiration boundaries consistent across frame rates.
        /// </summary>
        public const double TimingBoundaryEpsilon = 1e-5d;

        private readonly List<int> _targetEntityIds;
        private readonly double _durationSeconds;
        private readonly double _initialMaturity;
        private double _elapsedSeconds;
        private double _maturityDouble;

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
            _durationSeconds = durationSeconds;
            _elapsedSeconds = 0.0d;
            RemainingTime = durationSeconds;
            InitialMaturity = initialMaturity;
            _initialMaturity = initialMaturity;
            _maturityDouble = initialMaturity;
            Maturity = initialMaturity;
            MaxRecordedHits = maxRecordedHits;
            RecordedHits = Math.Max(0, Math.Min(maxRecordedHits, initialRecordedHits));
            _targetEntityIds = targetEntityIds != null ? new List<int>(targetEntityIds) : new List<int>();

            if (_durationSeconds <= 0.0d)
            {
                RemainingTime = 0f;
                _maturityDouble = 1.0d;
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

            _elapsedSeconds += (double)scaledDeltaSeconds;

            if (_elapsedSeconds + TimingBoundaryEpsilon >= _durationSeconds)
            {
                _elapsedSeconds = _durationSeconds;
                RemainingTime = 0f;
                _maturityDouble = 1.0d;
                Maturity = 1f;
                IsExpired = true;
                HandoffEligible = false;
                return;
            }

            RemainingTime = (float)(_durationSeconds - _elapsedSeconds);
            double progress = _durationSeconds > 0.0d
                ? Math.Max(0.0d, Math.Min(1.0d, _elapsedSeconds / _durationSeconds))
                : 1.0d;
            _maturityDouble = _initialMaturity + (1.0d - _initialMaturity) * progress;
            Maturity = (float)_maturityDouble;
        }

        public bool IsInGoldenWindow(
            float goldenMin = CombatBalanceDefaults.GoldenWindowMin,
            float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            return IsActive
                && Type == PayloadType.ChargeOrb
                && _maturityDouble + TimingBoundaryEpsilon >= (double)goldenMin
                && _maturityDouble - TimingBoundaryEpsilon <= (double)goldenMax;
        }

        /// <summary>
        /// Applies a normal hit to a TargetMark payload.
        /// Rule (v1.4): once RecordedHits reaches MaxRecordedHits, the mark is retained;
        /// the next valid normal hit triggers the melee finisher and consumes it.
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
