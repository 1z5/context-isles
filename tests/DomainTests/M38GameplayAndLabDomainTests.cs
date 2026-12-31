using System;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class M38GameplayAndLabDomainTests
    {
        [Test]
        public void PromptModCatalog_LeadsEveryDescriptionWithPlayerAction()
        {
            foreach (PromptModDefinition mod in PromptModCatalog.All)
            {
                Assert.That(mod.Description, Does.StartWith("操作："),
                    $"Prompt mod '{mod.Id}' should tell the player the exact action first.");
            }
        }

        [Test]
        public void ExpeditionRunState_TracksGoldInterruptsTotalHandoffsAndTopMod_AndRoundTripsSave()
        {
            var run = new ExpeditionRunState();
            run.StartExpedition("exp_m38_stats");
            run.Mods.AddMod(PromptModIds.WideGoldenWindow);
            run.Mods.AddMod(PromptModIds.EchoRefactorBlades);
            run.RecordNodeCleared(ExpeditionNodeIds.SummitBoss, 100);
            run.RecordDamage(1120);
            run.RecordHandoffExecuted();
            run.RecordHandoffExecuted();
            run.RecordGoldInterrupt();
            run.RecordGoldenHandoff();
            run.RecordModTriggered(PromptModIds.WideGoldenWindow);
            run.RecordModTriggered(PromptModIds.EchoRefactorBlades);
            run.RecordModTriggered(PromptModIds.EchoRefactorBlades);

            ExpeditionSettlement s = run.CompleteRun(ExpeditionOutcome.Victory);
            Assert.That(s.GoldInterruptCount, Is.EqualTo(1));
            Assert.That(s.TotalHandoffCount, Is.EqualTo(2));
            Assert.That(s.GoldenHandoffCount, Is.EqualTo(1));
            Assert.That(s.TopModId, Is.EqualTo(PromptModIds.EchoRefactorBlades));
            Assert.That(s.TopModTriggerCount, Is.EqualTo(2));

            string tempDir = Path.Combine(Path.GetTempPath(), "contextisles_m38_save_" + Guid.NewGuid().ToString("N"));
            string savePath = Path.Combine(tempDir, "save.json");
            try
            {
                var save = new SaveData();
                Assert.That(SaveService.TrySettleExpedition(save, s), Is.True);
                SaveService.SaveAtomic(savePath, save);

                SaveData loaded = SaveService.LoadOrCreate(savePath);
                Assert.That(loaded.LastGoldInterruptCount, Is.EqualTo(1));
                Assert.That(loaded.LastTotalHandoffCount, Is.EqualTo(2));
                Assert.That(loaded.LastTopModId, Is.EqualTo(PromptModIds.EchoRefactorBlades));
                Assert.That(loaded.LastTopModTriggerCount, Is.EqualTo(2));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Test]
        public void DialogueProvider_TeasesZeroHandoffClear_AndPraisesInterruptMaster_AndBridgeShortcut()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            DialogueLine zeroHandoffCamp = provider.TryProduceLine(DialogueTrigger.CampReturnVictory, new DialogueContext
            {
                ActiveCharacterId = CharacterIds.Claude,
                CrystalsAwarded = 200,
                MaxSingleHit = 92,
                TotalHandoffCount = 0,
                GoldenHandoffCount = 0,
                GoldInterruptCount = 0,
                LastRunSkillCastCount = 0
            }, 5.0d);
            Assert.That(zeroHandoffCamp, Is.Not.Null);
            Assert.That(zeroHandoffCamp.Text, Does.Contain("平 A"));
            Assert.That(zeroHandoffCamp.Text, Does.Contain("200"));

            DialogueLine masterCamp = provider.TryProduceLine(DialogueTrigger.CampReturnVictory, new DialogueContext
            {
                ActiveCharacterId = CharacterIds.Claude,
                CrystalsAwarded = 200,
                MaxSingleHit = 980,
                TotalHandoffCount = 4,
                GoldenHandoffCount = 2,
                GoldInterruptCount = 2,
                TopModName = "双生重构剑气",
                TopModTriggerCount = 3
            }, 15.0d);
            Assert.That(masterCamp, Is.Not.Null);
            Assert.That(masterCamp.Text, Does.Contain("打断金光 2 次"));
            Assert.That(masterCamp.Text, Does.Contain("黄金接力 2 次"));
            Assert.That(masterCamp.Text, Does.Contain("双生重构剑气"));

            DialogueLine bridgeTease = provider.TryProduceLine(DialogueTrigger.BridgeShortcutBanter, new DialogueContext
            {
                ActiveCharacterId = CharacterIds.Claude,
                TotalHandoffCount = 0,
                GoldInterruptCount = 0,
                LastRunSkillCastCount = 0,
                BridgeRepaired = true
            }, 25.0d);
            Assert.That(bridgeTease, Is.Not.Null);
            Assert.That(bridgeTease.Text, Does.Contain("平 A"));
            Assert.That(bridgeTease.Text, Does.Contain("E→R"));
        }

        [Test]
        public void BossHardenedShell_ReducesUnbrokenNormalAttacks_AndDropsOnBreak()
        {
            BossHardenedShellRules.ApplyToNormalAttack(100, 10f, shellEnabled: true, isTargetBroken: false, out int dmg, out float tough);
            Assert.That(dmg, Is.EqualTo(45));
            Assert.That(tough, Is.EqualTo(3.5f).Within(0.01f));

            BossHardenedShellRules.ApplyToNormalAttack(100, 10f, shellEnabled: true, isTargetBroken: true, out int brokenDmg, out float brokenTough);
            Assert.That(brokenDmg, Is.EqualTo(100));
            Assert.That(brokenTough, Is.EqualTo(10f).Within(0.01f));

            BossHardenedShellRules.ApplyToNormalAttack(100, 10f, shellEnabled: false, isTargetBroken: false, out int offDmg, out float offTough);
            Assert.That(offDmg, Is.EqualTo(100));
            Assert.That(offTough, Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void ExperimentalLab_ContextOverflowAndPromptInjection_TrackStateCleanly()
        {
            var overflow = new ContextOverflowBuffer(capacity: 1000);
            Assert.That(overflow.IsReady, Is.False);
            overflow.RecordDamageDealt(2000); // 25% = 500
            Assert.That(overflow.StoredDamage, Is.EqualTo(500));
            Assert.That(overflow.TryConsumeDetonation(out int early), Is.False);
            Assert.That(early, Is.Zero);

            overflow.RecordDamageDealt(2500); // +625 -> clamped to 1000
            Assert.That(overflow.IsReady, Is.True);
            Assert.That(overflow.TryConsumeDetonation(out int bonus), Is.True);
            Assert.That(bonus, Is.EqualTo(1000));
            Assert.That(overflow.StoredDamage, Is.Zero);

            // Decay only begins after 8s idle.
            overflow.RecordDamageDealt(1600); // 400
            overflow.TickDecay(7.0f);
            Assert.That(overflow.StoredDamage, Is.EqualTo(400));
            overflow.TickDecay(2.0f); // 1s past delay -> -120
            Assert.That(overflow.StoredDamage, Is.LessThan(400));

            var injection = new PromptInjectionState();
            Assert.That(injection.IsCorrupted, Is.False);
            Assert.That(injection.ScaleSkillCost(25), Is.EqualTo(25));
            Assert.That(injection.ScaleSkillDamage(200), Is.EqualTo(200));

            injection.Trigger(4.0f);
            Assert.That(injection.IsCorrupted, Is.True);
            Assert.That(injection.ScaleSkillCost(25), Is.EqualTo(50));
            Assert.That(injection.ScaleSkillDamage(200), Is.EqualTo(400));

            injection.Tick(4.5f);
            Assert.That(injection.IsCorrupted, Is.False);
        }
    }
}
