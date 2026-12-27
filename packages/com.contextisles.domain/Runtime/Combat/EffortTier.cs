using System;

namespace ContextIsles.Domain.Combat
{
    public enum EffortTier
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Max = 3
    }

    public sealed class EffortSpec
    {
        public EffortSpec(
            EffortTier tier,
            float holdSeconds,
            int tokenCost,
            float initialMaturity,
            float postReleaseDetonationSeconds,
            bool hasDefinedTiming)
        {
            if (holdSeconds < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(holdSeconds), "Hold duration cannot be negative.");
            }

            if (tokenCost < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tokenCost), "Token cost cannot be negative.");
            }

            if (initialMaturity < 0f || initialMaturity > 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(initialMaturity), "Initial maturity must be within [0, 1].");
            }

            if (postReleaseDetonationSeconds < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(postReleaseDetonationSeconds), "Detonation duration cannot be negative.");
            }

            Tier = tier;
            HoldSeconds = holdSeconds;
            TokenCost = tokenCost;
            InitialMaturity = initialMaturity;
            PostReleaseDetonationSeconds = postReleaseDetonationSeconds;
            HasDefinedTiming = hasDefinedTiming;
        }

        public EffortTier Tier { get; }
        public float HoldSeconds { get; }
        public int TokenCost { get; }
        public float InitialMaturity { get; }
        public float PostReleaseDetonationSeconds { get; }
        public bool HasDefinedTiming { get; }
    }

    public static class CombatBalanceDefaults
    {
        public const int MaxToken = 100;
        public const int DefaultStartToken = 50;
        public const int NormalSwing1TokenGain = 5;
        public const int NormalSwing2TokenGain = 5;
        public const int NormalSwing3TokenGain = 10;
        public const int PerfectDodgeTokenGain = 25;
        public const int GoldenHandoffTokenGain = 10;
        public const int BurstQTokenCost = 60;

        public const float GoldenWindowMin = 0.65f;
        public const float GoldenWindowMax = 0.90f;
        public const float BossGoldTelegraphBaselineSeconds = 2.5f;
        public const float BossGoldTelegraphAltSeconds = 2.8f;
        public const float BossGoldTelegraphDefaultSeconds = 2.8f;
        public const float BossGoldTelegraphChallengeSeconds = 2.5f;
        public const float BossStaggerBreakDurationSeconds = 2.5f;
        public const float BossOverloadBreakDurationSeconds = 5.0f;
        public const float BossBreakDurationSeconds = BossOverloadBreakDurationSeconds;

        public const int DefaultMarkMaxStacks = 6;

        public static readonly EffortSpec DeepSeekLow = new EffortSpec(EffortTier.Low, 0.0f, 15, 0.0f, 2.5f, true);
        public static readonly EffortSpec DeepSeekMedium = new EffortSpec(EffortTier.Medium, 0.45f, 25, 0.0f, 3.0f, true);
        public static readonly EffortSpec DeepSeekHigh = new EffortSpec(EffortTier.High, 1.0f, 40, 0.40f, 2.8f, true);
        public static readonly EffortSpec DeepSeekMax = new EffortSpec(EffortTier.Max, 1.4f, 55, 0.0f, 0.0f, false);

        public static EffortSpec GetDeepSeekSpec(EffortTier tier)
        {
            switch (tier)
            {
                case EffortTier.Low:
                    return DeepSeekLow;
                case EffortTier.Medium:
                    return DeepSeekMedium;
                case EffortTier.High:
                    return DeepSeekHigh;
                case EffortTier.Max:
                    return DeepSeekMax;
                default:
                    throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown effort tier.");
            }
        }
    }

    public static class TimingWindowCalculator
    {
        public static float GetGoldenWindowEntrySeconds(
            EffortSpec spec,
            float goldenMin = CombatBalanceDefaults.GoldenWindowMin)
        {
            EnsureDefinedSpec(spec);
            return spec.HoldSeconds + GetPostReleaseTimeForMaturity(spec, goldenMin);
        }

        public static float GetGoldenWindowExitSeconds(
            EffortSpec spec,
            float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            EnsureDefinedSpec(spec);
            return spec.HoldSeconds + GetPostReleaseTimeForMaturity(spec, goldenMax);
        }

        public static float GetTotalDetonationSeconds(EffortSpec spec)
        {
            EnsureDefinedSpec(spec);
            return spec.HoldSeconds + spec.PostReleaseDetonationSeconds;
        }

        public static float ComputeGoldenOverlapSeconds(
            EffortSpec spec,
            float telegraphDurationSeconds,
            float reactionDelaySeconds = 0.0f,
            float goldenMin = CombatBalanceDefaults.GoldenWindowMin,
            float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            EnsureDefinedSpec(spec);

            if (telegraphDurationSeconds <= 0f)
            {
                return 0f;
            }

            if (reactionDelaySeconds < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(reactionDelaySeconds), "Reaction delay cannot be negative.");
            }

            float windowStart = reactionDelaySeconds + GetGoldenWindowEntrySeconds(spec, goldenMin);
            float windowEnd = reactionDelaySeconds + GetGoldenWindowExitSeconds(spec, goldenMax);

            float overlapStart = Math.Max(0f, windowStart);
            float overlapEnd = Math.Min(telegraphDurationSeconds, windowEnd);
            return Math.Max(0f, overlapEnd - overlapStart);
        }

        private static float GetPostReleaseTimeForMaturity(EffortSpec spec, float targetMaturity)
        {
            if (targetMaturity <= spec.InitialMaturity)
            {
                return 0f;
            }

            if (targetMaturity >= 1f)
            {
                return spec.PostReleaseDetonationSeconds;
            }

            float remainingFraction = 1f - spec.InitialMaturity;
            if (remainingFraction <= 0f)
            {
                return 0f;
            }

            return spec.PostReleaseDetonationSeconds * ((targetMaturity - spec.InitialMaturity) / remainingFraction);
        }

        private static void EnsureDefinedSpec(EffortSpec spec)
        {
            if (spec == null)
            {
                throw new ArgumentNullException(nameof(spec));
            }

            if (!spec.HasDefinedTiming)
            {
                throw new InvalidOperationException("Timing is not yet defined for effort tier: " + spec.Tier);
            }
        }
    }
}
