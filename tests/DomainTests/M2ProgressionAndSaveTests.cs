using System;
using System.Collections.Generic;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class M2ProgressionAndSaveTests
    {
        [Test]
        public void PromptModStack_DraftsThreeDistinctUnownedModsAcrossFourPicks()
        {
            var stack = new PromptModStack();
            int seed = 17;
            Func<int, int> deterministicRng = max => { seed = (seed * 31 + 7) & 0x7fffffff; return seed % max; };

            // 6 mods total, 4 picks: even the 4th pick must still offer 3 distinct unowned choices (docs/03 §二).
            for (int pick = 0; pick < 4; pick++)
            {
                List<PromptModDefinition> choices = stack.DraftChoices(3, deterministicRng);
                Assert.That(choices.Count, Is.EqualTo(3), $"Pick {pick + 1} should offer 3 distinct choices.");
                var seen = new HashSet<string>();
                for (int i = 0; i < choices.Count; i++)
                {
                    Assert.That(seen.Add(choices[i].Id), Is.True);
                    Assert.That(stack.HasMod(choices[i].Id), Is.False);
                }

                Assert.That(stack.AddMod(choices[0].Id), Is.True);
                Assert.That(stack.AddMod(choices[0].Id), Is.False, "Duplicate mod add must be rejected.");
            }

            Assert.That(stack.Count, Is.EqualTo(4));
        }

        [Test]
        public void PromptMods_ModifyCombatRulesCorrectlyWithoutBreakingAntiExploit()
        {
            var stack = new PromptModStack();
            Assert.That(stack.GoldenWindowMin, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(stack.GoldenWindowMax, Is.EqualTo(0.90f).Within(0.001f));
            Assert.That(stack.MaxChainFocusStacks, Is.EqualTo(3));
            Assert.That(stack.MarkMaxStacks, Is.EqualTo(6));

            stack.AddMod(PromptModIds.WideGoldenWindow);
            stack.AddMod(PromptModIds.DeepChainFocus);
            stack.AddMod(PromptModIds.WhaleRefundCore);
            stack.AddMod(PromptModIds.DoubleBreakpoint);
            stack.AddMod(PromptModIds.PerfectDodgeMark);

            Assert.That(stack.GoldenWindowMin, Is.EqualTo(0.50f).Within(0.001f));
            Assert.That(stack.GoldenWindowMax, Is.EqualTo(0.95f).Within(0.001f));
            Assert.That(stack.GoldenHandoffExtraHitRefund, Is.EqualTo(10));
            Assert.That(stack.MaxChainFocusStacks, Is.EqualTo(5));
            Assert.That(stack.OrbDurationMultiplier, Is.EqualTo(0.80f).Within(0.001f));
            Assert.That(stack.NaturalOrbHitRefund, Is.EqualTo(20));
            Assert.That(stack.MarkStacksPerHit, Is.EqualTo(2));
            Assert.That(stack.MarkMaxStacks, Is.EqualTo(10));

            // 5-stack Deep Chain Focus natural detonation out-scales 3-stack cap (+75% vs +45%).
            int cap3 = CombatDamageCalculator.ComputeNaturalOrbDetonationDamage(EffortTier.Medium, 5, BossBreakKind.None, 3);
            int cap5 = CombatDamageCalculator.ComputeNaturalOrbDetonationDamage(EffortTier.Medium, 5, BossBreakKind.None, stack.MaxChainFocusStacks);
            Assert.That(cap5, Is.GreaterThan(cap3));

            // Passive dodge mark must NEVER steal HandoffEligible from an active orb.
            var manager = new CombatContextManager();
            var orb = new ContextPayload(1, PayloadType.ChargeOrb, CharacterIds.DeepSeek, "deepseek_r1", EffortTier.Medium, 3.0f);
            manager.RegisterPayload(orb);
            var passiveMark = new ContextPayload(
                2, PayloadType.TargetMark, CharacterIds.Claude, "claude_sonnet",
                EffortTier.Low, 6.0f, 0f, 2, stack.MarkMaxStacks, new[] { 1001 });
            manager.RegisterPayload(passiveMark, isPassiveOrPluginDerived: true);
            Assert.That(manager.GetEligiblePayload(), Is.SameAs(orb));

            // Whale refund grants +20 once on valid hit and never on empty air.
            var pool = new TokenPool(initialToken: 20);
            Assert.That(pool.TryGainFromOrbRefund(1, hitValidEnemy: false, refundAmount: stack.NaturalOrbHitRefund), Is.False);
            Assert.That(pool.TryGainFromOrbRefund(1, hitValidEnemy: true, refundAmount: stack.NaturalOrbHitRefund), Is.True);
            Assert.That(pool.TryGainFromOrbRefund(1, hitValidEnemy: true, refundAmount: stack.NaturalOrbHitRefund), Is.False);
            Assert.That(pool.Current, Is.EqualTo(40));
        }

        [Test]
        public void ExpeditionSettlement_EnforcesVictory100_Defeat50WithBridge_Abandon0_AndIdempotency()
        {
            var save = new SaveData();

            // Run 1: clear Meadow (+30) & Ruins Elite (+50), then Defeat -> 50% (40) crystals + BridgeRepaired kept.
            var run1 = new ExpeditionRunState();
            run1.StartExpedition("exp_001");
            Assert.That(run1.RecordNodeCleared(ExpeditionNodeIds.MeadowPack, 30), Is.True);
            Assert.That(run1.RecordNodeCleared(ExpeditionNodeIds.MeadowPack, 30), Is.False);
            Assert.That(run1.RecordNodeCleared(ExpeditionNodeIds.RuinsElite, 50), Is.True);
            ExpeditionSettlement defeatSettle = run1.CompleteRun(ExpeditionOutcome.Defeat);

            Assert.That(defeatSettle.AwardedCrystals, Is.EqualTo(40));
            Assert.That(defeatSettle.UnlockedBridge, Is.True);
            Assert.That(defeatSettle.UnlockedBossMonument, Is.False);
            Assert.That(SaveService.TrySettleExpedition(save, defeatSettle), Is.True);
            Assert.That(SaveService.TrySettleExpedition(save, defeatSettle), Is.False, "Duplicate expedition_id must be strictly idempotent.");
            Assert.That(save.TotalCrystals, Is.EqualTo(40));
            Assert.That(save.BridgeRepaired, Is.True);
            Assert.That(save.TotalClears, Is.Zero);

            // Run 2: clear Meadow (+30), Abandon -> 0 crystals kept.
            var run2 = new ExpeditionRunState();
            run2.StartExpedition("exp_002");
            run2.RecordNodeCleared(ExpeditionNodeIds.MeadowPack, 30);
            ExpeditionSettlement abandonSettle = run2.CompleteRun(ExpeditionOutcome.Abandoned);
            Assert.That(abandonSettle.AwardedCrystals, Is.Zero);
            Assert.That(SaveService.TrySettleExpedition(save, abandonSettle), Is.True);
            Assert.That(save.TotalCrystals, Is.EqualTo(40));

            // Run 3: clear Boss (+100) -> Victory 100% + Monument unlocked.
            var run3 = new ExpeditionRunState();
            run3.StartExpedition("exp_003");
            run3.RecordNodeCleared(ExpeditionNodeIds.SummitBoss, 100);
            run3.RecordDamage(920);
            run3.RecordGoldenHandoff();
            ExpeditionSettlement victorySettle = run3.CompleteRun(ExpeditionOutcome.Victory);
            Assert.That(SaveService.TrySettleExpedition(save, victorySettle), Is.True);
            Assert.That(save.TotalCrystals, Is.EqualTo(140));
            Assert.That(save.BossMonumentUnlocked, Is.True);
            Assert.That(save.TotalClears, Is.EqualTo(1));
            Assert.That(save.LastMaxSingleHit, Is.EqualTo(920));
        }

        [Test]
        public void SaveService_AtomicRoundTripAndUniqueShardsAndCampDialogue()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "contextisles_save_test_" + Guid.NewGuid().ToString("N"));
            string savePath = Path.Combine(tempDir, "save.json");
            try
            {
                var save = new SaveData
                {
                    TotalCrystals = 180,
                    TotalExpeditions = 2,
                    TotalClears = 1,
                    BridgeRepaired = true,
                    BossMonumentUnlocked = true,
                    LastOutcome = "Victory",
                    LastMaxSingleHit = 840,
                    LastGoldenHandoffCount = 4,
                    LastCrystalsAwarded = 180,
                    LastClearSeconds = 312.4f
                };
                save.SettledExpeditionIds.Add("exp_alpha");
                Assert.That(SaveService.TryCollectShard(save, "shard_ruins_01"), Is.True);
                Assert.That(SaveService.TryCollectShard(save, "shard_ruins_01"), Is.False);

                SaveService.SaveAtomic(savePath, save);
                Assert.That(File.Exists(savePath), Is.True);
                Assert.That(File.Exists(savePath + ".tmp"), Is.False, "Atomic save must not leave .tmp behind.");

                SaveData loaded = SaveService.LoadOrCreate(savePath);
                Assert.That(loaded.SchemaVersion, Is.EqualTo(SaveData.CurrentSchemaVersion));
                Assert.That(loaded.TotalCrystals, Is.EqualTo(195));
                Assert.That(loaded.BridgeRepaired, Is.True);
                Assert.That(loaded.BossMonumentUnlocked, Is.True);
                Assert.That(loaded.SettledExpeditionIds, Does.Contain("exp_alpha"));
                Assert.That(loaded.CollectedShardIds, Does.Contain("shard_ruins_01"));
                Assert.That(loaded.LastClearSeconds, Is.EqualTo(312.4f).Within(0.01f));

                var dialogue = new LocalPresetDialogueProvider(() => 0.0d);
                DialogueLine line = dialogue.TryProduceLine(DialogueTrigger.CampReturnVictory, new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.Claude,
                    MaxSingleHit = loaded.LastMaxSingleHit,
                    CrystalsAwarded = loaded.LastCrystalsAwarded
                }, 10.0d);
                Assert.That(line, Is.Not.Null);
                Assert.That(line.SpeakerId, Is.EqualTo(CharacterIds.Claude));
                Assert.That(line.Text, Does.Contain("180"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
