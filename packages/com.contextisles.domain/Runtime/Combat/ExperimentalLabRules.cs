using System;

namespace ContextIsles.Domain.Combat
{
    public enum ExperimentalLabMode
    {
        Off = 0,
        DeepThinkSlowMo = 1,
        ContextOverflow = 2,
        AllWithPromptInjection = 3
    }

    /// <summary>
    /// Pure C# rules for the Summit Boss "OOM Hardened Shell" (M3.8):
    /// Reduces un-broken pure normal-attack spam so dodging, skills, and E->R OverloadBreak feel meaningfully rewarding,
    /// while leaving broken phases and skill/handoff bursts at full 100% / 1.55x impact.
    /// </summary>
    public static class BossHardenedShellRules
    {
        public const float UnbrokenNormalDamageMultiplier = 0.45f;
        public const float UnbrokenNormalToughnessMultiplier = 0.35f;

        public static void ApplyToNormalAttack(
            int rawDamage,
            float rawToughness,
            bool shellEnabled,
            bool isTargetBroken,
            out int finalDamage,
            out float finalToughness)
        {
            if (!shellEnabled || isTargetBroken)
            {
                finalDamage = Math.Max(0, rawDamage);
                finalToughness = Math.Max(0f, rawToughness);
                return;
            }

            finalDamage = Math.Max(1, (int)Math.Round(rawDamage * UnbrokenNormalDamageMultiplier, MidpointRounding.AwayFromZero));
            finalToughness = Math.Max(0f, rawToughness * UnbrokenNormalToughnessMultiplier);
        }
    }

    /// <summary>
    /// Experimental Lab mechanic #2: Claude accumulates 25% of damage dealt into a Context Window buffer
    /// (up to 1,200 cap). Once full, her next R handoff or Q burst detonates the entire accumulated damage.
    /// </summary>
    public sealed class ContextOverflowBuffer
    {
        public const int DefaultCapacity = 1200;
        public const float DefaultRatio = 0.25f;
        public const float DecayDelaySeconds = 8.0f;
        public const float DecayPerSecond = 120f;

        private float _stored;
        private float _timeSinceLastHit;

        public ContextOverflowBuffer(int capacity = DefaultCapacity)
        {
            Capacity = Math.Max(100, capacity);
        }

        public int Capacity { get; }
        public int StoredDamage => (int)Math.Round(_stored, MidpointRounding.AwayFromZero);
        public float FillRatio => Math.Max(0f, Math.Min(1f, _stored / Capacity));
        public bool IsReady => StoredDamage >= Capacity;

        public void Reset()
        {
            _stored = 0f;
            _timeSinceLastHit = 0f;
        }

        public void RecordDamageDealt(int dealtDamage)
        {
            if (dealtDamage <= 0) return;
            _stored = Math.Min(Capacity, _stored + dealtDamage * DefaultRatio);
            _timeSinceLastHit = 0f;
        }

        public void TickDecay(float scaledDt)
        {
            if (scaledDt <= 0f || _stored <= 0f) return;
            _timeSinceLastHit += scaledDt;
            if (_timeSinceLastHit < DecayDelaySeconds) return;
            _stored = Math.Max(0f, _stored - DecayPerSecond * scaledDt);
        }

        public bool TryConsumeDetonation(out int bonusDamage)
        {
            if (!IsReady)
            {
                bonusDamage = 0;
                return false;
            }

            bonusDamage = StoredDamage;
            Reset();
            return true;
        }
    }

    /// <summary>
    /// Experimental Lab mechanic #3: Boss hits inject a 4-second "Prompt Pollution" state
    /// flipping skill/burst Token cost and damage output (high-risk 2x cost / 2x damage overclock).
    /// </summary>
    public sealed class PromptInjectionState
    {
        public const float DefaultDurationSeconds = 4.0f;
        public const float CorruptedDamageMultiplier = 2.0f;
        public const int CorruptedCostMultiplier = 2;

        public float RemainingSeconds { get; private set; }
        public bool IsCorrupted => RemainingSeconds > 0f;

        public void Trigger(float durationSeconds = DefaultDurationSeconds)
        {
            RemainingSeconds = Math.Max(RemainingSeconds, Math.Max(0.1f, durationSeconds));
        }

        public void Tick(float scaledDt)
        {
            if (scaledDt <= 0f || RemainingSeconds <= 0f) return;
            RemainingSeconds = Math.Max(0f, RemainingSeconds - scaledDt);
        }

        public void Reset() => RemainingSeconds = 0f;

        public int ScaleSkillCost(int baseCost) => IsCorrupted ? baseCost * CorruptedCostMultiplier : baseCost;
        public int ScaleSkillDamage(int baseDamage)
            => IsCorrupted ? (int)Math.Round(baseDamage * CorruptedDamageMultiplier, MidpointRounding.AwayFromZero) : baseDamage;
    }

    public static class ExperimentalLabCatalog
    {
        public static ExperimentalLabMode NextMode(ExperimentalLabMode current)
            => (ExperimentalLabMode)(((int)current + 1) % 4);

        public static bool UsesDeepThinkSlowMo(ExperimentalLabMode mode)
            => mode == ExperimentalLabMode.DeepThinkSlowMo || mode == ExperimentalLabMode.AllWithPromptInjection;

        public static bool UsesContextOverflow(ExperimentalLabMode mode)
            => mode == ExperimentalLabMode.ContextOverflow || mode == ExperimentalLabMode.AllWithPromptInjection;

        public static bool UsesPromptInjection(ExperimentalLabMode mode)
            => mode == ExperimentalLabMode.AllWithPromptInjection;

        public static string GetDisplayLabel(ExperimentalLabMode mode)
        {
            switch (mode)
            {
                case ExperimentalLabMode.DeepThinkSlowMo:
                    return "实验场：深度思考时间膨胀 (蓝鲸长按 E 慢动作)";
                case ExperimentalLabMode.ContextOverflow:
                    return "实验场：上下文溢出清算 (Claude 攒满 1200 爆发)";
                case ExperimentalLabMode.AllWithPromptInjection:
                    return "实验场：全开 + Boss 提示词注入 (2x 耗蓝 / 2x 伤害)";
                default:
                    return "实验场：关闭 (标准规则)";
            }
        }
    }
}
