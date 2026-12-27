using System;

namespace ContextIsles.Domain.Combat
{
    public sealed class ClaudeMarkSpec
    {
        public ClaudeMarkSpec(EffortTier tier, float holdSeconds, int tokenCost, int initialStacks, float durationSeconds)
        {
            Tier = tier;
            HoldSeconds = holdSeconds;
            TokenCost = tokenCost;
            InitialStacks = initialStacks;
            DurationSeconds = durationSeconds;
        }

        public EffortTier Tier { get; }
        public float HoldSeconds { get; }
        public int TokenCost { get; }
        public int InitialStacks { get; }
        public float DurationSeconds { get; }
    }

    public enum BossBreakKind
    {
        None = 0,
        Stagger = 1,
        OverloadBreak = 2
    }

    /// <summary>
    /// Pure M1 damage, toughness, and effort-tier scaling rules aligned with docs/01 v1.7.
    /// Differentiates regular toughness Stagger (2.5s / 1.25x) from Gold Charge OverloadBreak (5.0s / 1.55x),
    /// and separates Low (emergency interrupt) vs Medium (primary golden burst) vs Natural Full Charge.
    /// </summary>
    public static class CombatDamageCalculator
    {
        public const float StaggerBreakMultiplier = 1.25f;
        public const float OverloadBreakMultiplier = 1.55f;
        public const float BossBreakMultiplier = OverloadBreakMultiplier;
        public const int MaxChainFocusStacks = 3;
        public const float ChainFocusBonusPerStack = 0.15f; // up to +45% on natural orb detonation

        public static readonly ClaudeMarkSpec ClaudeLow = new ClaudeMarkSpec(EffortTier.Low, 0.0f, 15, 1, 6.0f);
        public static readonly ClaudeMarkSpec ClaudeMedium = new ClaudeMarkSpec(EffortTier.Medium, 0.45f, 25, 2, 6.0f);
        public static readonly ClaudeMarkSpec ClaudeHigh = new ClaudeMarkSpec(EffortTier.High, 1.0f, 40, 3, 8.0f);

        public static float GetBreakMultiplier(BossBreakKind breakKind)
        {
            switch (breakKind)
            {
                case BossBreakKind.Stagger: return StaggerBreakMultiplier;
                case BossBreakKind.OverloadBreak: return OverloadBreakMultiplier;
                default: return 1.0f;
            }
        }

        public static ClaudeMarkSpec GetClaudeMarkSpec(EffortTier tier)
        {
            switch (tier)
            {
                case EffortTier.Low:
                    return ClaudeLow;
                case EffortTier.Medium:
                    return ClaudeMedium;
                case EffortTier.High:
                case EffortTier.Max:
                    return ClaudeHigh;
                default:
                    throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown effort tier.");
            }
        }

        public static int ComputeNormalSwingDamage(string characterId, int swingIndex, bool isBossBroken)
            => ComputeNormalSwingDamage(characterId, swingIndex, isBossBroken ? BossBreakKind.OverloadBreak : BossBreakKind.None);

        public static int ComputeNormalSwingDamage(string characterId, int swingIndex, BossBreakKind breakKind)
        {
            float baseDmg;
            bool isClaude = string.Equals(characterId, CharacterIds.Claude, StringComparison.Ordinal);
            switch (swingIndex)
            {
                case 1:
                    baseDmg = isClaude ? 52f : 38f;
                    break;
                case 2:
                    baseDmg = isClaude ? 60f : 44f;
                    break;
                case 3:
                    baseDmg = isClaude ? 92f : 68f;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(swingIndex), swingIndex, "Swing index must be 1, 2, or 3.");
            }

            return ApplyBreakMultiplier(baseDmg, breakKind);
        }

        public static float ComputeNormalSwingToughness(int swingIndex)
        {
            switch (swingIndex)
            {
                case 1: return 6f;
                case 2: return 7f;
                case 3: return 13f;
                default: return 6f;
            }
        }

        public static int ComputeClaudeSkillDashDamage(EffortTier tier, bool isBossBroken)
            => ComputeClaudeSkillDashDamage(tier, isBossBroken ? BossBreakKind.OverloadBreak : BossBreakKind.None);

        public static int ComputeClaudeSkillDashDamage(EffortTier tier, BossBreakKind breakKind)
        {
            float baseDmg;
            switch (tier)
            {
                case EffortTier.Low: baseDmg = 65f; break;
                case EffortTier.Medium: baseDmg = 95f; break;
                case EffortTier.High:
                case EffortTier.Max: baseDmg = 135f; break;
                default: baseDmg = 65f; break;
            }

            return ApplyBreakMultiplier(baseDmg, breakKind);
        }

        public static int ComputeNaturalOrbDetonationDamage(EffortTier tier, int chainFocusStacks, bool isBossBroken)
            => ComputeNaturalOrbDetonationDamage(tier, chainFocusStacks, isBossBroken ? BossBreakKind.OverloadBreak : BossBreakKind.None, MaxChainFocusStacks);

        public static int ComputeNaturalOrbDetonationDamage(
            EffortTier tier,
            int chainFocusStacks,
            BossBreakKind breakKind,
            int maxChainFocusStacks = MaxChainFocusStacks)
        {
            float baseDmg;
            switch (tier)
            {
                case EffortTier.Low: baseDmg = 190f; break;
                case EffortTier.Medium: baseDmg = 310f; break;
                case EffortTier.High: baseDmg = 460f; break;
                case EffortTier.Max: baseDmg = 620f; break;
                default: baseDmg = 190f; break;
            }

            int cap = Math.Max(0, maxChainFocusStacks);
            int clampedStacks = Math.Max(0, Math.Min(cap, chainFocusStacks));
            float focusMult = 1f + clampedStacks * ChainFocusBonusPerStack;
            return ApplyBreakMultiplier(baseDmg * focusMult, breakKind);
        }

        public static int ComputeRefactorDetonateDamage(EffortTier tier, float maturity, bool isGolden, bool isBossBroken)
            => ComputeRefactorDetonateDamage(tier, maturity, isGolden, isBossBroken ? BossBreakKind.OverloadBreak : BossBreakKind.None);

        public static int ComputeRefactorDetonateDamage(EffortTier tier, float maturity, bool isGolden, BossBreakKind breakKind)
        {
            float clampedMat = Math.Max(0f, Math.Min(1f, maturity));
            float baseDmg;
            float goldenBonus;

            // Low stays notably lower than Medium so players do not degenerate into Low -> R -> Q spam.
            switch (tier)
            {
                case EffortTier.Low:
                    baseDmg = 110f + 45f * clampedMat;
                    goldenBonus = 25f;
                    break;
                case EffortTier.Medium:
                    baseDmg = 185f + 85f * clampedMat;
                    goldenBonus = 95f;
                    break;
                case EffortTier.High:
                    baseDmg = 270f + 120f * clampedMat;
                    goldenBonus = 130f;
                    break;
                case EffortTier.Max:
                    baseDmg = 340f + 150f * clampedMat;
                    goldenBonus = 160f;
                    break;
                default:
                    baseDmg = 110f;
                    goldenBonus = 25f;
                    break;
            }

            float total = baseDmg + (isGolden ? goldenBonus : 0f);
            return ApplyBreakMultiplier(total, breakKind);
        }

        public static int ComputeMarkMeleeFinisherDamage(int stacks, bool isBossBroken)
            => ComputeMarkMeleeFinisherDamage(stacks, isBossBroken ? BossBreakKind.OverloadBreak : BossBreakKind.None);

        public static int ComputeMarkMeleeFinisherDamage(int stacks, BossBreakKind breakKind)
        {
            int clamped = Math.Max(1, stacks);
            // True-damage melee finisher rewards staying on Claude for the (N+1)th hit.
            float baseDmg = 95f + clamped * 36f;
            return ApplyBreakMultiplier(baseDmg, breakKind);
        }

        public static int ComputeHomingMissileDamage(EffortTier tier, bool isBossBroken)
            => ComputeHomingMissileDamage(tier, isBossBroken ? BossBreakKind.OverloadBreak : BossBreakKind.None);

        public static int ComputeHomingMissileDamage(EffortTier tier, BossBreakKind breakKind)
        {
            float perMissile;
            switch (tier)
            {
                case EffortTier.Low: perMissile = 46f; break;
                case EffortTier.Medium: perMissile = 56f; break;
                case EffortTier.High:
                case EffortTier.Max: perMissile = 68f; break;
                default: perMissile = 46f; break;
            }

            return ApplyBreakMultiplier(perMissile, breakKind);
        }

        /// <summary>
        /// Hit-confirmed small Token refund for Claude -> DeepSeek HomingBarrage (docs/01 §六.1: 延迟轰爆并小额回蓝).
        /// Granted at most once per consumed TargetMark payload via <see cref="TokenPool.TryGainFromOrbRefund"/>.
        /// </summary>
        public static int ComputeHomingBarrageTokenRefund(int missileCount)
        {
            int clampedCount = Math.Max(1, missileCount);
            return Math.Min(12, clampedCount * 2);
        }

        public static int ComputeBurstQDamage(string characterId, bool isBossBroken)
            => ComputeBurstQDamage(characterId, isBossBroken ? BossBreakKind.OverloadBreak : BossBreakKind.None);

        public static int ComputeBurstQDamage(string characterId, BossBreakKind breakKind)
        {
            float baseDmg = string.Equals(characterId, CharacterIds.Claude, StringComparison.Ordinal) ? 440f : 420f;
            return ApplyBreakMultiplier(baseDmg, breakKind);
        }

        private static int ApplyBreakMultiplier(float rawDamage, BossBreakKind breakKind)
        {
            float scaled = rawDamage * GetBreakMultiplier(breakKind);
            return (int)Math.Round(scaled, MidpointRounding.AwayFromZero);
        }
    }
}
