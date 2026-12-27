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
            int activeModCount)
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
    }

    /// <summary>
    /// Pure state machine for the M2 Camp <-> Compute Tide expedition loop (docs/03 §二 & §五).
    /// Enforces crystal retention rules: Victory 100%, Defeat 50% (+ elite bridge unlock kept), Abandon 0%.
    /// </summary>
    public sealed class ExpeditionRunState
    {
        private readonly HashSet<string> _clearedNodes = new HashSet<string>(StringComparer.Ordinal);

        public ExpeditionPhase Phase { get; private set; } = ExpeditionPhase.CampCasual;
        public string ExpeditionId { get; private set; } = string.Empty;
        public PromptModStack Mods { get; } = new PromptModStack();
        public int RawCrystals { get; private set; }
        public bool DefeatedRuinElite { get; private set; }
        public bool DefeatedBoss { get; private set; }
        public int MaxSingleHit { get; private set; }
        public int GoldenHandoffCount { get; private set; }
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
            RawCrystals = 0;
            DefeatedRuinElite = false;
            DefeatedBoss = false;
            MaxSingleHit = 0;
            GoldenHandoffCount = 0;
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
        public void RecordPerfectDodge() => PerfectDodgeCount++;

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
                Mods.Count);
            Phase = ExpeditionPhase.Settled;
            return LastSettlement;
        }

        public void ReturnToCamp()
        {
            Phase = ExpeditionPhase.CampCasual;
            Mods.Clear();
            _clearedNodes.Clear();
        }
    }
}
