using System;
using System.Collections.Generic;
using System.Globalization;
using ContextIsles.Domain.Combat;

namespace ContextIsles.Domain.Dialogue
{
    public enum DialogueTrigger
    {
        GoldenHandoff = 0,
        BossBreak = 1,
        PerfectDodge = 2,
        LowToken = 3,
        CharacterSwitch = 4,
        BossDefeated = 5,
        CampReturnVictory = 6,
        CampReturnDefeat = 7,
        CampIdleChat = 8,
        BridgeShortcutBanter = 9,
        DailyStrollInvited = 10,
        DailyStrollDismissed = 11
    }

    public enum DailyChatSituation
    {
        CampDefault = 0,
        StrollingWalking = 1,
        StrollingPaused = 2,
        RestingAwayFromDesk = 3
    }

    public struct DialogueContext
    {
        public const int UnknownSkillCastCount = -1;

        public string ActiveCharacterId;
        public string ExecutorCharacterId;
        public int MaxSingleHit;
        public int GoldenHandoffCount;
        public int GoldInterruptCount;
        public int TotalHandoffCount;
        public int PerfectDodgeCount;
        public int CrystalsAwarded;
        public float ClearSeconds;
        public string TopModName;
        public int TopModTriggerCount;
        public bool BridgeRepaired;
        public DailyChatSituation DailySituation;
        private bool _lastRunWasNotVictory;
        private int _encodedLastRunSkillCastCount;

        /// <summary>
        /// Whether the most recently settled run ended in Victory. Defaults to <c>true</c> on a zero-initialized
        /// struct for backwards compatibility with callers that only populate combat metrics.
        /// </summary>
        public bool LastRunWasVictory
        {
            readonly get => !_lastRunWasNotVictory;
            set => _lastRunWasNotVictory = !value;
        }

        /// <summary>
        /// Recorded E/Q skill cast count from the last settled run, or <see cref="UnknownSkillCastCount"/> (-1)
        /// when unrecorded (including legacy v1 saves missing <c>last_run_skill_cast_count</c>).
        /// </summary>
        public int LastRunSkillCastCount
        {
            readonly get => _encodedLastRunSkillCastCount - 1;
            set => _encodedLastRunSkillCastCount = value < 0 ? 0 : value + 1;
        }
    }

    public enum CharacterEmotion
    {
        Neutral = 0,
        Happy = 1,
        Focused = 2,
        Surprised = 3,
        Relaxed = 4,
        Proud = 5,
        Teasing = 6
    }

    public sealed class DialogueLine
    {
        public DialogueLine(
            string speakerId,
            string speakerName,
            string text,
            float displaySeconds = 3.2f,
            CharacterEmotion emotion = CharacterEmotion.Neutral,
            bool isExplicitCampChat = false,
            CharacterEmotion? secondaryEmotion = null,
            float secondaryEmotionDelaySeconds = 0f)
        {
            SpeakerId = speakerId ?? string.Empty;
            SpeakerName = speakerName ?? string.Empty;
            Text = text ?? string.Empty;
            DisplaySeconds = displaySeconds;
            Emotion = emotion;
            IsExplicitCampChat = isExplicitCampChat;
            SecondaryEmotion = secondaryEmotion;
            SecondaryEmotionDelaySeconds = secondaryEmotionDelaySeconds;
        }

        public string SpeakerId { get; }
        public string SpeakerName { get; }
        public string Text { get; }
        public float DisplaySeconds { get; }
        public CharacterEmotion Emotion { get; }
        public bool IsExplicitCampChat { get; }
        public CharacterEmotion? SecondaryEmotion { get; }
        public float SecondaryEmotionDelaySeconds { get; }

        public CharacterEmotion ResolveEmotionAt(float elapsedSeconds) =>
            SecondaryEmotion.HasValue && elapsedSeconds >= SecondaryEmotionDelaySeconds
                ? SecondaryEmotion.Value
                : Emotion;

        public DialogueLine WithExplicitCampChat(bool isExplicitCampChat) =>
            new DialogueLine(
                SpeakerId, SpeakerName, Text, DisplaySeconds, Emotion, isExplicitCampChat,
                SecondaryEmotion, SecondaryEmotionDelaySeconds);
    }

    /// <summary>
    /// Pluggable dialogue provider boundary (v0.1 local preset; v0.2 HTTP LLM).
    /// </summary>
    public interface IDialogueProvider
    {
        DialogueLine TryProduceLine(DialogueTrigger trigger, in DialogueContext context, double unscaledNowSeconds);
        void ResetCooldowns();
    }

    /// <summary>
    /// Local preset battle banter with per-trigger cooldowns, trigger probabilities,
    /// and combat-stat template interpolation for DeepSeek 蓝鲸娘 x Claude 大小姐.
    /// </summary>
    public sealed class LocalPresetDialogueProvider : IDialogueProvider
    {
        private readonly Func<double> _randomNextDouble;
        private readonly Dictionary<DialogueTrigger, double> _lastTriggerTimes = new Dictionary<DialogueTrigger, double>();
        private readonly Dictionary<string, int> _cursorByBucket = new Dictionary<string, int>(StringComparer.Ordinal);

        private sealed class TriggerRule
        {
            public readonly double CooldownSeconds;
            public readonly double Probability;
            public readonly float DisplaySeconds;
            public readonly bool MatchActiveSpeaker;
            public readonly (string SpeakerId, string SpeakerName, string Template, CharacterEmotion Emotion)[] Templates;

            public TriggerRule(
                double cooldownSeconds,
                double probability,
                float displaySeconds,
                bool matchActiveSpeaker,
                (string, string, string, CharacterEmotion)[] templates)
            {
                CooldownSeconds = cooldownSeconds;
                Probability = probability;
                DisplaySeconds = displaySeconds;
                MatchActiveSpeaker = matchActiveSpeaker;
                Templates = templates;
            }
        }

        private static readonly Dictionary<DialogueTrigger, TriggerRule> Rules = new Dictionary<DialogueTrigger, TriggerRule>
        {
            {
                DialogueTrigger.GoldenHandoff,
                new TriggerRule(8.0d, 1.0d, 3.2f, false, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "思维链铺得刚好——我来帮你收尾重构！", CharacterEmotion.Proud),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "漂亮！这波上下文接力直接命中黄金窗！", CharacterEmotion.Happy),
                    (CharacterIds.Claude, "Claude 大小姐", "零冗余截断。下次蓄力再敢慢半拍我就先动手了哦。", CharacterEmotion.Teasing)
                })
            },
            {
                DialogueTrigger.BossBreak,
                new TriggerRule(10.0d, 1.0d, 3.4f, false, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "它的金光链路断掉了，五秒破防窗口——全功率倾泻！", CharacterEmotion.Focused),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "破防啦！Token 够的话快按 Q，或者让我砸一颗大鲸涡！", CharacterEmotion.Happy)
                })
            },
            {
                DialogueTrigger.PerfectDodge,
                new TriggerRule(9.0d, 0.75d, 2.6f, true, new[]
                {
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "好险好险，差点被砸扁！顺手捞回 25 Token~", CharacterEmotion.Surprised),
                    (CharacterIds.Claude, "Claude 大小姐", "多余的攻击轨迹，看穿了。", CharacterEmotion.Proud)
                })
            },
            {
                DialogueTrigger.LowToken,
                new TriggerRule(12.0d, 0.85d, 2.8f, true, new[]
                {
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "呜哇，Token 池见底啦！换 Claude 上来连斩回蓝吧！", CharacterEmotion.Surprised),
                    (CharacterIds.Claude, "Claude 大小姐", "预算告急了？交给我，三刀之内补回上下文。", CharacterEmotion.Focused)
                })
            },
            {
                DialogueTrigger.CharacterSwitch,
                new TriggerRule(11.0d, 0.55d, 2.4f, true, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "前线交给我，你在后排安心推演。", CharacterEmotion.Focused),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "我来接班！大鲸鱼准备进场~", CharacterEmotion.Happy)
                })
            },
            {
                DialogueTrigger.BossDefeated,
                new TriggerRule(0.0d, 1.0d, 5.5f, false, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "OOM 构造体已回收。本次最高单段 {max_damage}，黄金接力 {golden_count} 次，还算优雅。", CharacterEmotion.Proud),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "耶！{clear_seconds} 秒拿下！最高一发打了 {max_damage}，这波配合满分！", CharacterEmotion.Happy)
                })
            },
            {
                DialogueTrigger.CampReturnVictory,
                new TriggerRule(0.0d, 1.0d, 4.8f, true, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "漂亮的一局——带回了 {crystals} 枚算力结晶，最高一击 {max_damage}。断桥修好了，下局直接走捷径吧。", CharacterEmotion.Proud),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "大丰收！带回 {crystals} 枚算力结晶，黄金接力 {golden_count} 次！营地变得越来越像我们的家啦~", CharacterEmotion.Happy)
                })
            },
            {
                DialogueTrigger.CampReturnDefeat,
                new TriggerRule(0.0d, 1.0d, 4.5f, true, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "别灰心，保住了 {crystals} 枚算力结晶。下局多留意金光倒计时，按 R 打断会轻松很多。", CharacterEmotion.Relaxed),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "呜呜差一点点！好在捞回了 {crystals} 枚结晶，喘口气我们再开一局算力潮汐！", CharacterEmotion.Surprised)
                })
            },
            {
                DialogueTrigger.CampIdleChat,
                new TriggerRule(0.0d, 1.0d, 4.2f, true, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "这一页我读第三遍了。你总算来了。", CharacterEmotion.Focused),
                    (CharacterIds.Claude, "Claude 大小姐", "风停在廊檐下刚好适合翻页——要一起走走，还是先在这里坐一会儿？", CharacterEmotion.Relaxed),
                    (CharacterIds.Claude, "Claude 大小姐", "刚才一阵风把书签吹偏了两页，我还以为是你悄悄走过来了。", CharacterEmotion.Surprised),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "风好舒服呀~ 云影掠过栈台的样子真好看，要不要顺风去岛上逛一圈？", CharacterEmotion.Happy),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "刚刚数到第七朵像鱼尾的云，你在看哪边呀？", CharacterEmotion.Focused),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "哎呀，被你发现我又盯着天上的云发呆了……", CharacterEmotion.Teasing)
                })
            },
            {
                DialogueTrigger.DailyStrollInvited,
                new TriggerRule(0.0d, 1.0d, 2.6f, true, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "我夹好书签了。走吧。", CharacterEmotion.Happy),
                    (CharacterIds.Claude, "Claude 大小姐", "好，正好出去透透气。", CharacterEmotion.Relaxed),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "好耶！走吧走吧，我跟在你旁边~", CharacterEmotion.Happy),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "出发！今天往哪边逛呀？", CharacterEmotion.Happy)
                })
            },
            {
                DialogueTrigger.DailyStrollDismissed,
                new TriggerRule(0.0d, 1.0d, 2.6f, true, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "那我先在这边歇一会儿，有事随时叫我。", CharacterEmotion.Relaxed),
                    (CharacterIds.Claude, "Claude 大小姐", "嗯，你先去逛吧，我留在这里吹会儿风。", CharacterEmotion.Relaxed),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "好呀，我先在这儿看会儿云，回头再一起逛~", CharacterEmotion.Relaxed),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "收到~ 我就在这边溜达着等你！", CharacterEmotion.Happy)
                })
            },
            {
                DialogueTrigger.BridgeShortcutBanter,
                new TriggerRule(15.0d, 1.0d, 4.6f, true, new[]
                {
                    (CharacterIds.Claude, "Claude 大小姐", "走断桥捷径直奔栈顶效率不错——想稳赢或冲高伤，记得绕路拿插件并用 [E→R] 破开 Boss 过载外壳。", CharacterEmotion.Focused),
                    (CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "修好的光桥真顺脚~ 这次要不要直接在栈顶试试我的 E 水核接 R 黄金截断呀？", CharacterEmotion.Happy)
                })
            }
        };

        public LocalPresetDialogueProvider(Func<double> randomNextDouble = null)
        {
            if (randomNextDouble != null)
            {
                _randomNextDouble = randomNextDouble;
            }
            else
            {
                var rng = new Random();
                _randomNextDouble = () => rng.NextDouble();
            }
        }

        public DialogueLine TryProduceLine(DialogueTrigger trigger, in DialogueContext context, double unscaledNowSeconds)
        {
            if (!Rules.TryGetValue(trigger, out TriggerRule rule) || rule.Templates.Length == 0)
            {
                return null;
            }

            if (rule.CooldownSeconds > 0d
                && _lastTriggerTimes.TryGetValue(trigger, out double lastTime)
                && (unscaledNowSeconds - lastTime) < rule.CooldownSeconds)
            {
                return null;
            }

            if (rule.Probability < 1.0d && _randomNextDouble() > rule.Probability)
            {
                return null;
            }

            string bucketKey = BuildCursorBucketKey(trigger, rule, context);
            _cursorByBucket.TryGetValue(bucketKey, out int idx);
            var entry = SelectContextualTemplate(trigger, rule, context, idx);
            _cursorByBucket[bucketKey] = idx + 1;
            _lastTriggerTimes[trigger] = unscaledNowSeconds;

            string topModLabel = !string.IsNullOrEmpty(context.TopModName) && context.TopModTriggerCount > 0
                ? $"【{context.TopModName}】({context.TopModTriggerCount} 次)"
                : "双人连携";

            string text = entry.Template
                .Replace("{max_damage}", context.MaxSingleHit.ToString(CultureInfo.InvariantCulture))
                .Replace("{golden_count}", context.GoldenHandoffCount.ToString(CultureInfo.InvariantCulture))
                .Replace("{interrupt_count}", context.GoldInterruptCount.ToString(CultureInfo.InvariantCulture))
                .Replace("{handoff_count}", context.TotalHandoffCount.ToString(CultureInfo.InvariantCulture))
                .Replace("{perfect_dodges}", context.PerfectDodgeCount.ToString(CultureInfo.InvariantCulture))
                .Replace("{crystals}", context.CrystalsAwarded.ToString(CultureInfo.InvariantCulture))
                .Replace("{clear_seconds}", context.ClearSeconds.ToString("F1", CultureInfo.InvariantCulture))
                .Replace("{top_mod}", topModLabel);

            ResolveMidLineEmotionShift(trigger, text, out CharacterEmotion? secondaryEmotion, out float secondaryDelay);
            return new DialogueLine(
                entry.SpeakerId,
                entry.SpeakerName,
                text,
                rule.DisplaySeconds,
                entry.Emotion,
                isExplicitCampChat: trigger == DialogueTrigger.CampIdleChat,
                secondaryEmotion: secondaryEmotion,
                secondaryEmotionDelaySeconds: secondaryDelay);
        }

        private static void ResolveMidLineEmotionShift(
            DialogueTrigger trigger,
            string text,
            out CharacterEmotion? secondaryEmotion,
            out float secondaryDelay)
        {
            secondaryEmotion = null;
            secondaryDelay = 0f;
            if (trigger != DialogueTrigger.CampIdleChat || string.IsNullOrEmpty(text)) return;

            if (string.Equals(text, "这一页我读第三遍了。你总算来了。", StringComparison.Ordinal))
            {
                secondaryEmotion = CharacterEmotion.Teasing;
                secondaryDelay = 1.35f;
            }
            else if (string.Equals(text, "刚才一阵风把书签吹偏了两页，我还以为是你悄悄走过来了。", StringComparison.Ordinal))
            {
                secondaryEmotion = CharacterEmotion.Teasing;
                secondaryDelay = 1.45f;
            }
            else if (string.Equals(text, "刚刚数到第七朵像鱼尾的云，你在看哪边呀？", StringComparison.Ordinal))
            {
                secondaryEmotion = CharacterEmotion.Surprised;
                secondaryDelay = 1.20f;
            }
            else if (string.Equals(text, "哎呀，被你发现我又盯着天上的云发呆了……", StringComparison.Ordinal))
            {
                secondaryEmotion = CharacterEmotion.Happy;
                secondaryDelay = 1.40f;
            }
        }

        private static (string SpeakerId, string SpeakerName, string Template, CharacterEmotion Emotion) SelectContextualTemplate(
            DialogueTrigger trigger,
            TriggerRule rule,
            in DialogueContext context,
            int cursor)
        {
            bool isDeepSeek = string.Equals(context.ActiveCharacterId, CharacterIds.DeepSeek, StringComparison.Ordinal);
            string speakerId = isDeepSeek ? CharacterIds.DeepSeek : CharacterIds.Claude;
            string speakerName = isDeepSeek ? "DeepSeek 蓝鲸娘" : "Claude 大小姐";

            if (trigger == DialogueTrigger.CampIdleChat && context.DailySituation != DailyChatSituation.CampDefault)
            {
                var pool = GetDailySituationLines(context.DailySituation, isDeepSeek);
                return pool[cursor % pool.Length];
            }

            if (trigger == DialogueTrigger.CampReturnVictory)
            {
                bool zeroHandoff = context.TotalHandoffCount == 0
                    && context.GoldenHandoffCount == 0
                    && context.GoldInterruptCount == 0;
                if (zeroHandoff)
                {
                    string tpl = isDeepSeek
                        ? "诶嘿？居然一次上下文接力都没按就带回 {crystals} 枚结晶！下局试试我的 E 水核再按 R 切 Claude，爽度翻倍~"
                        : (context.LastRunSkillCastCount == 0
                            ? "只靠平 A 硬磨就带回了 {crystals} 枚结晶（最高 {max_damage}）……下局遇金光试一次 E→R 截断破防，效率会完全不同。"
                            : "一次接力都没按就带回了 {crystals} 枚结晶（最高 {max_damage}）……下局遇金光试一次 E→R 截断破防，效率会完全不同。");
                    return (speakerId, speakerName, tpl, CharacterEmotion.Teasing);
                }

                if (context.GoldenHandoffCount > 0 || context.GoldInterruptCount > 0)
                {
                    string tpl = isDeepSeek
                        ? "大丰收！带回 {crystals} 枚结晶，打断金光 {interrupt_count} 次、黄金接力 {golden_count} 次，核心发挥是 {top_mod}！"
                        : "优雅的一局——带回 {crystals} 枚结晶，打断金光 {interrupt_count} 次、黄金接力 {golden_count} 次，最高单段 {max_damage}（核心：{top_mod}）。";
                    return (speakerId, speakerName, tpl, isDeepSeek ? CharacterEmotion.Happy : CharacterEmotion.Proud);
                }

                string stdTpl = isDeepSeek
                    ? "干得漂亮！带回 {crystals} 枚算力结晶，完成了 {handoff_count} 次上下文接力，下局冲一次黄金窗吧！"
                    : "顺利收尾——带回 {crystals} 枚结晶、完成 {handoff_count} 次接力（核心：{top_mod}），最高一击 {max_damage}。";
                return (speakerId, speakerName, stdTpl, isDeepSeek ? CharacterEmotion.Happy : CharacterEmotion.Proud);
            }

            if (trigger == DialogueTrigger.BridgeShortcutBanter)
            {
                if (!context.LastRunWasVictory)
                {
                    string defeatTpl = isDeepSeek
                        ? "上次没走完，不过咱们的桥还亮着呢。"
                        : "上次虽然没能走到最后，不过这座桥还在。看来我们的努力也没有白费。";
                    return (speakerId, speakerName, defeatTpl, isDeepSeek ? CharacterEmotion.Happy : CharacterEmotion.Relaxed);
                }

                if (context.TotalHandoffCount == 0 && context.GoldInterruptCount == 0)
                {
                    if (context.LastRunSkillCastCount == 0)
                    {
                        string normalOnlyTpl = isDeepSeek
                            ? "走断桥捷径直奔栈顶啦~ 不过上局全程靠平 A 过关，这次遇金光记得按 E→R 打一次过载破防呀！"
                            : "上局你可是零接力纯平 A 过关的。走捷径可以，但这次栈顶 Boss 的过载外壳，请用 E→R 截断来破开。";
                        return (speakerId, speakerName, normalOnlyTpl, CharacterEmotion.Teasing);
                    }

                    string zeroHandoffVictoryTpl = isDeepSeek
                        ? "上次没接力也过关了。这回要不要试一次？"
                        : "上局没用接力也能赢。走捷径可以，但这次面对过载外壳，试着用 E→R 截断会稳妥得多。";
                    return (speakerId, speakerName, zeroHandoffVictoryTpl, isDeepSeek ? CharacterEmotion.Happy : CharacterEmotion.Focused);
                }
            }

            return SelectTemplate(rule, context.ActiveCharacterId, cursor);
        }

        private static (string SpeakerId, string SpeakerName, string Template, CharacterEmotion Emotion) SelectTemplate(
            TriggerRule rule,
            string activeCharacterId,
            int cursor)
        {
            if (rule.MatchActiveSpeaker && !string.IsNullOrEmpty(activeCharacterId))
            {
                int matchCount = 0;
                for (int i = 0; i < rule.Templates.Length; i++)
                {
                    if (string.Equals(rule.Templates[i].SpeakerId, activeCharacterId, StringComparison.Ordinal))
                    {
                        matchCount++;
                    }
                }

                if (matchCount > 0)
                {
                    int targetMatch = cursor % matchCount;
                    int seen = 0;
                    for (int i = 0; i < rule.Templates.Length; i++)
                    {
                        if (string.Equals(rule.Templates[i].SpeakerId, activeCharacterId, StringComparison.Ordinal))
                        {
                            if (seen == targetMatch)
                            {
                                return rule.Templates[i];
                            }

                            seen++;
                        }
                    }
                }
            }

            return rule.Templates[cursor % rule.Templates.Length];
        }

        private static string BuildCursorBucketKey(DialogueTrigger trigger, TriggerRule rule, in DialogueContext context)
        {
            if (!rule.MatchActiveSpeaker) return ((int)trigger).ToString(CultureInfo.InvariantCulture);
            string speakerKey = string.Equals(context.ActiveCharacterId, CharacterIds.DeepSeek, StringComparison.Ordinal)
                ? CharacterIds.DeepSeek
                : CharacterIds.Claude;
            if (trigger == DialogueTrigger.CampIdleChat)
            {
                return $"{(int)trigger}:{speakerKey}:{(int)context.DailySituation}";
            }

            return $"{(int)trigger}:{speakerKey}";
        }

        private static (string SpeakerId, string SpeakerName, string Template, CharacterEmotion Emotion)[] GetDailySituationLines(
            DailyChatSituation situation, bool isDeepSeek)
        {
            string speakerId = isDeepSeek ? CharacterIds.DeepSeek : CharacterIds.Claude;
            string speakerName = isDeepSeek ? "DeepSeek 蓝鲸娘" : "Claude 大小姐";
            switch (situation)
            {
                case DailyChatSituation.StrollingWalking:
                    return isDeepSeek
                        ? new[]
                        {
                            (speakerId, speakerName, "顺风散步最舒服啦~ 前面草地的风好像更大一些！", CharacterEmotion.Surprised),
                            (speakerId, speakerName, "嘿嘿，并肩走着感觉整座岛都热闹起来了~", CharacterEmotion.Happy)
                        }
                        : new[]
                        {
                            (speakerId, speakerName, "脚步放稳一点，别光顾着看云踩滑了。", CharacterEmotion.Teasing),
                            (speakerId, speakerName, "偶尔合上书走这一段路，视野确实比案头开阔不少。", CharacterEmotion.Happy)
                        };
                case DailyChatSituation.StrollingPaused:
                    return isDeepSeek
                        ? new[]
                        {
                            (speakerId, speakerName, "歇一会儿也好呀~ 你看那边，云好像在慢慢漂过来！", CharacterEmotion.Surprised),
                            (speakerId, speakerName, "站在这儿发会儿呆也挺好的，风吹得头发都飘起来啦~", CharacterEmotion.Relaxed)
                        }
                        : new[]
                        {
                            (speakerId, speakerName, "在这儿吹会儿风也不错。你慢慢看，我不急。", CharacterEmotion.Relaxed),
                            (speakerId, speakerName, "从这个角度望过去，浮岛的影子刚好落在云海上。", CharacterEmotion.Focused)
                        };
                case DailyChatSituation.RestingAwayFromDesk:
                    return isDeepSeek
                        ? new[]
                        {
                            (speakerId, speakerName, "我先在这儿吹吹风看会儿云~ 等你想逛的时候再叫我一起！", CharacterEmotion.Happy),
                            (speakerId, speakerName, "刚才那段路真好玩，我在这边多看两眼风景~", CharacterEmotion.Teasing)
                        }
                        : new[]
                        {
                            (speakerId, speakerName, "我在这里稍作停顿，理一下刚才看到的景色。想继续走的话随时叫我。", CharacterEmotion.Focused),
                            (speakerId, speakerName, "偶尔离开书桌站一会儿，也挺轻松的。", CharacterEmotion.Relaxed)
                        };
                default:
                    return isDeepSeek
                        ? new[] { (speakerId, speakerName, "风好舒服呀~", CharacterEmotion.Happy) }
                        : new[] { (speakerId, speakerName, "这一页我读第三遍了。你总算来了。", CharacterEmotion.Focused) };
            }
        }

        public void ResetCooldowns()
        {
            _lastTriggerTimes.Clear();
            _cursorByBucket.Clear();
        }
    }
}
