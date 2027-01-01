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
        public void PromptModStack_DraftsThreeDistinctArchetypesWheneverAvailable()
        {
            for (int runSeed = 1; runSeed <= 25; runSeed++)
            {
                var stack = new PromptModStack();
                int s = runSeed * 19 + 3;
                Func<int, int> rng = max => { s = (s * 48271 + 11) & 0x7fffffff; return s % max; };

                List<PromptModDefinition> first = stack.DraftChoices(3, rng);
                Assert.That(first.Count, Is.EqualTo(3));
                var archetypes = new HashSet<PromptModArchetype>();
                for (int i = 0; i < first.Count; i++) archetypes.Add(first[i].Archetype);
                Assert.That(archetypes.Count, Is.EqualTo(3), $"Seed {runSeed} should present all 3 archetypes on initial draft.");

                // Even after picking 1 mod, all 3 archetypes still have unowned mods -> next draft must still span all 3.
                stack.AddMod(first[0].Id);
                List<PromptModDefinition> second = stack.DraftChoices(3, rng);
                archetypes.Clear();
                for (int i = 0; i < second.Count; i++) archetypes.Add(second[i].Archetype);
                Assert.That(archetypes.Count, Is.EqualTo(3), $"Seed {runSeed} second draft should still span all 3 archetypes.");
            }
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

        [Test]
        public void SaveService_MissingTruncatedCorruptedAndInvalidSchema_FallbackCleanlyToDefaults()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "contextisles_save_edge_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                // 1. Missing file -> clean defaults.
                string missingPath = Path.Combine(tempDir, "does_not_exist.json");
                SaveData missing = SaveService.LoadOrCreate(missingPath);
                AssertDefaultSave(missing, "missing file");

                // 2. Empty, truncated, corrupted, and incompatible schema payloads -> clean defaults, never throw.
                var badCases = new (string label, string payload)[]
                {
                    ("empty", ""),
                    ("whitespace", "   \n\t "),
                    ("non_json", "corrupted binary garbage <<<"),
                    ("truncated_missing_brace", "{\"schema_version\": 1, \"total_crystals\": 999, \"bridge_repaired\": true"),
                    ("truncated_mid_string", "{\"schema_version\": 1, \"last_outcome\": \"Vict"),
                    ("truncated_mid_array", "{\"schema_version\": 1, \"settled_expedition_ids\": [\"exp_1\""),
                    ("trailing_garbage", "{\"schema_version\": 1, \"total_crystals\": 50} EXTRA"),
                    ("missing_schema_version", "{\"total_crystals\": 120, \"bridge_repaired\": true}"),
                    ("old_schema_v0", "{\"schema_version\": 0, \"total_crystals\": 120, \"bridge_repaired\": true}"),
                    ("negative_schema", "{\"schema_version\": -3, \"total_crystals\": 120}"),
                    ("future_schema_v99", "{\"schema_version\": 99, \"total_crystals\": 777, \"bridge_repaired\": true}")
                };

                for (int i = 0; i < badCases.Length; i++)
                {
                    string p = Path.Combine(tempDir, $"case_{i}_{badCases[i].label}.json");
                    File.WriteAllText(p, badCases[i].payload);
                    SaveData loaded = SaveService.LoadOrCreate(p);
                    AssertDefaultSave(loaded, badCases[i].label);
                }
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void SaveService_LoadDetailed_DistinguishesStatusAndCreatesNonOverwritingBackup()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "contextisles_save_detail_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string missing = Path.Combine(tempDir, "missing.json");
                SaveLoadResult rMissing = SaveService.LoadDetailed(missing);
                Assert.That(rMissing.Status, Is.EqualTo(SaveLoadStatus.CreatedNew));
                Assert.That(rMissing.IsWriteProtected, Is.False);

                string valid = Path.Combine(tempDir, "valid.json");
                SaveService.SaveAtomic(valid, new SaveData { TotalCrystals = 250, BridgeRepaired = true });
                SaveLoadResult rValid = SaveService.LoadDetailed(valid);
                Assert.That(rValid.Status, Is.EqualTo(SaveLoadStatus.LoadedOk));
                Assert.That(rValid.IsWriteProtected, Is.False);
                Assert.That(rValid.Data.TotalCrystals, Is.EqualTo(250));

                string future = Path.Combine(tempDir, "future.json");
                const string futurePayload = "{\"schema_version\": 9999, \"total_crystals\": 5000}";
                File.WriteAllText(future, futurePayload);
                SaveLoadResult rFuture = SaveService.LoadDetailed(future);
                Assert.That(rFuture.Status, Is.EqualTo(SaveLoadStatus.UnsupportedFutureVersion));
                Assert.That(rFuture.FoundSchemaVersion, Is.EqualTo(9999));
                Assert.That(rFuture.IsWriteProtected, Is.True);

                string corrupt = Path.Combine(tempDir, "corrupt.json");
                File.WriteAllText(corrupt, "{\"schema_version\": 1, \"broken");
                SaveLoadResult rCorrupt = SaveService.LoadDetailed(corrupt);
                Assert.That(rCorrupt.Status, Is.EqualTo(SaveLoadStatus.CorruptedJson));
                Assert.That(rCorrupt.IsWriteProtected, Is.True);

                string bak1 = SaveService.BackupFile(future);
                string bak2 = SaveService.BackupFile(future);
                Assert.That(bak1 != null && File.Exists(bak1), Is.True);
                Assert.That(bak2 != null && File.Exists(bak2) && bak2 != bak1, Is.True);
                Assert.That(File.ReadAllText(bak1), Is.EqualTo(futurePayload));
                Assert.That(File.ReadAllText(bak2), Is.EqualTo(futurePayload));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void SaveService_ReplaceFileSafe_RestoresOriginalSaveWhenMoveFails()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "contextisles_safe_replace_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string target = Path.Combine(tempDir, "save.json");
            string tmp = target + ".tmp";
            const string originalContent = "{\"schema_version\":1,\"total_crystals\":42}";
            const string newContent = "{\"schema_version\":1,\"total_crystals\":99}";
            try
            {
                File.WriteAllText(target, originalContent);
                File.WriteAllText(tmp, newContent);

                Assert.Throws<IOException>(() =>
                    SaveService.ReplaceFileSafe(
                        tmp,
                        target,
                        primaryReplace: (_, __) => throw new PlatformNotSupportedException("Simulated WebGL File.Replace failure"),
                        moveFile: (src, dst) =>
                        {
                            if (string.Equals(src, tmp, StringComparison.Ordinal) && string.Equals(dst, target, StringComparison.Ordinal))
                            {
                                throw new IOException("Simulated tmp->target move failure");
                            }

                            File.Move(src, dst);
                        }));

                Assert.That(File.Exists(target), Is.True, "Original save must be restored when fallback move fails.");
                Assert.That(File.ReadAllText(target), Is.EqualTo(originalContent));
                Assert.That(File.Exists(target + ".prev"), Is.False, "Temporary .prev backup should be restored back to target.");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private static void AssertDefaultSave(SaveData data, string label)
        {
            Assert.That(data, Is.Not.Null, label);
            Assert.That(data.SchemaVersion, Is.EqualTo(SaveData.CurrentSchemaVersion), label);
            Assert.That(data.TotalCrystals, Is.Zero, label);
            Assert.That(data.TotalExpeditions, Is.Zero, label);
            Assert.That(data.BridgeRepaired, Is.False, label);
            Assert.That(data.BossMonumentUnlocked, Is.False, label);
            Assert.That(data.SettledExpeditionIds, Is.Empty, label);
            Assert.That(data.CollectedShardIds, Is.Empty, label);
        }
    }
}
