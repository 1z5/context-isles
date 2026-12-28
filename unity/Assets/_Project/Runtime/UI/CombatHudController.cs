using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.UI
{
    /// <summary>
    /// Crisp M1 combat HUD rendered via scaled virtual 1920x1080 OnGUI using macOS OS CJK dynamic font.
    /// Shows Boss HP/Toughness/Telegraph, shared Token bar with 60-Q threshold, ContextPayload maturity
    /// with 65%-90% golden band, DeepSeek x Claude banter bubble, floating damage numbers, and key hints.
    /// </summary>
    public sealed class CombatHudController : MonoBehaviour
    {
        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private CombatEncounterController _encounter;

        private sealed class FloatingDamage
        {
            public Vector3 WorldPos;
            public int Amount;
            public DamagePopKind Kind;
            public float Remaining;
        }

        private readonly List<FloatingDamage> _damagePops = new List<FloatingDamage>(24);
        private BossTelemetrySnapshot _bossSnap;
        private ContextPayload _eligiblePayload;
        private int _tokenCurrent = 50;
        private int _tokenMax = 100;
        private DialogueLine _activeDialogue;
        private float _dialogueRemaining;
        private string _bannerText = string.Empty;
        private float _bannerRemaining;
        private float _goldenFlashRemaining;
        private string _goldenStampText = string.Empty;

        private Texture2D _whiteTex;
        private Font _cjkFont;
        private Camera _mainCamera;
        private GUIStyle _labelStyle;
        private GUIStyle _centerBoldStyle;
        private GUIStyle _damageStyle;
        private GUIStyle _smallStyle;
        private bool _bossBarVisible = true;
        private bool _showF8Badge = true;
        private bool _compactModeForIsland;
        private bool _combatClusterVisible = true;
        private bool _showFullKeybindHelp;

        public void ConfigureVisibility(bool bossBarVisible, bool showF8Badge, bool compactModeForIsland = false, bool combatClusterVisible = true)
        {
            _bossBarVisible = bossBarVisible;
            _showF8Badge = showF8Badge;
            _compactModeForIsland = compactModeForIsland;
            _combatClusterVisible = combatClusterVisible;
        }

        public bool IsCombatClusterVisible => _combatClusterVisible;
        public bool IsKeybindHelpExpanded => !_compactModeForIsland || _showFullKeybindHelp;
        public bool IsF8BadgeVisible => _showF8Badge && (!_compactModeForIsland || _showFullKeybindHelp);
        public bool IsGoldenHighlightActive => _goldenFlashRemaining > 0f;
        public float LeftColumnBottomY
        {
            get
            {
                if (_compactModeForIsland && !_showFullKeybindHelp) return 62f;
                if (_compactModeForIsland && !_combatClusterVisible) return 168f;
                if (_compactModeForIsland) return 218f;
                return 224f;
            }
        }

        public void SetKeybindHelpExpandedForTest(bool expanded) => _showFullKeybindHelp = expanded;

        public static string FormatFieldZonePrompt(int eligibleTargetCount)
            => eligibleTargetCount > 0
                ? $"DeepSeek 领域生效中（圈内 {eligibleTargetCount} 目标）— 按 [R] 领域坍缩爆发"
                : "DeepSeek 领域生效中（圈内无目标 · 按 [E] 铺新载体）";

#if UNITY_EDITOR
        public void ConfigureForEditor(CombatEventBus eventBus, CombatEncounterController encounter)
        {
            _eventBus = eventBus;
            _encounter = encounter;
        }
#endif

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();

            _cjkFont = Font.CreateDynamicFontFromOSFont(
                new[] { "PingFang SC", "Hiragino Sans GB", "Heiti SC", "STHeiti", "Arial" }, 24);
        }

        private void OnEnable()
        {
            if (_eventBus == null) return;
            _eventBus.TokenChanged += HandleTokenChanged;
            _eventBus.EligiblePayloadChanged += HandlePayloadChanged;
            _eventBus.BossTelemetryUpdated += HandleBossTelemetry;
            _eventBus.DamagePopRequested += HandleDamagePop;
            _eventBus.DialogueLineRequested += HandleDialogue;
            _eventBus.StatusBannerRequested += HandleBanner;
            _eventBus.HandoffExecuted += HandleHandoffExecuted;
        }

        private void OnDisable()
        {
            if (_eventBus == null) return;
            _eventBus.TokenChanged -= HandleTokenChanged;
            _eventBus.EligiblePayloadChanged -= HandlePayloadChanged;
            _eventBus.BossTelemetryUpdated -= HandleBossTelemetry;
            _eventBus.DamagePopRequested -= HandleDamagePop;
            _eventBus.DialogueLineRequested -= HandleDialogue;
            _eventBus.StatusBannerRequested -= HandleBanner;
            _eventBus.HandoffExecuted -= HandleHandoffExecuted;
        }

        private void OnDestroy()
        {
            if (_whiteTex != null) Destroy(_whiteTex);
            if (_cjkFont != null) Destroy(_cjkFont);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_encounter != null && !_encounter.IsInputPausedForUi
                && Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
            {
                _showFullKeybindHelp = !_showFullKeybindHelp;
            }

            if (_dialogueRemaining > 0f) _dialogueRemaining = Mathf.Max(0f, _dialogueRemaining - dt);
            if (_bannerRemaining > 0f) _bannerRemaining = Mathf.Max(0f, _bannerRemaining - dt);
            if (_goldenFlashRemaining > 0f) _goldenFlashRemaining = Mathf.Max(0f, _goldenFlashRemaining - dt);

            for (int i = _damagePops.Count - 1; i >= 0; i--)
            {
                _damagePops[i].Remaining -= dt;
                _damagePops[i].WorldPos += Vector3.up * (1.2f * dt);
                if (_damagePops[i].Remaining <= 0f) _damagePops.RemoveAt(i);
            }
        }

        private void OnGUI()
        {
            if (_encounter == null || _whiteTex == null) return;
            if (_encounter.BurstCinematic != null && _encounter.BurstCinematic.IsPlaying) return;
            EnsureStyles();

            Matrix4x4 prevMatrix = GUI.matrix;
            float scaleX = Screen.width / 1920f;
            float scaleY = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scaleX, scaleY, 1f));

            if (_bossBarVisible) DrawBossBar();
            if (_combatClusterVisible) DrawBottomCombatCluster();
            DrawKeybindLegend();
            DrawExperimentalLabOverlay();
            DrawGoldenHighlightOverlay();
            DrawBanner();
            DrawDialogueBubble();
            DrawDamageNumbers();

            GUI.matrix = prevMatrix;
        }

        private void DrawBossBar()
        {
            float barW = 780f;
            float x = (1920f - barW) * 0.5f;
            bool showAlertRow = _bossSnap.State == BossCombatState.RedSlamTelegraph
                || _bossSnap.State == BossCombatState.GoldChargeTelegraph
                || _bossSnap.State == BossCombatState.Broken
                || _bossSnap.State == BossCombatState.Defeated;
            float boxH = showAlertRow ? 132f : 92f;
            DrawBox(new Rect(x - 14f, 18f, barW + 28f, boxH), new Color(0.06f, 0.08f, 0.13f, 0.82f));

            string bossTitle = _encounter.Boss != null && _encounter.Boss.HasHardenedShell
                ? "死循环哨卫 · OOM 构造体  [过载外壳 · 用 E→R 破防]"
                : "死循环哨卫 · OOM 构造体";
            GUI.Label(new Rect(x, 22f, barW, 28f), bossTitle, _centerBoldStyle);

            float hpFrac = _bossSnap.MaxHp > 0 ? (float)_bossSnap.CurrentHp / _bossSnap.MaxHp : 0f;
            DrawBar(new Rect(x, 54f, barW, 24f), hpFrac, new Color(0.88f, 0.24f, 0.30f, 1f));
            GUI.Label(new Rect(x, 52f, barW, 26f), $"{_bossSnap.CurrentHp} / {_bossSnap.MaxHp}", _centerBoldStyle);

            float toughFrac = _bossSnap.MaxToughness > 0.01f ? _bossSnap.CurrentToughness / _bossSnap.MaxToughness : 0f;
            Color toughCol = _bossSnap.State == BossCombatState.Broken
                ? (_bossSnap.BreakKind == BossBreakKind.OverloadBreak ? new Color(0.24f, 0.88f, 1f, 1f) : new Color(0.28f, 0.66f, 0.74f, 1f))
                : new Color(0.95f, 0.78f, 0.22f, 1f);
            DrawBar(new Rect(x, 84f, barW, 12f), _bossSnap.State == BossCombatState.Broken ? (1f - _bossSnap.StateProgress) : toughFrac, toughCol);

            if (showAlertRow)
            {
                bool hasOrb = _eligiblePayload != null && _eligiblePayload.IsActive && _eligiblePayload.Type == PayloadType.ChargeOrb;
                Color alertBg = GetBossAlertColor(_bossSnap.State, _bossSnap.BreakKind, hasOrb);
                Rect alertRect = new Rect(x, 102f, barW, 34f);
                DrawBox(alertRect, alertBg);
                GUI.Label(alertRect, GetBossActionPrompt(_bossSnap, hasOrb, _compactModeForIsland), _centerBoldStyle);
            }

            if (IsF8BadgeVisible)
            {
                // On MainIsland stack neatly below the top-right crystals pill (y=18..92) to avoid overlap.
                string goldMode = _bossSnap.GoldTelegraphDurationSeconds > 2.65f ? "2.8s 默认" : "2.5s 挑战";
                Rect f8Rect = _compactModeForIsland
                    ? new Rect(1520f, 98f, 380f, 34f)
                    : new Rect(1676f, 18f, 222f, 34f);
                DrawBox(f8Rect, new Color(0.06f, 0.08f, 0.13f, 0.78f));
                GUI.Label(new Rect(f8Rect.x, f8Rect.y + 2f, f8Rect.width, 30f), $"[F8] 金光: {goldMode}", _centerBoldStyle);
            }
        }

        private void DrawBottomCombatCluster()
        {
            float w = 720f;
            float x = (1920f - w) * 0.5f;
            float y = 928f;
            DrawBox(new Rect(x - 16f, y - 12f, w + 32f, 134f), new Color(0.06f, 0.08f, 0.13f, 0.84f));

            // 1. Active ContextPayload bar (maturity + golden window 65%-90% highlight).
            Rect ctxRect = new Rect(x, y, w, 32f);
            if (_eligiblePayload != null && _eligiblePayload.IsActive)
            {
                if (_eligiblePayload.Type == PayloadType.ChargeOrb)
                {
                    float gMin = _encounter.Mods.GoldenWindowMin;
                    float gMax = _encounter.Mods.GoldenWindowMax;
                    bool golden = _eligiblePayload.IsInGoldenWindow(gMin, gMax);
                    if (golden)
                    {
                        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 16f);
                        DrawBox(new Rect(ctxRect.x - 4f, ctxRect.y - 4f, ctxRect.width + 8f, ctxRect.height + 8f),
                            new Color(1.0f, 0.88f, 0.20f, pulse));
                    }

                    DrawBar(ctxRect, _eligiblePayload.Maturity, golden ? new Color(1.0f, 0.84f, 0.18f, 1f) : new Color(0.22f, 0.68f, 1.0f, 1f));
                    DrawBox(new Rect(ctxRect.x + ctxRect.width * gMin, ctxRect.y, ctxRect.width * (gMax - gMin), 4f), new Color(1f, 0.96f, 0.35f, 1f));
                    string msg = golden
                        ? $"★ 黄金窗 ({_eligiblePayload.Maturity * 100f:F0}%) — 立刻按 [R] (+{10 + _encounter.Mods.GoldenHandoffExtraHitRefund} Token)"
                        : $"DeepSeek [{_eligiblePayload.EffortTier}] 水核 {_eligiblePayload.Maturity * 100f:F0}% — [R] 瞬移引爆";
                    GUI.Label(ctxRect, msg, _centerBoldStyle);
                }
                else if (_eligiblePayload.Type == PayloadType.TargetMark)
                {
                    float frac = _eligiblePayload.MaxRecordedHits > 0 ? (float)_eligiblePayload.RecordedHits / _eligiblePayload.MaxRecordedHits : 0f;
                    DrawBar(ctxRect, frac, new Color(1.0f, 0.56f, 0.20f, 1f));
                    string msg = _eligiblePayload.RecordedHits >= _eligiblePayload.MaxRecordedHits
                        ? $"★ 断点满层 ({_eligiblePayload.RecordedHits}/{_eligiblePayload.MaxRecordedHits}) — 下刀近战终结 或 [R] 追踪弹幕"
                        : $"Claude 断点标记 ({_eligiblePayload.RecordedHits}/{_eligiblePayload.MaxRecordedHits}) — 普攻叠层 或 [R] 追踪";
                    GUI.Label(ctxRect, msg, _centerBoldStyle);
                }
                else
                {
                    int zoneTargets = _encounter.GetCollapsibleFieldZoneTargetCount(_eligiblePayload);
                    Color zoneBarCol = zoneTargets > 0
                        ? new Color(0.25f, 0.78f, 0.92f, 1f)
                        : new Color(0.22f, 0.34f, 0.42f, 0.85f);
                    DrawBar(ctxRect, 1f - _eligiblePayload.Maturity, zoneBarCol);
                    GUI.Label(ctxRect, FormatFieldZonePrompt(zoneTargets), _centerBoldStyle);
                }
            }
            else
            {
                DrawBox(ctxRect, new Color(0.16f, 0.19f, 0.25f, 0.75f));
                string holdHint = _encounter.IsHoldingSkillE
                    ? $"长按 E 思考强度: [{_encounter.PreviewHoldEffortTier}]（松手释放 / 闪避取消）"
                    : "无活跃载体 — 按 [E] 铺水核/标记（[R] 待命）";
                GUI.Label(ctxRect, holdHint, _centerBoldStyle);
            }

            // 2. Shared Token bar with 60-Q notch.
            Rect tokRect = new Rect(x, y + 40f, w, 30f);
            float tokFrac = _tokenMax > 0 ? (float)_tokenCurrent / _tokenMax : 0f;
            bool canQ = _tokenCurrent >= CombatBalanceDefaults.BurstQTokenCost && _encounter.BurstQCooldownRemaining <= 0f;
            DrawBar(tokRect, tokFrac, canQ ? new Color(0.26f, 0.92f, 0.74f, 1f) : new Color(0.26f, 0.62f, 0.96f, 1f));
            DrawBox(new Rect(tokRect.x + tokRect.width * 0.60f, tokRect.y - 2f, 3f, tokRect.height + 4f), Color.white);
            string qStatus = canQ ? " | [Q] 就绪!" : (_encounter.BurstQCooldownRemaining > 0f ? $" | Q CD {_encounter.BurstQCooldownRemaining:F1}s" : " | Q 需 60");
            GUI.Label(tokRect, $"共享 Token: {_tokenCurrent} / {_tokenMax}{qStatus}", _centerBoldStyle);

            // 3. Player HP & Active Party Badges.
            Rect hpRect = new Rect(x, y + 80f, 360f, 26f);
            DrawBar(hpRect, (float)_encounter.PlayerHp / Mathf.Max(1, _encounter.PlayerMaxHp), new Color(0.32f, 0.84f, 0.44f, 1f));
            GUI.Label(new Rect(hpRect.x + 8f, hpRect.y + 1f, hpRect.width - 16f, 24f), $"HP {_encounter.PlayerHp} / {_encounter.PlayerMaxHp}", _smallStyle);

            bool isDeep = _encounter.ActiveCharacterId == CharacterIds.DeepSeek;
            DrawBox(new Rect(x + 380f, y + 78f, 165f, 32f), isDeep ? new Color(0.18f, 0.54f, 0.96f, 0.95f) : new Color(0.16f, 0.20f, 0.28f, 0.8f));
            GUI.Label(new Rect(x + 380f, y + 80f, 165f, 28f), $"[1] 蓝鲸娘 ({_encounter.DeepSeekChainFocusStacks}/{_encounter.Mods.MaxChainFocusStacks})", _centerBoldStyle);

            DrawBox(new Rect(x + 555f, y + 78f, 165f, 32f), !isDeep ? new Color(0.95f, 0.50f, 0.20f, 0.95f) : new Color(0.16f, 0.20f, 0.28f, 0.8f));
            GUI.Label(new Rect(x + 555f, y + 80f, 165f, 28f), "[2] Claude", _centerBoldStyle);
        }

        private void DrawKeybindLegend()
        {
            if (_compactModeForIsland && !_showFullKeybindHelp)
            {
                DrawBox(new Rect(20f, 18f, 178f, 36f), new Color(0.06f, 0.08f, 0.13f, 0.70f));
                GUI.Label(new Rect(24f, 20f, 170f, 32f), "[H] 键位说明", _centerBoldStyle);
                return;
            }

            string f6Hint = (Application.isEditor || Debug.isDebugBuild) ? " · F6 切场" : string.Empty;
            string legend;
            float h;
            if (_compactModeForIsland && !_combatClusterVisible)
            {
                legend = "算力群岛 · 营地（[H] 收起）\n" +
                         "WASD 移动 · Space 跳/滑翔\n" +
                         "1/2 切人 · F 对话/出征\n" +
                         $"Esc/Alt 放/锁鼠{f6Hint}";
                h = 142f;
            }
            else if (_compactModeForIsland)
            {
                legend = "算力群岛键位（[H] 收起）\n" +
                         "WASD 移动 · Space 跳/空中滑翔\n" +
                         "左键 普攻 · 右键/Shift 闪避\n" +
                         "E 蓄力 · R 接力 · Q 大招\n" +
                         "1/2 切人 · F 互动 · Tab 锁敌\n" +
                         $"F7 实验场 · F8 金光 · F9 震屏{f6Hint}";
                h = 192f;
            }
            else
            {
                legend = "M1 战斗键位\n" +
                         "WASD 移动 · Space 跳/滑翔\n" +
                         "左键 普攻 · 右键/Shift 闪避\n" +
                         "E 点/长按蓄力 · R 接力 · Q 大招\n" +
                         "1/2 切人 · Tab 锁敌\n" +
                         "Esc/Alt 放/锁鼠 (左键回锁)\n" +
                         $"F5 重开{f6Hint} · F9 震屏";
                h = 198f;
            }

            DrawBox(new Rect(20f, 18f, 336f, h), new Color(0.06f, 0.08f, 0.13f, 0.76f));
            GUI.Label(new Rect(34f, 26f, 312f, h - 14f), legend, _smallStyle);
        }

        private void DrawGoldenHighlightOverlay()
        {
            if (_goldenFlashRemaining <= 0f) return;
            float alpha = Mathf.Clamp01(_goldenFlashRemaining / 0.48f);
            Color edgeCol = new Color(1.0f, 0.86f, 0.22f, 0.34f * alpha);
            float t = 14f;
            DrawBox(new Rect(0f, 0f, 1920f, t), edgeCol);
            DrawBox(new Rect(0f, 1080f - t, 1920f, t), edgeCol);
            DrawBox(new Rect(0f, 0f, t, 1080f), edgeCol);
            DrawBox(new Rect(1920f - t, 0f, t, 1080f), edgeCol);

            if (!_encounter.IsInputPausedForUi && !string.IsNullOrEmpty(_goldenStampText))
            {
                Rect stamp = new Rect(640f, 212f, 640f, 44f);
                DrawBox(stamp, new Color(0.56f, 0.40f, 0.04f, 0.88f * alpha));
                Color prev = GUI.color;
                GUI.color = new Color(1f, 0.96f, 0.72f, alpha);
                GUI.Label(stamp, _goldenStampText, _centerBoldStyle);
                GUI.color = prev;
            }
        }

        private void DrawExperimentalLabOverlay()
        {
            ExperimentalCombatLab lab = _encounter.Lab;
            if (lab == null || !lab.IsEnabled) return;

            if (lab.IsDeepThinkActive)
            {
                Color blueEdge = new Color(0.20f, 0.72f, 1.0f, 0.26f);
                DrawBox(new Rect(0f, 0f, 1920f, 10f), blueEdge);
                DrawBox(new Rect(0f, 1070f, 1920f, 10f), blueEdge);
            }

            if (!_combatClusterVisible || _encounter.IsInputPausedForUi) return;

            float x = 584f;
            float y = 858f;
            float w = 752f;
            DrawBox(new Rect(x, y, w, 50f), new Color(0.10f, 0.08f, 0.22f, 0.86f));
            string status = ExperimentalLabCatalog.GetDisplayLabel(lab.Mode);
            if (ExperimentalLabCatalog.UsesPromptInjection(lab.Mode) && lab.PromptInjection.IsCorrupted)
            {
                status = $"⚠ 提示词注入 {lab.PromptInjection.RemainingSeconds:F1}s（2x 耗蓝 / 2x 伤害）";
            }

            GUI.Label(new Rect(x + 12f, y + 2f, w - 24f, 24f), $"[F7] {status}", _centerBoldStyle);
            if (ExperimentalLabCatalog.UsesContextOverflow(lab.Mode))
            {
                Rect ovRect = new Rect(x + 16f, y + 28f, w - 32f, 16f);
                Color ovCol = lab.Overflow.IsReady ? new Color(1.0f, 0.86f, 0.20f, 1f) : new Color(0.92f, 0.50f, 0.24f, 1f);
                DrawBar(ovRect, lab.Overflow.FillRatio, ovCol);
                string ovTxt = lab.Overflow.IsReady
                    ? $"★ Claude 上下文溢出就绪 ({lab.Overflow.StoredDamage}) — 下次 R/Q 清算!"
                    : $"Claude 上下文记忆池: {lab.Overflow.StoredDamage} / {lab.Overflow.Capacity}";
                GUI.Label(new Rect(ovRect.x, ovRect.y - 3f, ovRect.width, 22f), ovTxt, _centerBoldStyle);
            }
        }

        private void DrawBanner()
        {
            if (_encounter.IsInputPausedForUi || _bannerRemaining <= 0f || string.IsNullOrEmpty(_bannerText)) return;
            DrawBox(new Rect(560f, 160f, 800f, 38f), new Color(0.08f, 0.11f, 0.18f, 0.88f));
            GUI.Label(new Rect(560f, 162f, 800f, 34f), _bannerText, _centerBoldStyle);
        }

        private void DrawDialogueBubble()
        {
            if (_encounter.IsInputPausedForUi || _dialogueRemaining <= 0f || _activeDialogue == null) return;
            Color accent = _activeDialogue.SpeakerId == CharacterIds.Claude
                ? new Color(0.95f, 0.52f, 0.22f, 1f)
                : new Color(0.22f, 0.66f, 1.0f, 1f);
            Rect box = new Rect(1280f, 760f, 600f, 108f);
            DrawBox(box, new Color(0.06f, 0.08f, 0.13f, 0.88f));
            DrawBox(new Rect(box.x, box.y, 8f, box.height), accent);
            GUI.Label(new Rect(box.x + 20f, box.y + 10f, box.width - 30f, 30f), _activeDialogue.SpeakerName, _labelStyle);
            GUI.Label(new Rect(box.x + 20f, box.y + 42f, box.width - 30f, 58f), _activeDialogue.Text, _smallStyle);
        }

        private void DrawDamageNumbers()
        {
            if (_mainCamera == null) _mainCamera = Camera.main;
            if (_mainCamera == null) return;
            for (int i = 0; i < _damagePops.Count; i++)
            {
                FloatingDamage pop = _damagePops[i];
                Vector3 sp = _mainCamera.WorldToScreenPoint(pop.WorldPos);
                if (sp.z <= 0f) continue;
                float vx = (sp.x / Screen.width) * 1920f;
                float vy = ((Screen.height - sp.y) / Screen.height) * 1080f;
                Color prev = GUI.color;
                GUI.color = GetDamageColor(pop.Kind);
                string prefix = pop.Kind == DamagePopKind.GoldenHandoff ? "★ " : (pop.Kind == DamagePopKind.PlayerHit ? "-" : "");
                GUI.Label(new Rect(vx - 80f, vy - 20f, 160f, 40f), $"{prefix}{pop.Amount}", _damageStyle);
                GUI.color = prev;
            }
        }

        private void DrawBox(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = prev;
        }

        private void DrawBar(Rect rect, float fill, Color fillColor)
        {
            DrawBox(rect, new Color(0.14f, 0.17f, 0.23f, 0.92f));
            float clamped = Mathf.Clamp01(fill);
            if (clamped > 0.001f) DrawBox(new Rect(rect.x, rect.y, rect.width * clamped, rect.height), fillColor);
        }

        private void EnsureStyles()
        {
            if (_labelStyle != null) return;
            _labelStyle = new GUIStyle(GUI.skin.label) { font = _cjkFont, fontSize = 22, fontStyle = FontStyle.Bold };
            _labelStyle.normal.textColor = Color.white;
            _centerBoldStyle = new GUIStyle(_labelStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 20 };
            _smallStyle = new GUIStyle(_labelStyle) { fontSize = 18, fontStyle = FontStyle.Normal, wordWrap = true };
            _damageStyle = new GUIStyle(_labelStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 30 };
        }

        private static string GetBossActionPrompt(in BossTelemetrySnapshot snap, bool hasOrb, bool compactModeForIsland)
        {
            switch (snap.State)
            {
                case BossCombatState.RedSlamTelegraph:
                    return $"红光重击 {snap.StateRemainingSeconds:F1}s — [右键/Shift] 极限闪避 (+25 Token) 或跑出红圈";
                case BossCombatState.GoldChargeTelegraph:
                    return hasOrb
                        ? $"★ 金光蓄力 {snap.StateRemainingSeconds:F1}s — 已有水核：立刻按 [R] 打断进 5s 过载破防！"
                        : $"★ 金光蓄力 {snap.StateRemainingSeconds:F1}s — 点 [E] 铺水核再 [R] 打断，或躲柱后掩体";
                case BossCombatState.Broken:
                    return snap.BreakKind == BossBreakKind.OverloadBreak
                        ? $"★ 过载破防 {snap.StateRemainingSeconds:F1}s (1.55x 易伤) — 倾泻 [Q] 或满蓄力水核！"
                        : $"失衡破韧 {snap.StateRemainingSeconds:F1}s (1.25x 易伤)";
                case BossCombatState.Defeated:
                    return compactModeForIsland ? "★ OOM 构造体已击破！" : "已击败 — 按 [F5] 立即重开";
                default:
                    return string.Empty;
            }
        }

        private static Color GetBossAlertColor(BossCombatState state, BossBreakKind breakKind, bool hasOrb)
        {
            switch (state)
            {
                case BossCombatState.RedSlamTelegraph: return new Color(0.68f, 0.14f, 0.18f, 0.88f);
                case BossCombatState.GoldChargeTelegraph:
                    return hasOrb ? new Color(0.76f, 0.56f, 0.08f, 0.94f) : new Color(0.54f, 0.40f, 0.08f, 0.88f);
                case BossCombatState.Broken:
                    return breakKind == BossBreakKind.OverloadBreak ? new Color(0.10f, 0.48f, 0.68f, 0.90f) : new Color(0.14f, 0.34f, 0.44f, 0.84f);
                default:
                    return new Color(0.18f, 0.22f, 0.28f, 0.84f);
            }
        }

        private static Color GetDamageColor(DamagePopKind kind)
        {
            switch (kind)
            {
                case DamagePopKind.GoldenHandoff: return new Color(1.0f, 0.88f, 0.20f, 1f);
                case DamagePopKind.NaturalDetonation: return new Color(0.28f, 0.82f, 1.0f, 1f);
                case DamagePopKind.MeleeFinisher: return new Color(1.0f, 0.45f, 0.18f, 1f);
                case DamagePopKind.BurstQ: return new Color(1.0f, 0.72f, 0.95f, 1f);
                case DamagePopKind.PlayerHit: return new Color(1.0f, 0.25f, 0.28f, 1f);
                default: return Color.white;
            }
        }

        private void HandleTokenChanged(int cur, int max) { _tokenCurrent = cur; _tokenMax = max; }
        private void HandlePayloadChanged(ContextPayload p) => _eligiblePayload = p;
        private void HandleBossTelemetry(BossTelemetrySnapshot snap) => _bossSnap = snap;
        private void HandleDialogue(DialogueLine line) { _activeDialogue = line; _dialogueRemaining = line != null ? line.DisplaySeconds : 0f; }
        private void HandleBanner(string text) { _bannerText = text; _bannerRemaining = 2.8f; }
        private void HandleHandoffExecuted(HandoffResult result, int _)
        {
            if (result == null || !result.IsGolden) return;
            _goldenFlashRemaining = 0.48f;
            _goldenStampText = result.InterruptedBoss
                ? "★ OVERLOAD INTERRUPT · 完美打断！"
                : "★ GOLDEN HANDOFF · 黄金接力！";
        }
        private void HandleDamagePop(Vector3 pos, int amt, DamagePopKind kind)
        {
            _damagePops.Add(new FloatingDamage { WorldPos = pos, Amount = amt, Kind = kind, Remaining = 0.85f });
        }
    }
}
