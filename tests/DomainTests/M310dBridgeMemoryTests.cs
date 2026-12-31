using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class M310dBridgeMemoryTests
    {
        [Test]
        public void DialogueContext_DefaultsToVictoryAndUnknownSkillCount()
        {
            DialogueContext def = default;
            Assert.That(def.LastRunWasVictory, Is.True);
            Assert.That(def.LastRunSkillCastCount, Is.EqualTo(DialogueContext.UnknownSkillCastCount));
            Assert.That(DialogueContext.UnknownSkillCastCount, Is.EqualTo(-1));

            var explicitZero = new DialogueContext { LastRunWasVictory = true, LastRunSkillCastCount = 0 };
            Assert.That(explicitZero.LastRunWasVictory, Is.True);
            Assert.That(explicitZero.LastRunSkillCastCount, Is.Zero);

            var defeatCtx = new DialogueContext { LastRunWasVictory = false, LastRunSkillCastCount = 3 };
            Assert.That(defeatCtx.LastRunWasVictory, Is.False);
            Assert.That(defeatCtx.LastRunSkillCastCount, Is.EqualTo(3));

            var unknownCtx = new DialogueContext { LastRunSkillCastCount = -99 };
            Assert.That(unknownCtx.LastRunSkillCastCount, Is.EqualTo(DialogueContext.UnknownSkillCastCount));
        }

        [Test]
        public void DialogueLine_IsExplicitCampChat_IsTrueOnlyForCampIdleChat()
        {
            var manualDefault = new DialogueLine(CharacterIds.Claude, "Claude 大小姐", "默认台词");
            Assert.That(manualDefault.IsExplicitCampChat, Is.False);

            var provider = new LocalPresetDialogueProvider(() => 0.0d);
            DialogueLine campIdle = provider.TryProduceLine(
                DialogueTrigger.CampIdleChat,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude },
                1.0d);
            Assert.That(campIdle, Is.Not.Null);
            Assert.That(campIdle.IsExplicitCampChat, Is.True);

            DialogueLine switchLine = provider.TryProduceLine(
                DialogueTrigger.CharacterSwitch,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude },
                2.0d);
            Assert.That(switchLine, Is.Not.Null);
            Assert.That(switchLine.IsExplicitCampChat, Is.False);

            DialogueLine campReturnWin = provider.TryProduceLine(
                DialogueTrigger.CampReturnVictory,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude, CrystalsAwarded = 42 },
                3.0d);
            Assert.That(campReturnWin, Is.Not.Null);
            Assert.That(campReturnWin.IsExplicitCampChat, Is.False);

            DialogueLine campReturnLoss = provider.TryProduceLine(
                DialogueTrigger.CampReturnDefeat,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude, CrystalsAwarded = 20 },
                4.0d);
            Assert.That(campReturnLoss, Is.Not.Null);
            Assert.That(campReturnLoss.IsExplicitCampChat, Is.False);

            DialogueLine bridgeLine = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude, BridgeRepaired = true },
                5.0d);
            Assert.That(bridgeLine, Is.Not.Null);
            Assert.That(bridgeLine.IsExplicitCampChat, Is.False);
        }

        [Test]
        public void LegacyV1SaveMissingSkillCastCount_DeserializesAsUnknownMinusOne_AndNeverClaimsPureNormal()
        {
            const string legacyV1Json =
                "{\"schema_version\": 1, \"total_crystals\": 42, \"total_expeditions\": 2, \"bridge_repaired\": true, \"last_outcome\": \"Victory\", \"last_crystals_awarded\": 42, \"last_max_single_hit\": 180}";
            SaveData legacy = SaveService.DeserializeJson(legacyV1Json);
            Assert.That(legacy.SchemaVersion, Is.EqualTo(1));
            Assert.That(legacy.BridgeRepaired, Is.True);
            Assert.That(legacy.LastOutcome, Is.EqualTo("Victory"));
            Assert.That(legacy.LastRunSkillCastCount, Is.EqualTo(SaveData.UnknownSkillCastCount));

            var provider = new LocalPresetDialogueProvider(() => 0.0d);
            var ctx = new DialogueContext
            {
                ActiveCharacterId = CharacterIds.Claude,
                BridgeRepaired = legacy.BridgeRepaired,
                LastRunWasVictory = legacy.LastOutcome == nameof(ExpeditionOutcome.Victory),
                TotalHandoffCount = legacy.LastTotalHandoffCount,
                GoldInterruptCount = legacy.LastGoldInterruptCount,
                LastRunSkillCastCount = legacy.LastRunSkillCastCount,
                CrystalsAwarded = legacy.LastCrystalsAwarded,
                MaxSingleHit = legacy.LastMaxSingleHit
            };

            DialogueLine campReturn = provider.TryProduceLine(DialogueTrigger.CampReturnVictory, ctx, 10.0d);
            Assert.That(campReturn, Is.Not.Null);
            Assert.That(campReturn.Text, Does.Not.Contain("平 A"));
            Assert.That(campReturn.Text, Does.Contain("42"));

            DialogueLine bridgeClaude = provider.TryProduceLine(DialogueTrigger.BridgeShortcutBanter, ctx, 30.0d);
            Assert.That(bridgeClaude, Is.Not.Null);
            Assert.That(bridgeClaude.Text, Does.Not.Contain("平 A"));
            Assert.That(bridgeClaude.Text, Does.Not.Contain("单靠放技能"));

            ctx.ActiveCharacterId = CharacterIds.DeepSeek;
            DialogueLine bridgeDeepSeek = provider.TryProduceLine(DialogueTrigger.BridgeShortcutBanter, ctx, 50.0d);
            Assert.That(bridgeDeepSeek, Is.Not.Null);
            Assert.That(bridgeDeepSeek.Text, Is.EqualTo("上次没接力也过关了。这回要不要试一次？"));
            Assert.That(bridgeDeepSeek.Text, Does.Not.Contain("平 A"));
            Assert.That(bridgeDeepSeek.Text, Does.Not.Contain("单靠放技能"));
        }

        [Test]
        public void BridgeShortcutBanter_ExplicitZeroSkillVictory_TriggersPureNormalTease()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            DialogueLine claude = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.Claude,
                    BridgeRepaired = true,
                    LastRunWasVictory = true,
                    TotalHandoffCount = 0,
                    GoldInterruptCount = 0,
                    LastRunSkillCastCount = 0
                },
                10.0d);
            Assert.That(claude, Is.Not.Null);
            Assert.That(claude.Emotion, Is.EqualTo(CharacterEmotion.Teasing));
            Assert.That(claude.Text, Does.Contain("纯平 A"));

            DialogueLine deepSeek = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.DeepSeek,
                    BridgeRepaired = true,
                    LastRunWasVictory = true,
                    TotalHandoffCount = 0,
                    GoldInterruptCount = 0,
                    LastRunSkillCastCount = 0
                },
                30.0d);
            Assert.That(deepSeek, Is.Not.Null);
            Assert.That(deepSeek.Emotion, Is.EqualTo(CharacterEmotion.Teasing));
            Assert.That(deepSeek.Text, Does.Contain("平 A"));
        }

        [Test]
        public void BridgeShortcutBanter_PriorDefeatOrAbandonWithRepairedBridge_NeverAssumesSummitOrClear()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            DialogueLine claude = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.Claude,
                    BridgeRepaired = true,
                    LastRunWasVictory = false,
                    TotalHandoffCount = 0,
                    GoldInterruptCount = 0,
                    LastRunSkillCastCount = 0
                },
                10.0d);
            Assert.That(claude, Is.Not.Null);
            Assert.That(claude.Emotion, Is.EqualTo(CharacterEmotion.Relaxed));
            Assert.That(claude.Text, Does.Contain("这座桥还在"));
            Assert.That(claude.Text, Does.Not.Contain("平 A"));
            Assert.That(claude.Text, Does.Not.Contain("过关"));
            Assert.That(claude.Text, Does.Not.Contain("栈顶"));

            DialogueLine deepSeek = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.DeepSeek,
                    BridgeRepaired = true,
                    LastRunWasVictory = false,
                    TotalHandoffCount = 0,
                    GoldInterruptCount = 0,
                    LastRunSkillCastCount = 0
                },
                30.0d);
            Assert.That(deepSeek, Is.Not.Null);
            Assert.That(deepSeek.Emotion, Is.EqualTo(CharacterEmotion.Happy));
            Assert.That(deepSeek.Text, Is.EqualTo("上次没走完，不过咱们的桥还亮着呢。"));
            Assert.That(deepSeek.Text, Does.Not.Contain("栈顶"));
            Assert.That(deepSeek.Text, Does.Not.Contain("平 A"));
            Assert.That(deepSeek.Text, Does.Not.Contain("过关"));
        }

        [Test]
        public void BridgeShortcutBanter_ZeroHandoffVictoryWithOneSkill_UsesFactualLineWithoutSkillOnlyOrPureBasicClaim()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            DialogueLine deepSeek = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.DeepSeek,
                    BridgeRepaired = true,
                    LastRunWasVictory = true,
                    TotalHandoffCount = 0,
                    GoldInterruptCount = 0,
                    LastRunSkillCastCount = 1
                },
                10.0d);
            Assert.That(deepSeek, Is.Not.Null);
            Assert.That(deepSeek.Emotion, Is.EqualTo(CharacterEmotion.Happy));
            Assert.That(deepSeek.Text, Is.EqualTo("上次没接力也过关了。这回要不要试一次？"));
            Assert.That(deepSeek.Text, Does.Not.Contain("单靠放技能"));
            Assert.That(deepSeek.Text, Does.Not.Contain("平 A"));

            DialogueLine claude = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.Claude,
                    BridgeRepaired = true,
                    LastRunWasVictory = true,
                    TotalHandoffCount = 0,
                    GoldInterruptCount = 0,
                    LastRunSkillCastCount = 1
                },
                30.0d);
            Assert.That(claude, Is.Not.Null);
            Assert.That(claude.Emotion, Is.EqualTo(CharacterEmotion.Focused));
            Assert.That(claude.Text, Does.Not.Contain("单靠放技能"));
            Assert.That(claude.Text, Does.Not.Contain("平 A"));
            Assert.That(claude.Text, Does.Contain("接力"));
        }

        [Test]
        public void BridgeShortcutBanter_VictoryWithHandoffs_UsesStandardShortcutBanter()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            DialogueLine claude = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.Claude,
                    BridgeRepaired = true,
                    LastRunWasVictory = true,
                    TotalHandoffCount = 3,
                    GoldInterruptCount = 1,
                    LastRunSkillCastCount = 6
                },
                10.0d);
            Assert.That(claude, Is.Not.Null);
            Assert.That(claude.Emotion, Is.EqualTo(CharacterEmotion.Focused));
            Assert.That(claude.Text, Does.Contain("走断桥捷径直奔栈顶"));
            Assert.That(claude.Text, Does.Not.Contain("平 A"));
        }

        [Test]
        public void SaveService_RoundTripsExplicitZeroPositiveAndUnknownSkillCastCounts()
        {
            var run0 = new ExpeditionRunState();
            run0.StartExpedition("exp_zero_skills");
            run0.RecordNodeCleared(ExpeditionNodeIds.RuinsElite, 50);
            ExpeditionSettlement s0 = run0.CompleteRun(ExpeditionOutcome.Victory);

            var save0 = new SaveData();
            Assert.That(SaveService.TrySettleExpedition(save0, s0, skillCastCount: 0), Is.True);
            SaveData loaded0 = SaveService.DeserializeJson(SaveService.SerializeJson(save0));
            Assert.That(loaded0.LastRunSkillCastCount, Is.Zero);

            var run7 = new ExpeditionRunState();
            run7.StartExpedition("exp_seven_skills");
            run7.RecordNodeCleared(ExpeditionNodeIds.RuinsElite, 50);
            ExpeditionSettlement s7 = run7.CompleteRun(ExpeditionOutcome.Defeat);

            var save7 = new SaveData();
            Assert.That(SaveService.TrySettleExpedition(save7, s7, skillCastCount: 7), Is.True);
            SaveData loaded7 = SaveService.DeserializeJson(SaveService.SerializeJson(save7));
            Assert.That(loaded7.LastOutcome, Is.EqualTo(nameof(ExpeditionOutcome.Defeat)));
            Assert.That(loaded7.LastRunSkillCastCount, Is.EqualTo(7));

            var saveUnknown = new SaveData();
            Assert.That(SaveService.TrySettleExpedition(saveUnknown, s0), Is.True);
            SaveData loadedUnknown = SaveService.DeserializeJson(SaveService.SerializeJson(saveUnknown));
            Assert.That(loadedUnknown.LastRunSkillCastCount, Is.EqualTo(SaveData.UnknownSkillCastCount));
        }
    }
}
