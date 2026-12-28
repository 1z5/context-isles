using System;
using System.Collections.Generic;

namespace ContextIsles.Domain.Progression
{
    public enum ExpeditionPhase
    {
        CampCasual = 0,
        TideActive = 1,
        Settled = 2
    }

    public enum ExpeditionOutcome
    {
        None = 0,
        Victory = 1,
        Defeat = 2,
        Abandoned = 3
    }

    public static class ExpeditionNodeIds
    {
        public const string MeadowPack = "node_meadow";
        public const string RuinsElite = "node_ruins_elite";
        public const string TowerShrine = "node_tower_shrine";
        public const string SummitBoss = "node_summit_boss";
    }

    public sealed class ExpeditionSettlement
    {
        public ExpeditionSettlement(
            string expeditionId,
            ExpeditionOutcome outcome,
            int rawCrystals,
            int awardedCrystals,
            bool unlockedBridge,
            bool unlockedBossMonument,
            int maxSingleHit,
            int goldenHandoffCount,
            int perfectDodgeCount,
            float elapsedSeconds,
            int activeModCount,
            int goldInterruptCount = 0,
            int totalHandoffCount = 0,
            string topModId = "",
            int topModTriggerCount = 0)
        {
            ExpeditionId = expeditionId;
            Outcome = outcome;
            RawCrystals = rawCrystals;
            AwardedCrystals = awardedCrystals;
            UnlockedBridge = unlockedBridge;
            UnlockedBossMonument = unlockedBossMonument;
            MaxSingleHit = maxSingleHit;
            GoldenHandoffCount = goldenHandoffCount;
            PerfectDodgeCount = perfectDodgeCount;
            ElapsedSeconds = elapsedSeconds;
            ActiveModCount = activeModCount;
            GoldInterruptCount = goldInterruptCount;
            TotalHandoffCount = totalHandoffCount;
            TopModId = topModId ?? string.Empty;
            TopModTriggerCount = Math.Max(0, topModTriggerCount);
        }

        public string ExpeditionId { get; }
        public ExpeditionOutcome Outcome { get; }
        public int RawCrystals { get; }
        public int AwardedCrystals { get; }
        public bool UnlockedBridge { get; }
        public bool UnlockedBossMonument { get; }
        public int MaxSingleHit { get; }
        public int GoldenHandoffCount { get; }
        public int PerfectDodgeCount { get; }
        public float ElapsedSeconds { get; }
        public int ActiveModCount { get; }
        public int GoldInterruptCount { get; }
        public int TotalHandoffCount { get; }
        public string TopModId { get; }
        public int TopModTriggerCount { get; }
    }

    /// <summary>
    /// Pure state machine for the M2 Camp <-> Compute Tide expedition loop (docs/03 §二 & §五).
    /// Enforces crystal retention rules: Victory 100%, Defeat 50% (+ elite bridge unlock kept), Abandon 0%.
    /// </summary>
    public sealed class ExpeditionRunState
    {
        private readonly HashSet<string> _clearedNodes = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _modTriggerCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        public ExpeditionPhase Phase { get; private set; } = ExpeditionPhase.CampCasual;
        public string ExpeditionId { get; private set; } = string.Empty;
        public PromptModStack Mods { get; } = new PromptModStack();
        public int RawCrystals { get; private set; }
        public bool DefeatedRuinElite { get; private set; }
        public bool DefeatedBoss { get; private set; }
        public int MaxSingleHit { get; private set; }
        public int GoldenHandoffCount { get; private set; }
        public int GoldInterruptCount { get; private set; }
        public int TotalHandoffCount { get; private set; }
        public int PerfectDodgeCount { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public ExpeditionSettlement LastSettlement { get; private set; }

        public bool IsNodeCleared(string nodeId) => !string.IsNullOrEmpty(nodeId) && _clearedNodes.Contains(nodeId);
        public int ClearedNodeCount => _clearedNodes.Count;

        public void StartExpedition(string explicitExpeditionId = null)
        {
            Phase = ExpeditionPhase.TideActive;
            ExpeditionId = string.IsNullOrWhiteSpace(explicitExpeditionId)
                ? Guid.NewGuid().ToString("N")
                : explicitExpeditionId;
            Mods.Clear();
            _clearedNodes.Clear();
            _modTriggerCounts.Clear();
            RawCrystals = 0;
            DefeatedRuinElite = false;
            DefeatedBoss = false;
            MaxSingleHit = 0;
            GoldenHandoffCount = 0;
            GoldInterruptCount = 0;
            TotalHandoffCount = 0;
            PerfectDodgeCount = 0;
            ElapsedSeconds = 0f;
            LastSettlement = null;
        }

        public void AdvanceTime(float scaledDt)
        {
            if (Phase == ExpeditionPhase.TideActive && scaledDt > 0f)
            {
                ElapsedSeconds += scaledDt;
            }
        }

        public bool RecordNodeCleared(string nodeId, int crystalReward)
        {
            if (Phase != ExpeditionPhase.TideActive || string.IsNullOrWhiteSpace(nodeId))
            {
                return false;
            }

            if (!_clearedNodes.Add(nodeId))
            {
                return false;
            }

            if (crystalReward > 0)
            {
                RawCrystals += crystalReward;
            }

            if (string.Equals(nodeId, ExpeditionNodeIds.RuinsElite, StringComparison.Ordinal))
            {
                DefeatedRuinElite = true;
            }
            else if (string.Equals(nodeId, ExpeditionNodeIds.SummitBoss, StringComparison.Ordinal))
            {
                DefeatedBoss = true;
            }

            return true;
        }

        public void RecordDamage(int damage)
        {
            if (damage > MaxSingleHit) MaxSingleHit = damage;
        }

        public void RecordGoldenHandoff() => GoldenHandoffCount++;
        public void RecordGoldInterrupt() => GoldInterruptCount++;
        public void RecordHandoffExecuted() => TotalHandoffCount++;
        public void RecordPerfectDodge() => PerfectDodgeCount++;

        public void RecordModTriggered(string modId)
        {
            if (string.IsNullOrEmpty(modId) || !Mods.HasMod(modId)) return;
            _modTriggerCounts.TryGetValue(modId, out int prev);
            _modTriggerCounts[modId] = prev + 1;
        }

        public void GetTopTriggeredMod(out string modId, out int triggerCount)
        {
            modId = string.Empty;
            triggerCount = 0;
            IReadOnlyList<PromptModDefinition> owned = Mods.ActiveMods;
            for (int i = 0; i < owned.Count; i++)
            {
                string id = owned[i].Id;
                if (_modTriggerCounts.TryGetValue(id, out int count) && count > triggerCount)
                {
                    modId = id;
                    triggerCount = count;
                }
            }
        }

        public ExpeditionSettlement CompleteRun(ExpeditionOutcome outcome)
        {
            if (Phase != ExpeditionPhase.TideActive)
            {
                return LastSettlement;
            }

            int awarded;
            bool unlockBridge;
            bool unlockMonument;
            switch (outcome)
            {
                case ExpeditionOutcome.Victory:
                    awarded = RawCrystals;
                    unlockBridge = DefeatedRuinElite;
                    unlockMonument = DefeatedBoss;
                    break;
                case ExpeditionOutcome.Defeat:
                    awarded = RawCrystals / 2;
                    unlockBridge = DefeatedRuinElite;
                    unlockMonument = false;
                    break;
                default:
                    awarded = 0;
                    unlockBridge = false;
                    unlockMonument = false;
                    break;
            }

            GetTopTriggeredMod(out string topModId, out int topModCount);
            LastSettlement = new ExpeditionSettlement(
                ExpeditionId,
                outcome,
                RawCrystals,
                awarded,
                unlockBridge,
                unlockMonument,
                MaxSingleHit,
                GoldenHandoffCount,
                PerfectDodgeCount,
                ElapsedSeconds,
                Mods.Count,
                GoldInterruptCount,
                TotalHandoffCount,
                topModId,
                topModCount);
            Phase = ExpeditionPhase.Settled;
            return LastSettlement;
        }

        public void ReturnToCamp()
        {
            Phase = ExpeditionPhase.CampCasual;
            Mods.Clear();
            _clearedNodes.Clear();
            _modTriggerCounts.Clear();
        }
    }
}
