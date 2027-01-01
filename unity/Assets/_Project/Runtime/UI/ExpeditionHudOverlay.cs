using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Domain.Save;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.World;
using UnityEngine;

namespace ContextIsles.Runtime.UI
{
    /// <summary>
    /// M2 MainIsland overlay: Objective Compass, persistent Crystals & active Prompt Mod chips,
    /// world-space mob/elite HP bars, proximity [F] prompt, 3-Choice Prompt Mod modal, and Settlement Card.
    /// </summary>
    public sealed class ExpeditionHudOverlay : MonoBehaviour
    {
        [SerializeField] private MainIslandExpeditionController _expedition;
        [SerializeField] private Transform _playerTransform;

        private Texture2D _whiteTex;
        private Font _cjkFont;
        private Camera _mainCam;
        private GUIStyle _titleStyle;
        private GUIStyle _centerBold;
        private GUIStyle _bodyStyle;
        private GUIStyle _buttonStyle;
        private ICharacterPortraitProvider _portraitProviderOverride;

        public bool HasSettlementPortrait { get; private set; }
        public bool IsInteractPromptVisible => ShouldShowInteractPrompt(out _);
        public void SetPortraitProviderForTest(ICharacterPortraitProvider provider) => _portraitProviderOverride = provider;

#if UNITY_EDITOR
        public void ConfigureForEditor(MainIslandExpeditionController expedition, Transform playerTransform)
        {
            _expedition = expedition;
            _playerTransform = playerTransform;
        }
#endif

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
            _cjkFont = Font.CreateDynamicFontFromOSFont(
                new[] { "PingFang SC", "Hiragino Sans GB", "Heiti SC", "STHeiti", "Arial" }, 22);
        }

        private void OnDestroy()
        {
            if (_whiteTex != null) Destroy(_whiteTex);
            if (_cjkFont != null) Destroy(_cjkFont);
        }

        private void OnGUI()
        {
            if (_expedition == null || _whiteTex == null) return;
            if (_expedition.IsBurstCinematicPlaying || _expedition.IsPhotoHudHidden) return;
            EnsureStyles();

            Matrix4x4 prev = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Screen.width / 1920f, Screen.height / 1080f, 1f));

            DrawTopStatusAndCompass();
            DrawActiveModsStrip();
            DrawEnemyWorldBars();
            DrawInteractPrompt();

            if (_expedition.IsModDraftOpen) DrawModDraftModal();
            else if (_expedition.IsSettlementOpen) DrawSettlementModal();

            GUI.matrix = prev;
        }

        private void DrawTopStatusAndCompass()
        {
            SaveData save = _expedition.SaveData;
            ExpeditionRunState run = _expedition.RunState;
            bool isCleanDaily = _expedition.IsDailyModeActive;
            bool campDialogueActive = _expedition.CombatHud != null && _expedition.CombatHud.IsCampDialogueActive;

            // Top-right persistent profile pill (hidden in clean daily mode and during active Camp dialogue).
            if (!isCleanDaily && !campDialogueActive)
            {
                DrawBox(new Rect(1520f, 18f, 380f, 74f), new Color(0.06f, 0.08f, 0.13f, 0.80f));
                string bridgeTag = save.BridgeRepaired ? "断桥已修复" : "断桥待修复";
                GUI.Label(new Rect(1536f, 24f, 350f, 28f), $"算力结晶: {save.TotalCrystals}   通关: {save.TotalClears} 次", _bodyStyle);
                GUI.Label(new Rect(1536f, 54f, 350f, 28f), $"世界状态: {bridgeTag}   本局结晶: +{run.RawCrystals}", _bodyStyle);
            }

            float saveBadgeY = isCleanDaily
                ? 18f
                : (_expedition.CombatHud != null && _expedition.CombatHud.IsF8BadgeVisible ? 138f : 100f);
            if (_expedition.IsSaveWriteProtected)
            {
                DrawBox(new Rect(1520f, saveBadgeY, 380f, 36f), new Color(0.68f, 0.42f, 0.06f, 0.92f));
                GUI.Label(new Rect(1528f, saveBadgeY + 4f, 364f, 28f), "[写保护] 存档写保护中（已保留原档）", _centerBold);
            }
            else if (_expedition.HasPendingUnsavedProgress)
            {
                DrawBox(new Rect(1520f, saveBadgeY, 380f, 36f), new Color(0.58f, 0.22f, 0.14f, 0.92f));
                GUI.Label(new Rect(1528f, saveBadgeY + 4f, 364f, 28f), "[未保存] 进度尚未落盘（断桥/碎片/结算）", _centerBold);
                if (run.Phase == ExpeditionPhase.CampCasual && _expedition.CanRetrySave
                    && GUI.Button(new Rect(1740f, saveBadgeY + 42f, 160f, 34f), "重试保存", _buttonStyle))
                {
                    _expedition.RetrySaveSettlement();
                }
            }

            // Clean daily mode omits objective compass and Tide callouts completely.
            if (isCleanDaily) return;

            // Top-center objective compass (hidden while Boss HP bar occupies top-center, Camp dialogue is active, or modal is open).
            bool bossBarOccupyingTop = _expedition.CombatHud != null
                ? _expedition.CombatHud.IsBossBarVisible
                : _expedition.BossEngaged;
            if (bossBarOccupyingTop || campDialogueActive || _expedition.IsModDraftOpen || _expedition.IsSettlementOpen) return;

            Transform activePlayer = _expedition.ActivePlayerTransform != null ? _expedition.ActivePlayerTransform : _playerTransform;

            // Elite gold-charge onboarding callout using the same CombatActionPromptResolver as bottom HUD.
            bool sawGoldElite = false;
            if (run.Phase == ExpeditionPhase.TideActive && activePlayer != null)
            {
                IReadOnlyList<IslandEnemyAgent> enemies = _expedition.ActiveEnemies;
                for (int i = 0; i < enemies.Count; i++)
                {
                    IslandEnemyAgent e = enemies[i];
                    if (e != null && e.IsAlive && e.IsElite && e.IsInGoldTelegraph
                        && Vector3.Distance(activePlayer.position, e.Position) <= 30f)
                    {
                        sawGoldElite = true;
                        float goldRemaining = _expedition.CombatHud != null
                            ? _expedition.CombatHud.GetTrackedEliteGoldRemainingSeconds(e.EntityId)
                            : 2.0f;
                        CombatPromptOutput prompt = _expedition.CombatHud != null
                            ? _expedition.CombatHud.ResolveEliteGoldPrompt(goldRemaining)
                            : new CombatPromptOutput("精英金光蓄力 — [Shift] 闪避避险", string.Empty, false);
                        Color barBg = prompt.HighlightsInterruptR
                            ? new Color(0.80f, 0.58f, 0.06f, 0.96f)
                            : new Color(0.62f, 0.44f, 0.08f, 0.94f);
                        DrawBox(new Rect(420f, 18f, 1080f, 54f), barBg);
                        GUI.Label(new Rect(432f, 25f, 1056f, 38f), prompt.TopActionText, _centerBold);
                        return;
                    }
                }
            }

            if (!sawGoldElite && _expedition.CombatHud != null) _expedition.CombatHud.ResetTrackedEliteGold();

            string objective = _expedition.GetCurrentObjectiveText(out Vector3 targetPos);
            string distSuffix = activePlayer != null
                ? $" ({Vector3.Distance(activePlayer.position, targetPos):F0}m)"
                : string.Empty;
            string phaseTag = run.Phase == ExpeditionPhase.TideActive ? "【算力潮汐】" : "【日常营地】";

            DrawBox(new Rect(450f, 18f, 1020f, 52f), new Color(0.06f, 0.09f, 0.16f, 0.84f));
            GUI.Label(new Rect(462f, 26f, 996f, 36f), $"{phaseTag} {objective}{distSuffix}", _centerBold);
        }

        private void DrawActiveModsStrip()
        {
            if (_expedition.IsDailyModeActive) return;
            IReadOnlyList<PromptModDefinition> mods = _expedition.RunState.Mods.ActiveMods;
            if (mods.Count == 0) return;

            float x = 20f;
            float y = _expedition.CombatHud != null ? _expedition.CombatHud.LeftColumnBottomY : 62f;
            DrawBox(new Rect(x, y, 304f, 34f + mods.Count * 28f), new Color(0.06f, 0.08f, 0.14f, 0.78f));
            GUI.Label(new Rect(x + 12f, y + 5f, 280f, 24f), $"已装配提示词插件 ({mods.Count})", _bodyStyle);
            for (int i = 0; i < mods.Count; i++)
            {
                GUI.Label(new Rect(x + 14f, y + 32f + i * 28f, 276f, 24f), $"• {mods[i].DisplayName} ({mods[i].ArchetypeLabel})", _bodyStyle);
            }
        }

        private void DrawEnemyWorldBars()
        {
            if (_mainCam == null) _mainCam = Camera.main;
            if (_mainCam == null) return;

            IReadOnlyList<IslandEnemyAgent> enemies = _expedition.ActiveEnemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                IslandEnemyAgent e = enemies[i];
                if (e == null || !e.IsAlive) continue;

                // Only display world HP bars for enemies on the player's current elevation & combat proximity
                // so distant Ruins enemies never leave orphan bars floating above Meadow hills.
                if (_playerTransform != null)
                {
                    float flatDist = CombatTargetRegistry.FlatDistance(_playerTransform.position, e.Position);
                    float yDelta = Mathf.Abs(_playerTransform.position.y - e.Position.y);
                    if (flatDist > 24f || yDelta > 4.2f) continue;
                }

                float headMargin = e.IsElite ? 0.55f : 0.34f;
                Vector3 worldPos = e.Position + Vector3.up * (e.AimHeight + headMargin);
                Vector3 sp = _mainCam.WorldToScreenPoint(worldPos);
                if (sp.z <= 0f || sp.z > 28f) continue;

                float vx = (sp.x / Screen.width) * 1920f;
                float vy = ((Screen.height - sp.y) / Screen.height) * 1080f;
                float w = e.IsElite ? 170f : 110f;
                DrawBox(new Rect(vx - w * 0.5f, vy - 12f, w, 12f), new Color(0.08f, 0.10f, 0.15f, 0.85f));
                float frac = e.MaxHp > 0 ? Mathf.Clamp01((float)e.CurrentHp / e.MaxHp) : 0f;
                Color barCol = e.IsInGoldTelegraph
                    ? new Color(1.0f, 0.84f, 0.18f, 1f)
                    : (e.IsElite ? new Color(0.95f, 0.34f, 0.24f, 1f) : new Color(0.90f, 0.30f, 0.62f, 1f));
                DrawBox(new Rect(vx - w * 0.5f + 1f, vy - 11f, (w - 2f) * frac, 10f), barCol);
                if (e.IsElite)
                {
                    // Compact unclipped status tag overhead; full executable action lives in top-center callout.
                    string overheadTag = e.IsInGoldTelegraph ? $"{e.DisplayName} · 金光" : e.DisplayName;
                    GUI.Label(new Rect(vx - 160f, vy - 48f, 320f, 34f), overheadTag, _centerBold);
                }
            }
        }

        private bool ShouldShowInteractPrompt(out IslandWorldInteractable nearby)
        {
            nearby = null;
            if (_expedition == null || _expedition.IsModDraftOpen || _expedition.IsSettlementOpen) return false;
            nearby = _expedition.NearbyInteractable;
            if (nearby == null) return false;
            if (nearby.Kind == WorldInteractableKind.CampPartnerNpc
                && _expedition.CombatHud != null
                && _expedition.CombatHud.IsCampDialogueActive)
            {
                return false;
            }

            return true;
        }

        private void DrawInteractPrompt()
        {
            if (_expedition.IsDailyModeActive && _expedition.HasCustomDailyInteractPrompt) return;
            if (!ShouldShowInteractPrompt(out IslandWorldInteractable nearby)) return;

            DrawBox(new Rect(690f, 825f, 540f, 48f), new Color(0.08f, 0.14f, 0.24f, 0.90f));
            GUI.Label(new Rect(700f, 833f, 520f, 34f), nearby.PromptLabel, _centerBold);
        }

        private void DrawModDraftModal()
        {
            DrawBox(new Rect(0f, 0f, 1920f, 1080f), new Color(0.02f, 0.04f, 0.08f, 0.72f));
            GUI.Label(new Rect(360f, 178f, 1200f, 50f), "提示词插件三选一（点击卡片 或 按键盘 1 / 2 / 3）", _titleStyle);

            IReadOnlyList<PromptModDefinition> choices = _expedition.PendingModChoices;
            float cardW = 420f;
            float cardH = 420f;
            float gap = 45f;
            float totalW = choices.Count * cardW + Mathf.Max(0, choices.Count - 1) * gap;
            float startX = (1920f - totalW) * 0.5f;
            float y = 248f;

            for (int i = 0; i < choices.Count; i++)
            {
                PromptModDefinition mod = choices[i];
                float x = startX + i * (cardW + gap);
                Color accent = GetArchetypeColor(mod.Archetype);

                Rect cardRect = new Rect(x, y, cardW, cardH);
                if (GUI.Button(cardRect, GUIContent.none, GUIStyle.none))
                {
                    _expedition.SelectPromptMod(i);
                    return;
                }

                DrawBox(cardRect, new Color(0.08f, 0.11f, 0.18f, 0.96f));
                DrawBox(new Rect(x, y, cardW, 10f), accent);
                GUI.Label(new Rect(x + 24f, y + 28f, cardW - 48f, 32f), $"[{i + 1}] {mod.ArchetypeLabel}", _bodyStyle);
                GUI.Label(new Rect(x + 24f, y + 68f, cardW - 48f, 44f), mod.DisplayName, _titleStyle);
                GUI.Label(new Rect(x + 24f, y + 135f, cardW - 48f, 180f), mod.Description, _bodyStyle);
                DrawBox(new Rect(x + 50f, y + 340f, cardW - 100f, 54f), new Color(0.18f, 0.24f, 0.34f, 0.95f));
                GUI.Label(new Rect(x + 50f, y + 340f, cardW - 100f, 54f), $"点击卡片 或 按 [{i + 1}] 选择", _centerBold);
            }
        }

        private void DrawSettlementModal()
        {
            ExpeditionSettlement s = _expedition.RunState.LastSettlement;
            if (s == null) return;

            DrawBox(new Rect(0f, 0f, 1920f, 1080f), new Color(0.02f, 0.04f, 0.08f, 0.78f));
            Rect panel = new Rect(560f, 200f, 800f, 620f);
            DrawBox(panel, new Color(0.08f, 0.11f, 0.18f, 0.97f));

            string header = s.Outcome == ExpeditionOutcome.Victory
                ? "★ 出征凯旋 · 算力潮汐已平息！"
                : (s.Outcome == ExpeditionOutcome.Defeat ? "出征受挫 · 保留 50% 算力结晶" : "已提前撤离 · 未保留局内结晶");
            Color accent = s.Outcome == ExpeditionOutcome.Victory ? new Color(1.0f, 0.84f, 0.22f, 1f) : new Color(0.32f, 0.72f, 0.96f, 1f);
            DrawBox(new Rect(panel.x, panel.y, panel.width, 10f), accent);
            GUI.Label(new Rect(panel.x + 30f, panel.y + 34f, panel.width - 60f, 48f), header, _titleStyle);

            string worldUnlock = string.Empty;
            if (s.UnlockedBridge) worldUnlock += "• 永久变化：数据废墟断桥已修复为营地直达捷径！\n";
            if (s.UnlockedBossMonument) worldUnlock += "• 永久变化：营地立起发光「OOM 晶体纪念碑」！\n";
            if (string.IsNullOrEmpty(worldUnlock)) worldUnlock = "• 本局无新增世界建筑变化（击败废墟精英即可永久修桥）\n";

            PromptModDefinition topMod = !string.IsNullOrEmpty(s.TopModId) ? PromptModCatalog.GetById(s.TopModId) : null;
            string topModText = topMod != null && s.TopModTriggerCount > 0
                ? $"【{topMod.DisplayName}】触发 {s.TopModTriggerCount} 次"
                : "未触发插件效果（下局按卡片动作配合 E/R）";

            string stats =
                $"本局用时：{s.ElapsedSeconds:F1} 秒   |   最高单段伤害：{s.MaxSingleHit}\n" +
                $"打断金光：{s.GoldInterruptCount} 次   |   黄金接力：{s.GoldenHandoffCount} 次   |   总接力：{s.TotalHandoffCount} 次\n" +
                $"极限闪避：{s.PerfectDodgeCount} 次   |   装配提示词插件：{s.ActiveModCount} 件\n" +
                $"核心插件发挥：{topModText}\n" +
                $"本次结算算力结晶：+{s.AwardedCrystals}（累计持有：{_expedition.SaveData.TotalCrystals}）\n\n" +
                worldUnlock;

            bool hasPortrait = TryResolveSettlementPortrait(s, out Sprite settlementPortrait, out Color portraitAccent);
            HasSettlementPortrait = hasPortrait && settlementPortrait != null;
            if (HasSettlementPortrait)
            {
                CharacterPortraitDrawer.DrawFramedPortrait(
                    new Rect(panel.x + panel.width - 186f, panel.y + 106f, 136f, 158f),
                    settlementPortrait,
                    portraitAccent,
                    _whiteTex);
                GUI.Label(new Rect(panel.x + 56f, panel.y + 110f, panel.width - 262f, 310f), stats, _bodyStyle);
            }
            else
            {
                // 3D-only / no-portrait mode: draw zero empty portrait frame.
                GUI.Label(new Rect(panel.x + 60f, panel.y + 110f, panel.width - 120f, 310f), stats, _bodyStyle);
            }

            if (_expedition.IsSaveWriteProtected)
            {
                DrawBox(new Rect(panel.x + 50f, panel.y + 422f, panel.width - 100f, 76f), new Color(0.56f, 0.36f, 0.06f, 0.94f));
                GUI.Label(new Rect(panel.x + 66f, panel.y + 430f, panel.width - 132f, 60f),
                    $"[写保护] 存档处于版本/损坏写保护：{_expedition.SaveWarningBanner}\n原文件已保留未被覆盖，可直接返回营地。", _bodyStyle);

                if (GUI.Button(new Rect(panel.x + 210f, panel.y + 520f, 380f, 62f), "返回营地 [Enter / 点击]", _buttonStyle))
                {
                    _expedition.ConfirmSettlementAndReturnToCamp();
                }
            }
            else if (!string.IsNullOrEmpty(_expedition.LastSaveError))
            {
                DrawBox(new Rect(panel.x + 50f, panel.y + 422f, panel.width - 100f, 76f), new Color(0.56f, 0.14f, 0.16f, 0.94f));
                GUI.Label(new Rect(panel.x + 66f, panel.y + 430f, panel.width - 132f, 60f),
                    $"[保存失败] 存档写入失败：{_expedition.LastSaveError}\n已保留本次结算进度，请重试保存或先返回营地。", _bodyStyle);

                if (GUI.Button(new Rect(panel.x + 80f, panel.y + 520f, 290f, 62f), "重试保存", _buttonStyle))
                {
                    _expedition.RetrySaveSettlement();
                }

                if (GUI.Button(new Rect(panel.x + 410f, panel.y + 520f, 310f, 62f), "返回营地 [Enter]", _buttonStyle))
                {
                    _expedition.ConfirmSettlementAndReturnToCamp();
                }
            }
            else if (GUI.Button(new Rect(panel.x + 210f, panel.y + 520f, 380f, 62f), "返回营地 [Enter / 点击]", _buttonStyle))
            {
                _expedition.ConfirmSettlementAndReturnToCamp();
            }
        }

        private bool TryResolveSettlementPortrait(ExpeditionSettlement settlement, out Sprite portrait, out Color accent)
        {
            portrait = null;
            accent = DefaultCharacterPortraitProvider.GetDefaultAccentColor(CharacterIds.DeepSeek);
            ICharacterPortraitProvider provider = _portraitProviderOverride
                ?? (_expedition != null && _expedition.CombatHud != null ? _expedition.CombatHud.PortraitProvider : null);
            if (provider == null || settlement == null) return false;

            string speakerId = _expedition != null && _expedition.CombatHud != null
                ? _expedition.CombatHud.ActiveCharacterId
                : CharacterIds.DeepSeek;
            CharacterEmotion emotion = settlement.Outcome == ExpeditionOutcome.Victory
                ? (string.Equals(speakerId, CharacterIds.Claude, StringComparison.Ordinal) ? CharacterEmotion.Proud : CharacterEmotion.Happy)
                : (settlement.Outcome == ExpeditionOutcome.Defeat ? CharacterEmotion.Relaxed : CharacterEmotion.Neutral);

            return provider.TryResolvePortrait(speakerId, emotion, out portrait, out accent) && portrait != null;
        }

        private static Color GetArchetypeColor(PromptModArchetype archetype)
        {
            switch (archetype)
            {
                case PromptModArchetype.RapidRefactor: return new Color(1.0f, 0.62f, 0.18f, 1f);
                case PromptModArchetype.AbyssalWhale: return new Color(0.20f, 0.66f, 1.0f, 1f);
                default: return new Color(0.26f, 0.88f, 0.78f, 1f);
            }
        }

        private void DrawBox(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = prev;
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle(GUI.skin.label) { font = _cjkFont, fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _titleStyle.normal.textColor = Color.white;
            _centerBold = new GUIStyle(_titleStyle) { fontSize = 21, wordWrap = true };
            _bodyStyle = new GUIStyle(GUI.skin.label) { font = _cjkFont, fontSize = 20, wordWrap = true };
            _bodyStyle.normal.textColor = new Color(0.92f, 0.95f, 1f, 1f);
            _buttonStyle = new GUIStyle(GUI.skin.button) { font = _cjkFont, fontSize = 22, fontStyle = FontStyle.Bold };
        }
    }
}
