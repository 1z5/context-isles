using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class M310cDialogueEmotionTests
    {
        [Test]
        public void CharacterEmotion_EnumValuesMatchLockedContract()
        {
            Assert.That((int)CharacterEmotion.Neutral, Is.EqualTo(0));
            Assert.That((int)CharacterEmotion.Happy, Is.EqualTo(1));
            Assert.That((int)CharacterEmotion.Focused, Is.EqualTo(2));
            Assert.That((int)CharacterEmotion.Surprised, Is.EqualTo(3));
            Assert.That((int)CharacterEmotion.Relaxed, Is.EqualTo(4));
            Assert.That((int)CharacterEmotion.Proud, Is.EqualTo(5));
            Assert.That((int)CharacterEmotion.Teasing, Is.EqualTo(6));
        }

        [Test]
        public void DialogueLine_DefaultsToNeutralAndPreservesExplicitEmotion()
        {
            var legacyLine = new DialogueLine(CharacterIds.Claude, "Claude 大小姐", "测试台词");
            Assert.That(legacyLine.Emotion, Is.EqualTo(CharacterEmotion.Neutral));
            Assert.That(legacyLine.DisplaySeconds, Is.EqualTo(3.2f).Within(0.001f));

            var expressiveLine = new DialogueLine(
                CharacterIds.DeepSeek,
                "DeepSeek 蓝鲸娘",
                "风好舒服呀~",
                4.2f,
                CharacterEmotion.Happy);
            Assert.That(expressiveLine.Emotion, Is.EqualTo(CharacterEmotion.Happy));
            Assert.That(expressiveLine.DisplaySeconds, Is.EqualTo(4.2f).Within(0.001f));
        }

        [Test]
        public void LocalPresetDialogueProvider_AssignsFittingEmotionsForCampAndCombatLines()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            DialogueLine campClaude = provider.TryProduceLine(
                DialogueTrigger.CampIdleChat,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude },
                1.0d);
            Assert.That(campClaude, Is.Not.Null);
            Assert.That(campClaude.Text, Is.EqualTo("这一页我读第三遍了。你总算来了。"));
            Assert.That(campClaude.Emotion, Is.EqualTo(CharacterEmotion.Happy));
            Assert.That(campClaude.Text, Does.Not.Contain("F"));

            DialogueLine campClaude2 = provider.TryProduceLine(
                DialogueTrigger.CampIdleChat,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude },
                1.5d);
            Assert.That(campClaude2, Is.Not.Null);
            Assert.That(campClaude2.Emotion, Is.EqualTo(CharacterEmotion.Relaxed));
            Assert.That(campClaude2.Text, Does.Not.Contain("F"));

            DialogueLine campDeepSeek = provider.TryProduceLine(
                DialogueTrigger.CampIdleChat,
                new DialogueContext { ActiveCharacterId = CharacterIds.DeepSeek },
                2.0d);
            Assert.That(campDeepSeek, Is.Not.Null);
            Assert.That(campDeepSeek.Emotion, Is.EqualTo(CharacterEmotion.Happy));
            Assert.That(campDeepSeek.Text, Does.Not.Contain("F"));

            DialogueLine golden1 = provider.TryProduceLine(DialogueTrigger.GoldenHandoff, new DialogueContext(), 10.0d);
            DialogueLine golden2 = provider.TryProduceLine(DialogueTrigger.GoldenHandoff, new DialogueContext(), 20.0d);
            DialogueLine golden3 = provider.TryProduceLine(DialogueTrigger.GoldenHandoff, new DialogueContext(), 30.0d);
            Assert.That(golden1.Emotion, Is.EqualTo(CharacterEmotion.Proud));
            Assert.That(golden2.Emotion, Is.EqualTo(CharacterEmotion.Happy));
            Assert.That(golden3.Emotion, Is.EqualTo(CharacterEmotion.Teasing));

            DialogueLine bossBreakClaude = provider.TryProduceLine(DialogueTrigger.BossBreak, new DialogueContext(), 40.0d);
            Assert.That(bossBreakClaude.Emotion, Is.EqualTo(CharacterEmotion.Focused));

            DialogueLine dodgeDeepSeek = provider.TryProduceLine(
                DialogueTrigger.PerfectDodge,
                new DialogueContext { ActiveCharacterId = CharacterIds.DeepSeek },
                50.0d);
            Assert.That(dodgeDeepSeek.Emotion, Is.EqualTo(CharacterEmotion.Surprised));

            DialogueLine dodgeClaude = provider.TryProduceLine(
                DialogueTrigger.PerfectDodge,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude },
                65.0d);
            Assert.That(dodgeClaude.Emotion, Is.EqualTo(CharacterEmotion.Proud));
        }

        [Test]
        public void LocalPresetDialogueProvider_AssignsContextualCampReturnAndBridgeEmotions()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            DialogueLine zeroHandoffTease = provider.TryProduceLine(
                DialogueTrigger.CampReturnVictory,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.Claude,
                    CrystalsAwarded = 80,
                    MaxSingleHit = 120,
                    TotalHandoffCount = 0,
                    GoldenHandoffCount = 0,
                    GoldInterruptCount = 0
                },
                5.0d);
            Assert.That(zeroHandoffTease, Is.Not.Null);
            Assert.That(zeroHandoffTease.Emotion, Is.EqualTo(CharacterEmotion.Teasing));

            DialogueLine goldenVictoryDeepSeek = provider.TryProduceLine(
                DialogueTrigger.CampReturnVictory,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.DeepSeek,
                    CrystalsAwarded = 120,
                    GoldenHandoffCount = 2,
                    GoldInterruptCount = 1,
                    TotalHandoffCount = 3
                },
                10.0d);
            Assert.That(goldenVictoryDeepSeek, Is.Not.Null);
            Assert.That(goldenVictoryDeepSeek.Emotion, Is.EqualTo(CharacterEmotion.Happy));

            DialogueLine goldenVictoryClaude = provider.TryProduceLine(
                DialogueTrigger.CampReturnVictory,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.Claude,
                    CrystalsAwarded = 120,
                    GoldenHandoffCount = 2,
                    TotalHandoffCount = 2
                },
                15.0d);
            Assert.That(goldenVictoryClaude, Is.Not.Null);
            Assert.That(goldenVictoryClaude.Emotion, Is.EqualTo(CharacterEmotion.Proud));

            DialogueLine defeatClaude = provider.TryProduceLine(
                DialogueTrigger.CampReturnDefeat,
                new DialogueContext { ActiveCharacterId = CharacterIds.Claude, CrystalsAwarded = 40 },
                20.0d);
            Assert.That(defeatClaude.Emotion, Is.EqualTo(CharacterEmotion.Relaxed));

            DialogueLine bridgeTease = provider.TryProduceLine(
                DialogueTrigger.BridgeShortcutBanter,
                new DialogueContext
                {
                    ActiveCharacterId = CharacterIds.DeepSeek,
                    TotalHandoffCount = 0,
                    GoldInterruptCount = 0,
                    LastRunSkillCastCount = 0
                },
                25.0d);
            Assert.That(bridgeTease.Emotion, Is.EqualTo(CharacterEmotion.Teasing));
        }
    }
}
