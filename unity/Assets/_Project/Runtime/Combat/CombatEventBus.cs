using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    public enum DamagePopKind
    {
        Normal = 0,
        Skill = 1,
        GoldenHandoff = 2,
        NaturalDetonation = 3,
        MeleeFinisher = 4,
        BurstQ = 5,
        PlayerHit = 6
    }

    public enum BossCombatState
    {
        IdleMove = 0,
        RedSlamTelegraph = 1,
        GoldChargeTelegraph = 2,
        BlinkDash = 3,
        Broken = 4,
        Defeated = 5
    }

    public struct BossTelemetrySnapshot
    {
        public BossCombatState State;
        public BossBreakKind BreakKind;
        public float StateProgress;
        public float StateRemainingSeconds;
        public int CurrentHp;
        public int MaxHp;
        public float CurrentToughness;
        public float MaxToughness;
        public float GoldTelegraphDurationSeconds;
    }

    public enum CombatStrikeAudioKind
    {
        MeleeWhooshLight = 0,
        MeleeWhooshHeavy = 1,
        WaterCastWhoosh = 2,
        MeleeHitLight = 3,
        MeleeHitMedium = 4,
        MeleeHitHeavy = 5,
        WaterHitLight = 6,
        WaterHitHeavy = 7
    }

    /// <summary>
    /// Strongly-typed combat event bus decoupling CombatEncounterController, Boss, VFX, Dialogue, and HUD.
    /// </summary>
    public sealed class CombatEventBus : MonoBehaviour
    {
        public event Action<int, int> TokenChanged;
        public event Action<ContextPayload> EligiblePayloadChanged;
        public event Action<HandoffResult, int> HandoffExecuted;
        public event Action<int> PerfectDodgeTriggered;
        public event Action<BossTelemetrySnapshot> BossTelemetryUpdated;
        public event Action<Vector3, int, DamagePopKind> DamagePopRequested;
        public event Action<DialogueLine> DialogueLineRequested;
        public event Action<string> StatusBannerRequested;
        public event Action<bool, DialogueContext> EncounterEnded;
        public event Action<CombatStrikeAudioKind> StrikeAudioRequested;
        public event Action<string> SkillCastSucceeded;

        public void PublishTokenChanged(int current, int max) => TokenChanged?.Invoke(current, max);
        public void PublishEligiblePayloadChanged(ContextPayload payload) => EligiblePayloadChanged?.Invoke(payload);
        public void PublishHandoffExecuted(HandoffResult result, int damage) => HandoffExecuted?.Invoke(result, damage);
        public void PublishPerfectDodge(int tokenGain) => PerfectDodgeTriggered?.Invoke(tokenGain);
        public void PublishBossTelemetry(in BossTelemetrySnapshot snapshot) => BossTelemetryUpdated?.Invoke(snapshot);
        public void PublishDamagePop(Vector3 worldPos, int amount, DamagePopKind kind) => DamagePopRequested?.Invoke(worldPos, amount, kind);
        public void PublishDialogueLine(DialogueLine line) => DialogueLineRequested?.Invoke(line);
        public void PublishStatusBanner(string text) => StatusBannerRequested?.Invoke(text);
        public void PublishEncounterEnded(bool playerWon, in DialogueContext stats) => EncounterEnded?.Invoke(playerWon, stats);
        public void PublishStrikeAudio(CombatStrikeAudioKind kind) => StrikeAudioRequested?.Invoke(kind);
        public void PublishSkillCastSucceeded(string skillTag) => SkillCastSucceeded?.Invoke(skillTag);
    }
}
