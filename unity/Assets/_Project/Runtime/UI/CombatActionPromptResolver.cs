using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.UI
{
    public struct CombatPromptInput
    {
        public string ActiveCharacterId;
        public ContextPayload EligiblePayload;
        public int TokenCurrent;
        public int SkillETokenCost;
        public int BurstQTokenCost;
        public bool BurstQReady;
        public bool TargetInGoldTelegraph;
        public bool TargetIsBoss;
        public bool TargetBroken;
        public BossBreakKind TargetBreakKind;
        public float BreakRemainingSeconds;
        public float GoldRemainingSeconds;
        public float TargetDistanceMeters;
        public bool IsHoldingSkillE;
        public EffortTier PreviewHoldEffortTier;
        public int GoldenHandoffTotalTokenGain;
        public float GoldenWindowMin;
        public float GoldenWindowMax;
        public int CollapsibleFieldZoneTargets;
    }

    public readonly struct CombatPromptOutput
    {
        public readonly string TopActionText;
        public readonly string BottomActionText;
        public readonly bool HighlightsInterruptR;

        public CombatPromptOutput(string topActionText, string bottomActionText, bool highlightsInterruptR)
        {
            TopActionText = topActionText ?? string.Empty;
            BottomActionText = bottomActionText ?? string.Empty;
            HighlightsInterruptR = highlightsInterruptR;
        }
    }

    /// <summary>Pure read-only combat prompt resolver shared by Boss bar, Elite callout, and bottom HUD.</summary>
    public static class CombatActionPromptResolver
    {
        public const float DeepSeekGoldInterruptMinSeconds = 0.55f;
        public const float ClaudeGoldInterruptMinSeconds = 0.70f;

        public static CombatPromptOutput Resolve(
            in CombatPromptInput input,
            float targetDistanceMeters,
            int skillEMinCost = 15,
            int burstQCost = CombatBalanceDefaults.BurstQTokenCost)
        {
            CombatPromptInput copy = input;
            copy.TargetDistanceMeters = targetDistanceMeters;
            copy.SkillETokenCost = skillEMinCost;
            copy.BurstQTokenCost = burstQCost;
            return Resolve(in copy);
        }

        public static CombatPromptOutput Resolve(in CombatPromptInput input)
        {
            bool isDeepSeek = string.Equals(input.ActiveCharacterId, CharacterIds.DeepSeek, StringComparison.Ordinal);
            bool hasInterruptOrb = input.EligiblePayload != null
                && input.EligiblePayload.IsActive
                && input.EligiblePayload.Type == PayloadType.ChargeOrb;

            int orbCost = input.SkillETokenCost > 0 ? input.SkillETokenCost : CombatBalanceDefaults.DeepSeekLow.TokenCost;
            int burstCost = input.BurstQTokenCost > 0 ? input.BurstQTokenCost : CombatBalanceDefaults.BurstQTokenCost;
            bool canAffordE = input.TokenCurrent >= orbCost;

            if (input.TargetInGoldTelegraph)
            {
                string prefix = input.TargetIsBoss
                    ? $"金光蓄力 {Mathf.Max(0f, input.GoldRemainingSeconds):F1}s — "
                    : "精英金光蓄力 — ";

                if (hasInterruptOrb)
                {
                    const string action = "[R] 接力打断金光";
                    float gMin = input.GoldenWindowMin > 0f ? input.GoldenWindowMin : CombatBalanceDefaults.GoldenWindowMin;
                    float gMax = input.GoldenWindowMax > gMin ? input.GoldenWindowMax : CombatBalanceDefaults.GoldenWindowMax;
                    bool golden = input.EligiblePayload.IsInGoldenWindow(gMin, gMax);
                    string bottom = golden
                        ? $"★ 黄金窗 ({input.EligiblePayload.Maturity * 100f:F0}%) — {action}"
                        : $"水核就绪 — {action}";
                    return new CombatPromptOutput(prefix + action, bottom, highlightsInterruptR: true);
                }

                if (isDeepSeek && canAffordE && input.GoldRemainingSeconds >= DeepSeekGoldInterruptMinSeconds)
                {
                    const string action = "[E] 铺水核 → [R] 打断金光";
                    string bottom = input.IsHoldingSkillE
                        ? $"长按 [E] 思考强度: [{input.PreviewHoldEffortTier}]（松手铺核）"
                        : action;
                    return new CombatPromptOutput(prefix + action, bottom, highlightsInterruptR: false);
                }

                if (!isDeepSeek && canAffordE && input.GoldRemainingSeconds >= ClaudeGoldInterruptMinSeconds)
                {
                    const string action = "[1] 切蓝鲸娘 → [E] 铺水核 → [R] 打断";
                    return new CombatPromptOutput(prefix + action, action, highlightsInterruptR: false);
                }

                string evade = input.TargetIsBoss ? "躲柱后掩体 / [Shift] 闪避" : "[Shift] 闪避避险";
                return new CombatPromptOutput(prefix + evade, evade, highlightsInterruptR: false);
            }

            string normalBottom = ResolveNormalBottomPrompt(input, isDeepSeek, canAffordE);

            if (input.TargetBroken)
            {
                bool isOverload = input.TargetBreakKind == BossBreakKind.OverloadBreak;
                string breakHeader = input.BreakRemainingSeconds > 0.01f
                    ? (isOverload ? $"过载破防 {input.BreakRemainingSeconds:F1}s" : $"破防 {input.BreakRemainingSeconds:F1}s")
                    : (isOverload ? "过载破防" : "破防");
                bool canCastQ = input.TokenCurrent >= burstCost && input.BurstQReady;
                string breakAdvice;
                if (canCastQ)
                {
                    bool claudeQOutOfRange = !isDeepSeek && input.TargetDistanceMeters > CombatActionExecutor.ClaudeBurstMaxRange;
                    breakAdvice = claudeQOutOfRange ? "靠近再放 [Q]" : "按 [Q] 爆发输出！";
                }
                else
                {
                    breakAdvice = canAffordE ? "趁破防普攻 / [E] 追击" : "趁破防普攻回 Token";
                }

                return new CombatPromptOutput($"★ {breakHeader} — {breakAdvice}", normalBottom, highlightsInterruptR: false);
            }

            return new CombatPromptOutput(string.Empty, normalBottom, highlightsInterruptR: false);
        }

        private static string ResolveNormalBottomPrompt(in CombatPromptInput input, bool isDeepSeek, bool canAffordE)
        {
            ContextPayload payload = input.EligiblePayload;
            if (payload != null && payload.IsActive)
            {
                if (payload.Type == PayloadType.ChargeOrb)
                {
                    float gMin = input.GoldenWindowMin > 0f ? input.GoldenWindowMin : CombatBalanceDefaults.GoldenWindowMin;
                    float gMax = input.GoldenWindowMax > gMin ? input.GoldenWindowMax : CombatBalanceDefaults.GoldenWindowMax;
                    bool golden = payload.IsInGoldenWindow(gMin, gMax);
                    int gain = input.GoldenHandoffTotalTokenGain > 0
                        ? input.GoldenHandoffTotalTokenGain
                        : CombatBalanceDefaults.GoldenHandoffTokenGain;
                    return golden
                        ? $"★ 黄金窗 ({payload.Maturity * 100f:F0}%) — 按 [R] 接力 (+{gain} Token)"
                        : $"水核 {payload.Maturity * 100f:F0}% — 按 [R] 接力";
                }

                if (payload.Type == PayloadType.TargetMark)
                {
                    return payload.RecordedHits >= payload.MaxRecordedHits
                        ? $"★ 断点满层 ({payload.RecordedHits}/{payload.MaxRecordedHits}) — 近战终结 或 按 [R] 接力"
                        : $"断点标记 ({payload.RecordedHits}/{payload.MaxRecordedHits}) — 普攻叠层 或 按 [R] 接力";
                }

                if (input.CollapsibleFieldZoneTargets <= 0 && !canAffordE)
                {
                    return "DeepSeek 领域生效中（圈内无目标 · 普攻回 Token）";
                }

                return CombatHudController.FormatFieldZonePrompt(input.CollapsibleFieldZoneTargets);
            }

            if (input.IsHoldingSkillE)
            {
                return $"长按 [E] 思考强度: [{input.PreviewHoldEffortTier}]（松手释放 / 闪避取消）";
            }

            if (!canAffordE)
            {
                return "普攻回 Token";
            }

            return isDeepSeek ? "按 [E] 铺水核" : "按 [E] 挂断点标记";
        }
    }
}
