using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class M1CombatAndDialogueTests
    {
        [Test]
        public void DamageHierarchy_PreventsLowHandoffDegeneracyAndRewardsNaturalCharge()
        {
            int lowNormal = CombatDamageCalculator.ComputeRefactorDetonateDamage(EffortTier.Low, 0.5f, isGolden: false, isBossBroken: false);
            int lowGolden = CombatDamageCalculator.ComputeRefactorDetonateDamage(EffortTier.Low, 0.75f, isGolden: true, isBossBroken: false);
            int medGolden = CombatDamageCalculator.ComputeRefactorDetonateDamage(EffortTier.Medium, 0.75f, isGolden: true, isBossBroken: false);
            int medNaturalFullFocus = CombatDamageCalculator.ComputeNaturalOrbDetonationDamage(EffortTier.Medium, chainFocusStacks: 3, isBossBroken: false);

            Assert.That(lowGolden, Is.GreaterThan(lowNormal));
            Assert.That(medGolden, Is.GreaterThan(lowGolden + 120), "Medium golden handoff must significantly out-damage Low to prevent Low->R->Q spam.");
            Assert.That(medNaturalFullFocus, Is.GreaterThan(medGolden), "Natural full-focus detonation must remain highest single-hit ceiling.");

            int normalQ = CombatDamageCalculator.ComputeBurstQDamage("claude", isBossBroken: false);
            int brokenQ = CombatDamageCalculator.ComputeBurstQDamage("claude", isBossBroken: true);
            Assert.That(brokenQ, Is.EqualTo((int)(normalQ * CombatDamageCalculator.BossBreakMultiplier)));
        }

        [Test]
        public void ClaudeMarkSpec_MatchesDoc01EffortScaling()
        {
            Assert.That(CombatDamageCalculator.GetClaudeMarkSpec(EffortTier.Low).InitialStacks, Is.EqualTo(1));
            Assert.That(CombatDamageCalculator.GetClaudeMarkSpec(EffortTier.Medium).InitialStacks, Is.EqualTo(2));
            ClaudeMarkSpec high = CombatDamageCalculator.GetClaudeMarkSpec(EffortTier.High);
            Assert.That(high.InitialStacks, Is.EqualTo(3));
            Assert.That(high.DurationSeconds, Is.EqualTo(8.0f).Within(0.001f));
        }

        [Test]
        public void LocalPresetDialogueProvider_EnforcesCooldownsAndInterpolatesStats()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);
            var ctx = new DialogueContext
            {
                ActiveCharacterId = "claude",
                ExecutorCharacterId = "claude",
                MaxSingleHit = 660,
                GoldenHandoffCount = 3,
                PerfectDodgeCount = 2,
                ClearSeconds = 42.5f
            };

            DialogueLine first = provider.TryProduceLine(DialogueTrigger.GoldenHandoff, ctx, 10.0d);
            Assert.That(first, Is.Not.Null);
            Assert.That(first.Text, Is.Not.Empty);

            // Within 8s cooldown -> suppressed.
            Assert.That(provider.TryProduceLine(DialogueTrigger.GoldenHandoff, ctx, 14.0d), Is.Null);

            // After cooldown -> allowed and rotates template.
            DialogueLine second = provider.TryProduceLine(DialogueTrigger.GoldenHandoff, ctx, 19.0d);
            Assert.That(second, Is.Not.Null);
            Assert.That(second.Text, Is.Not.EqualTo(first.Text));

            // BossDefeated always fires with stat interpolation.
            DialogueLine victory = provider.TryProduceLine(DialogueTrigger.BossDefeated, ctx, 20.0d);
            Assert.That(victory, Is.Not.Null);
            Assert.That(victory.Text, Does.Contain("660"));
            Assert.That(victory.Text, Does.Contain("3"));
        }

        [Test]
        public void TokenPool_ResetToBaseline_DiscardsCarryOver_WhileEncounterResetKeepsIt()
        {
            var carryOver = new TokenPool();
            carryOver.GainFromNormalSwing(3);
            carryOver.GainFromNormalSwing(3);
            Assert.That(carryOver.Current, Is.EqualTo(70));
            carryOver.ResetForNewEncounter();
            Assert.That(carryOver.Current, Is.EqualTo(70), "Encounter reset keeps above-baseline Token (expedition carry-over).");

            var practice = new TokenPool();
            practice.GainFromNormalSwing(3);
            Assert.That(practice.TryGainFromPerfectDodge(7), Is.True);
            practice.ResetToBaseline();
            Assert.That(practice.Current, Is.EqualTo(CombatBalanceDefaults.DefaultStartToken));
            Assert.That(practice.TryGainFromPerfectDodge(7), Is.True, "Hard reset must also clear the perfect-dodge ledger.");

            var drained = new TokenPool();
            Assert.That(drained.TrySpend(45), Is.True);
            drained.ResetToBaseline();
            Assert.That(drained.Current, Is.EqualTo(CombatBalanceDefaults.DefaultStartToken));
        }

        [Test]
        public void LocalPresetDialogueProvider_RespectsProbabilityGate()
        {
            var neverLowProb = new LocalPresetDialogueProvider(() => 0.99d);
            var ctx = new DialogueContext();

            // CharacterSwitch has 0.55 probability -> blocked when rng = 0.99.
            Assert.That(neverLowProb.TryProduceLine(DialogueTrigger.CharacterSwitch, ctx, 5.0d), Is.Null);
            // GoldenHandoff has 1.0 probability -> always passes.
            Assert.That(neverLowProb.TryProduceLine(DialogueTrigger.GoldenHandoff, ctx, 5.0d), Is.Not.Null);
        }
    }
}
