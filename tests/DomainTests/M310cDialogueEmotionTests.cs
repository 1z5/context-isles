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
            Assert.That(campClaude.Emotion, Is.EqualTo(CharacterEmotion.Focused));
            Assert.That(campClaude.SecondaryEmotion, Is.EqualTo(CharacterEmotion.Teasing));
            Assert.That(campClaude.ResolveEmotionAt(0.2f), Is.EqualTo(CharacterEmotion.Focused));
            Assert.That(campClaude.ResolveEmotionAt(1.5f), Is.EqualTo(CharacterEmotion.Teasing));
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

        [Test]
        public void LocalPresetDialogueProvider_RotatesPerCharacter_AndRespectsDailySituationsWithoutCombatNagging()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);

            // Alternating Claude <-> DeepSeek must advance each character's own bucket cleanly (never repeating line 0).
            DialogueLine cl0 = provider.TryProduceLine(DialogueTrigger.CampIdleChat, new DialogueContext { ActiveCharacterId = CharacterIds.Claude }, 1.0d);
            DialogueLine ds0 = provider.TryProduceLine(DialogueTrigger.CampIdleChat, new DialogueContext { ActiveCharacterId = CharacterIds.DeepSeek }, 2.0d);
            DialogueLine cl1 = provider.TryProduceLine(DialogueTrigger.CampIdleChat, new DialogueContext { ActiveCharacterId = CharacterIds.Claude }, 3.0d);
            DialogueLine ds1 = provider.TryProduceLine(DialogueTrigger.CampIdleChat, new DialogueContext { ActiveCharacterId = CharacterIds.DeepSeek }, 4.0d);

            Assert.That(cl0.Text, Is.Not.EqualTo(cl1.Text));
            Assert.That(ds0.Text, Is.Not.EqualTo(ds1.Text));
            Assert.That(cl0.Text + cl1.Text + ds0.Text + ds1.Text, Does.Not.Contain("潮汐"));
            Assert.That(cl0.Text + cl1.Text + ds0.Text + ds1.Text, Does.Not.Contain("水核"));

            DailyChatSituation[] situations =
            {
                DailyChatSituation.StrollingWalking,
                DailyChatSituation.StrollingPaused,
                DailyChatSituation.RestingAwayFromDesk
            };
            string[] speakers = { CharacterIds.Claude, CharacterIds.DeepSeek };
            for (int s = 0; s < situations.Length; s++)
            {
                for (int c = 0; c < speakers.Length; c++)
                {
                    DialogueLine a = provider.TryProduceLine(
                        DialogueTrigger.CampIdleChat,
                        new DialogueContext { ActiveCharacterId = speakers[c], DailySituation = situations[s] },
                        10.0d + s * 2 + c);
                    DialogueLine b = provider.TryProduceLine(
                        DialogueTrigger.CampIdleChat,
                        new DialogueContext { ActiveCharacterId = speakers[c], DailySituation = situations[s] },
                        20.0d + s * 2 + c);
                    Assert.That(a.Text, Is.Not.EqualTo(b.Text), $"Expected distinct rotating lines for {speakers[c]}/{situations[s]}.");
                    Assert.That(a.Text + b.Text, Does.Not.Contain("潮汐"));
                    Assert.That(a.Text + b.Text, Does.Not.Contain("水核"));
                    Assert.That(a.Text + b.Text, Does.Not.Contain("逛一圈"));
                }
            }

            DialogueLine invCl = provider.TryProduceLine(DialogueTrigger.DailyStrollInvited, new DialogueContext { ActiveCharacterId = CharacterIds.Claude }, 30.0d);
            DialogueLine invDs = provider.TryProduceLine(DialogueTrigger.DailyStrollInvited, new DialogueContext { ActiveCharacterId = CharacterIds.DeepSeek }, 31.0d);
            DialogueLine disCl = provider.TryProduceLine(DialogueTrigger.DailyStrollDismissed, new DialogueContext { ActiveCharacterId = CharacterIds.Claude }, 32.0d);
            DialogueLine disDs = provider.TryProduceLine(DialogueTrigger.DailyStrollDismissed, new DialogueContext { ActiveCharacterId = CharacterIds.DeepSeek }, 33.0d);

            Assert.That(invCl.IsExplicitCampChat || invDs.IsExplicitCampChat || disCl.IsExplicitCampChat || disDs.IsExplicitCampChat, Is.False);
            Assert.That(invCl.Text, Is.EqualTo("我夹好书签了。走吧。"));
            Assert.That(invDs.Text, Is.Not.EqualTo(invCl.Text));
            Assert.That(disDs.Text, Is.Not.EqualTo(disCl.Text));
        }

        [Test]
        public void DailyChatSituations_OrganicallyReachAllFourDistinctEmotionsForBothCharacters()
        {
            var provider = new LocalPresetDialogueProvider(() => 0.0d);
            var clEmotions = new System.Collections.Generic.HashSet<CharacterEmotion>();
            var dsEmotions = new System.Collections.Generic.HashSet<CharacterEmotion>();

            var situations = new[]
            {
                DailyChatSituation.CampDefault,
                DailyChatSituation.StrollingWalking,
                DailyChatSituation.StrollingPaused,
                DailyChatSituation.RestingAwayFromDesk
            };

            double t = 1.0d;
            foreach (DailyChatSituation sit in situations)
            {
                for (int i = 0; i < 4; i++)
                {
                    DialogueLine cl = provider.TryProduceLine(
                        DialogueTrigger.CampIdleChat,
                        new DialogueContext { ActiveCharacterId = CharacterIds.Claude, DailySituation = sit },
                        t += 1.0d);
                    clEmotions.Add(cl.Emotion);
                    if (cl.SecondaryEmotion.HasValue) clEmotions.Add(cl.SecondaryEmotion.Value);

                    DialogueLine ds = provider.TryProduceLine(
                        DialogueTrigger.CampIdleChat,
                        new DialogueContext { ActiveCharacterId = CharacterIds.DeepSeek, DailySituation = sit },
                        t += 1.0d);
                    dsEmotions.Add(ds.Emotion);
                    if (ds.SecondaryEmotion.HasValue) dsEmotions.Add(ds.SecondaryEmotion.Value);
                }
            }

            CharacterEmotion[] required = { CharacterEmotion.Happy, CharacterEmotion.Focused, CharacterEmotion.Surprised, CharacterEmotion.Teasing };
            foreach (CharacterEmotion emo in required)
            {
                Assert.That(clEmotions, Does.Contain(emo), $"Claude daily chat should organically reach {emo}.");
                Assert.That(dsEmotions, Does.Contain(emo), $"DeepSeek daily chat should organically reach {emo}.");
            }
        }
    }
}
