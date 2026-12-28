using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;

namespace ContextIsles.Domain.Progression
{
    public enum PromptModArchetype
    {
        RapidRefactor = 0,
        AbyssalWhale = 1,
        HomingBarrage = 2
    }

    public static class PromptModIds
    {
        public const string WideGoldenWindow = "wide_golden_window";
        public const string EchoRefactorBlades = "echo_refactor_blades";
        public const string DeepChainFocus = "deep_chain_focus";
        public const string WhaleRefundCore = "whale_refund_core";
        public const string DoubleBreakpoint = "double_breakpoint";
        public const string PerfectDodgeMark = "perfect_dodge_mark";
    }

    public sealed class PromptModDefinition
    {
        public PromptModDefinition(
            string id,
            string displayName,
            PromptModArchetype archetype,
            string archetypeLabel,
            string description)
        {
            Id = id;
            DisplayName = displayName;
            Archetype = archetype;
            ArchetypeLabel = archetypeLabel;
            Description = description;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public PromptModArchetype Archetype { get; }
        public string ArchetypeLabel { get; }
        public string Description { get; }
    }

    /// <summary>
    /// M2 v0.0.5 core catalog of 6 mechanic-changing Prompt Mods (2 per archetype from docs/03 §三).
    /// Zero flat "+5% ATK" fillers; every mod visibly changes timing, resource flow, or skill behavior.
    /// </summary>
    public static class PromptModCatalog
    {
        private static readonly PromptModDefinition[] AllMods =
        {
            new PromptModDefinition(
                PromptModIds.WideGoldenWindow,
                "黄金拓宽器",
                PromptModArchetype.RapidRefactor,
                "极速重构流",
                "操作：蓝鲸按 E 铺核 → 等黄圈再按 R。黄金窗拓宽至 50%～95%，命中额外返 +10 Token"),
            new PromptModDefinition(
                PromptModIds.EchoRefactorBlades,
                "双生重构剑气",
                PromptModArchetype.RapidRefactor,
                "极速重构流",
                "操作：按 R 瞬移重构后贴脸连斩。追加 2 道延迟剑气（+45% 额外伤害），登场移速短时激增"),
            new PromptModDefinition(
                PromptModIds.DeepChainFocus,
                "深度思维链",
                PromptModArchetype.AbyssalWhale,
                "深渊巨鲸流",
                "操作：蓝鲸 E 后连按普攻攒专注。专注上限升至 5 层（自然爆最高 +75%），蓄力耗时 -20%"),
            new PromptModDefinition(
                PromptModIds.WhaleRefundCore,
                "回流鲸核",
                PromptModArchetype.AbyssalWhale,
                "深渊巨鲸流",
                "操作：蓝鲸 E 放水核后等它自爆。命中敌人返还 +20 Token（单核限一次）并追加双段溅射"),
            new PromptModDefinition(
                PromptModIds.DoubleBreakpoint,
                "双倍断点",
                PromptModArchetype.HomingBarrage,
                "追踪弹幕流",
                "操作：Claude 按 E 后连斩叠层再按 R。每刀叠 2 层、上限 10 层（10 发导弹或超高近战终结）"),
            new PromptModDefinition(
                PromptModIds.PerfectDodgeMark,
                "极限断点闪避",
                PromptModArchetype.HomingBarrage,
                "追踪弹幕流",
                "操作：红光瞬间按 Shift/右键极限闪避。自动给周围挂 2 层被动断点（不抢接力），导弹伤害 +30%")
        };

        public static IReadOnlyList<PromptModDefinition> All => AllMods;

        public static PromptModDefinition GetById(string id)
        {
            for (int i = 0; i < AllMods.Length; i++)
            {
                if (string.Equals(AllMods[i].Id, id, StringComparison.Ordinal))
                {
                    return AllMods[i];
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Active in-run Prompt Mod stack for an expedition: drafts 3 distinct unowned mods and exposes
    /// pure derived combat rule modifiers to Domain and Unity bridges.
    /// </summary>
    public sealed class PromptModStack
    {
        private readonly List<PromptModDefinition> _active = new List<PromptModDefinition>();
        private readonly HashSet<string> _activeIds = new HashSet<string>(StringComparer.Ordinal);

        public IReadOnlyList<PromptModDefinition> ActiveMods => _active;
        public int Count => _active.Count;

        public bool HasMod(string modId) => !string.IsNullOrEmpty(modId) && _activeIds.Contains(modId);

        public bool AddMod(string modId)
        {
            PromptModDefinition def = PromptModCatalog.GetById(modId);
            if (def == null || !_activeIds.Add(def.Id))
            {
                return false;
            }

            _active.Add(def);
            return true;
        }

        public void Clear()
        {
            _active.Clear();
            _activeIds.Clear();
        }

        public List<PromptModDefinition> DraftChoices(int desiredCount = 3, Func<int, int> nextRandomInt = null)
        {
            var pool = new List<PromptModDefinition>();
            IReadOnlyList<PromptModDefinition> all = PromptModCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (!_activeIds.Contains(all[i].Id))
                {
                    pool.Add(all[i]);
                }
            }

            Func<int, int> rng = nextRandomInt;
            if (rng == null)
            {
                var random = new Random();
                rng = max => random.Next(max);
            }

            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = Math.Abs(rng(i + 1)) % (i + 1);
                PromptModDefinition tmp = pool[i];
                pool[i] = pool[j];
                pool[j] = tmp;
            }

            int take = Math.Min(Math.Max(0, desiredCount), pool.Count);
            var result = new List<PromptModDefinition>(take);
            var usedArchetypes = new HashSet<PromptModArchetype>();

            // First pass: prefer distinct archetypes so a 3-choice draft naturally surfaces diverse build paths.
            for (int i = 0; i < pool.Count && result.Count < take; i++)
            {
                if (usedArchetypes.Add(pool[i].Archetype))
                {
                    result.Add(pool[i]);
                }
            }

            // Second pass: fill any remaining slots if fewer than desiredCount archetypes remain unowned.
            for (int i = 0; i < pool.Count && result.Count < take; i++)
            {
                if (!result.Contains(pool[i]))
                {
                    result.Add(pool[i]);
                }
            }

            return result;
        }

        public float GoldenWindowMin => HasMod(PromptModIds.WideGoldenWindow) ? 0.50f : CombatBalanceDefaults.GoldenWindowMin;
        public float GoldenWindowMax => HasMod(PromptModIds.WideGoldenWindow) ? 0.95f : CombatBalanceDefaults.GoldenWindowMax;
        public int GoldenHandoffExtraHitRefund => HasMod(PromptModIds.WideGoldenWindow) ? 10 : 0;
        public bool HasEchoRefactorBlades => HasMod(PromptModIds.EchoRefactorBlades);
        public int MaxChainFocusStacks => HasMod(PromptModIds.DeepChainFocus) ? 5 : CombatDamageCalculator.MaxChainFocusStacks;
        public float OrbDurationMultiplier => HasMod(PromptModIds.DeepChainFocus) ? 0.80f : 1.0f;
        public int NaturalOrbHitRefund => HasMod(PromptModIds.WhaleRefundCore) ? 20 : 0;
        public bool HasWhaleBonusSplash => HasMod(PromptModIds.WhaleRefundCore);
        public int MarkStacksPerHit => HasMod(PromptModIds.DoubleBreakpoint) ? 2 : 1;
        public int MarkMaxStacks => HasMod(PromptModIds.DoubleBreakpoint) ? 10 : CombatBalanceDefaults.DefaultMarkMaxStacks;
        public bool HasPerfectDodgePassiveMark => HasMod(PromptModIds.PerfectDodgeMark);
        public float HomingMissileDamageMultiplier => HasMod(PromptModIds.PerfectDodgeMark) ? 1.30f : 1.0f;
    }
}
