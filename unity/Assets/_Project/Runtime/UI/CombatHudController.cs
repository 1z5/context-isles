using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.World;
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
        private const float BannerBoxWidth = 900f;
        private const float BannerTextWidth = 860f;
        private const float BannerMinHeight = 38f;
        private const float BannerVerticalPadding = 14f;

        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private CombatEncounterController _encounter;
        [SerializeField] private MainIslandExpeditionController _expedition;
        [SerializeField] private CharacterPortraitSetSO[] _publicPortraitSets = Array.Empty<CharacterPortraitSetSO>();

        private ICharacterPortraitProvider _portraitProvider;
        private readonly CampDialogueBustOverlay _campOverlay = new CampDialogueBustOverlay();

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
        private float _dialogueElapsed;
        private CharacterEmotion _lastAppliedDialogueEmotion;
        private int _activeDialogueFrame = -1;
        private PartyCharacterSwitcher _partySwitcher;
        private string _bannerText = string.Empty;
        private float _bannerRemaining;
        private float _goldenFlashRemaining;
        private string _goldenStampText = string.Empty;

        private Texture2D _whiteTex;
        private Font _cjkFont;
        private bool _ownsCjkFont;
        private Camera _mainCamera;
        private ThirdPersonMover _cachedPlayerMover;
        private CampPartnerNpc _cachedCampNpc;
        private GUIStyle _labelStyle;
        private GUIStyle _centerBoldStyle;
        private GUIStyle _bannerMeasureStyle;
        private GUIStyle _damageStyle;
        private GUIStyle _smallStyle;
        private bool _bossBarVisible = true;
        private bool _showF8Badge = true;
        private bool _compactModeForIsland;
        private bool _combatClusterVisible = true;
        private bool _showFullKeybindHelp;
        private int _trackedEliteGoldId = -1;
        private float _trackedEliteGoldStartTime;

        public void ConfigureVisibility(bool bossBarVisible, bool showF8Badge, bool compactModeForIsland = false, bool combatClusterVisible = true)
        {
            _bossBarVisible = bossBarVisible;
            _showF8Badge = showF8Badge;
            _compactModeForIsland = compactModeForIsland;
            _combatClusterVisible = combatClusterVisible;
            RefreshDialoguePortraitState();
        }

        public bool IsBossBarVisible => _bossBarVisible;
        public bool IsCombatClusterVisible => _combatClusterVisible;
        public bool IsKeybindHelpExpanded => !_compactModeForIsland || _showFullKeybindHelp;
        public bool IsF8BadgeVisible => _showF8Badge && (!_compactModeForIsland || _showFullKeybindHelp);
        public bool IsGoldenHighlightActive => _goldenFlashRemaining > 0f;
        public bool HasActiveChargeOrb => _eligiblePayload != null && _eligiblePayload.IsActive && _eligiblePayload.Type == PayloadType.ChargeOrb;
        public float LastMeasuredBannerHeight { get; private set; }
        public string ActiveBannerText => _bannerRemaining > 0f ? _bannerText : string.Empty;
        public string ActiveCharacterId => ResolveExpedition() != null
            ? ResolveExpedition().ActiveCharacterId
            : (_encounter != null ? _encounter.ActiveCharacterId : CharacterIds.DeepSeek);
        public DialogueLine ActiveDialogue => _dialogueRemaining > 0f ? _activeDialogue : null;
        public bool HasActiveDialogueBubble => _dialogueRemaining > 0f && _activeDialogue != null;
        public bool IsCampDialogueActive => IsDailyCampMode && HasActiveDialogueBubble
            && _activeDialogue.IsExplicitCampChat && (_encounter == null || !_encounter.IsInputPausedForUi);
        public bool HasActiveDialoguePortrait { get; private set; }
        public bool EnableCampBustPortraitExperiment
        {
            get => _campOverlay.EnableCampBustPortraitExperiment;
            set
            {
                _campOverlay.EnableCampBustPortraitExperiment = value;
                RefreshDialoguePortraitState();
            }
        }
        public bool IsCampBustPortraitVisible => _campOverlay.IsCampBustPortraitVisible;
        public Rect LastCampBustDrawRect => _campOverlay.LastCampBustDrawRect;
        public Rect LastCampBustScreenPixelRect => _campOverlay.LastCampBustScreenPixelRect;
        public ICharacterPortraitProvider PortraitProvider => EnsurePortraitProvider();
        public void SetPortraitProvider(ICharacterPortraitProvider provider)
        {
            _portraitProvider = provider;
            RefreshDialoguePortraitState();
        }
        public void SetPortraitProviderForTest(ICharacterPortraitProvider provider) => SetPortraitProvider(provider);
        public void SetExpeditionForEditor(MainIslandExpeditionController expedition) => _expedition = expedition;
        public void ClearFloatingDamageNumbers() => _damagePops.Clear();
        public void DismissCampDialogue() => DismissActiveDialogue();
        public void ClearBannerAndDialogue()
        {
            _bannerText = string.Empty;
            _bannerRemaining = 0f;
            _goldenFlashRemaining = 0f;
            _goldenStampText = string.Empty;
            DismissActiveDialogue();
        }
        private bool IsDailyCampMode => _compactModeForIsland && !_combatClusterVisible;
        private bool IsCleanDailyShell => ResolveExpedition() != null && ResolveExpedition().IsDailyModeActive;

        public CombatPromptOutput ResolveCurrentCombatPrompt()
            => CombatActionPromptResolver.Resolve(BuildPromptInput(overrideEliteGold: false, eliteGoldRemainingSec: 0f));

        public CombatPromptOutput ResolveEliteGoldPrompt(float goldRemainingSeconds)
            => CombatActionPromptResolver.Resolve(BuildPromptInput(overrideEliteGold: true, eliteGoldRemainingSec: goldRemainingSeconds));

        public float GetTrackedEliteGoldRemainingSeconds(int entityId)
        {
            if (_trackedEliteGoldId != entityId)
            {
                _trackedEliteGoldId = entityId;
                _trackedEliteGoldStartTime = Time.time;
            }

            return Mathf.Clamp(2.8f - (Time.time - _trackedEliteGoldStartTime), 0f, 2.8f);
        }

        public void ResetTrackedEliteGold() => _trackedEliteGoldId = -1;
        public float LeftColumnBottomY
        {
            get
            {
                if (_compactModeForIsland && !_showFullKeybindHelp) return 62f;
                if (_compactModeForIsland && !_combatClusterVisible) return 168f;
                if (_compactModeForIsland) return 262f;
                return 268f;
            }
        }

        public void SetKeybindHelpExpandedForTest(bool expanded) => _showFullKeybindHelp = expanded;

        public float ComputeBannerBoxHeight(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            GUIStyle style = GetBannerMeasureStyle();
            float measured = 0f;
            if (style != null)
            {
                try { measured = style.CalcHeight(new GUIContent(text), BannerTextWidth); }
                catch { measured = 0f; }
            }

            float estimated = EstimateWrappedTextHeight(text, BannerTextWidth, 20f);
            float contentHeight = Mathf.Max(measured, estimated);
            return Mathf.Max(BannerMinHeight, Mathf.Ceil(contentHeight) + BannerVerticalPadding);
        }

        public static string FormatFieldZonePrompt(int eligibleTargetCount)
            => eligibleTargetCount > 0
                ? $"DeepSeek 领域生效中（圈内 {eligibleTargetCount} 目标）— 按 [R] 接力坍缩"
                : "DeepSeek 领域生效中（圈内无目标 · 按 [E] 铺水核）";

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

            _cjkFont = RuntimeUiFontProvider.AcquireFont(24, out _ownsCjkFont);
        }

        private void OnEnable()
        {
            if (_eventBus != null)
            {
                _eventBus.TokenChanged += HandleTokenChanged;
                _eventBus.EligiblePayloadChanged += HandlePayloadChanged;
                _eventBus.BossTelemetryUpdated += HandleBossTelemetry;
                _eventBus.DamagePopRequested += HandleDamagePop;
                _eventBus.DialogueLineRequested += HandleDialogue;
                _eventBus.StatusBannerRequested += HandleBanner;
                _eventBus.HandoffExecuted += HandleHandoffExecuted;
            }

            if (_partySwitcher == null) _partySwitcher = FindAnyObjectByType<PartyCharacterSwitcher>();
            if (_partySwitcher != null) _partySwitcher.CharacterSwitched += HandleCharacterSwitched;
        }

        private void OnDisable()
        {
            if (_eventBus != null)
            {
                _eventBus.TokenChanged -= HandleTokenChanged;
                _eventBus.EligiblePayloadChanged -= HandlePayloadChanged;
                _eventBus.BossTelemetryUpdated -= HandleBossTelemetry;
                _eventBus.DamagePopRequested -= HandleDamagePop;
                _eventBus.DialogueLineRequested -= HandleDialogue;
                _eventBus.StatusBannerRequested -= HandleBanner;
                _eventBus.HandoffExecuted -= HandleHandoffExecuted;
            }

            if (_partySwitcher != null) _partySwitcher.CharacterSwitched -= HandleCharacterSwitched;
        }

        private void OnDestroy()
        {
            _campOverlay.Dispose();
            if (_whiteTex != null) Destroy(_whiteTex);
            RuntimeUiFontProvider.ReleaseIfOwned(ref _cjkFont, ref _ownsCjkFont);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_encounter != null && !_encounter.IsInputPausedForUi && !IsCleanDailyShell
                && Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
            {
                _showFullKeybindHelp = !_showFullKeybindHelp;
            }

            if (_dialogueRemaining > 0f)
            {
                _dialogueElapsed += dt;
                _dialogueRemaining = Mathf.Max(0f, _dialogueRemaining - dt);
                if (_dialogueRemaining <= 0f)
                {
                    DismissActiveDialogue();
                }
                else if (IsCampDialogueActive
                    && _campOverlay.ShouldDismissForPlayerMotion(
                        ResolvePlayerTransform(), ResolvePlayerMover(), ResolveMainCamera(), ResolveCampNpcTransform(), dt))
                {
                    DismissActiveDialogue();
                }
                else if (_activeDialogue != null)
                {
                    CharacterEmotion activeEmo = _activeDialogue.ResolveEmotionAt(_dialogueElapsed);
                    if (activeEmo != _lastAppliedDialogueEmotion)
                    {
                        _lastAppliedDialogueEmotion = activeEmo;
                        ApplyMidLineExpressionToSpeaker(_activeDialogue.SpeakerId, activeEmo, Mathf.Max(0.8f, _dialogueRemaining));
                        RefreshDialoguePortraitState();
                    }
                }
            }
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
            if (ResolveExpedition() != null && ResolveExpedition().IsPhotoHudHidden) return;
            EnsureStyles();

            Matrix4x4 prevMatrix = GUI.matrix;
            float scaleX = Screen.width / 1920f;
            float scaleY = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scaleX, scaleY, 1f));

            if (_bossBarVisible) DrawBossBar();
            if (_combatClusterVisible) DrawBottomCombatCluster();
            if (!IsCleanDailyShell) DrawKeybindLegend();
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
                ? "死循环哨卫 · OOM 构造体  [过载外壳]"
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
                CombatPromptOutput prompt = ResolveCurrentCombatPrompt();
                Color alertBg = GetBossAlertColor(_bossSnap.State, _bossSnap.BreakKind, prompt.HighlightsInterruptR);
                Rect alertRect = new Rect(x, 102f, barW, 34f);
                DrawBox(alertRect, alertBg);
                GUI.Label(alertRect, GetBossActionPrompt(_bossSnap, prompt, _compactModeForIsland), _centerBoldStyle);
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

            // 1. Active ContextPayload bar — shares CombatActionPromptResolver with top Boss/Elite alert strip.
            Rect ctxRect = new Rect(x, y, w, 32f);
            CombatPromptInput promptInput = BuildPromptInput(overrideEliteGold: false, eliteGoldRemainingSec: 0f);
            CombatPromptOutput resolvedPrompt = CombatActionPromptResolver.Resolve(promptInput);

            if (promptInput.TargetInGoldTelegraph && !resolvedPrompt.HighlightsInterruptR)
            {
                DrawBox(ctxRect, new Color(0.46f, 0.34f, 0.08f, 0.88f));
                GUI.Label(ctxRect, resolvedPrompt.BottomActionText, _centerBoldStyle);
            }
            else if (_eligiblePayload != null && _eligiblePayload.IsActive)
            {
                if (_eligiblePayload.Type == PayloadType.ChargeOrb)
                {
                    float gMin = _encounter.Mods.GoldenWindowMin;
                    float gMax = _encounter.Mods.GoldenWindowMax;
                    bool golden = _eligiblePayload.IsInGoldenWindow(gMin, gMax);
                    if (golden || resolvedPrompt.HighlightsInterruptR)
                    {
                        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 16f);
                        DrawBox(new Rect(ctxRect.x - 4f, ctxRect.y - 4f, ctxRect.width + 8f, ctxRect.height + 8f),
                            new Color(1.0f, 0.88f, 0.20f, pulse));
                    }

                    DrawBar(ctxRect, _eligiblePayload.Maturity, golden ? new Color(1.0f, 0.84f, 0.18f, 1f) : new Color(0.22f, 0.68f, 1.0f, 1f));
                    DrawBox(new Rect(ctxRect.x + ctxRect.width * gMin, ctxRect.y, ctxRect.width * (gMax - gMin), 4f), new Color(1f, 0.96f, 0.35f, 1f));
                    GUI.Label(ctxRect, resolvedPrompt.BottomActionText, _centerBoldStyle);
                }
                else if (_eligiblePayload.Type == PayloadType.TargetMark)
                {
                    float frac = _eligiblePayload.MaxRecordedHits > 0 ? (float)_eligiblePayload.RecordedHits / _eligiblePayload.MaxRecordedHits : 0f;
                    DrawBar(ctxRect, frac, new Color(1.0f, 0.56f, 0.20f, 1f));
                    GUI.Label(ctxRect, resolvedPrompt.BottomActionText, _centerBoldStyle);
                }
                else
                {
                    int zoneTargets = promptInput.CollapsibleFieldZoneTargets;
                    Color zoneBarCol = zoneTargets > 0
                        ? new Color(0.25f, 0.78f, 0.92f, 1f)
                        : new Color(0.22f, 0.34f, 0.42f, 0.85f);
                    DrawBar(ctxRect, 1f - _eligiblePayload.Maturity, zoneBarCol);
                    GUI.Label(ctxRect, resolvedPrompt.BottomActionText, _centerBoldStyle);
                }
            }
            else
            {
                DrawBox(ctxRect, new Color(0.16f, 0.19f, 0.25f, 0.75f));
                GUI.Label(ctxRect, resolvedPrompt.BottomActionText, _centerBoldStyle);
            }

            // 2. Shared Token bar with 60-Q notch.
            Rect tokRect = new Rect(x, y + 40f, w, 30f);
            float tokFrac = _tokenMax > 0 ? (float)_tokenCurrent / _tokenMax : 0f;
            int qCost = promptInput.BurstQTokenCost;
            bool canQ = _tokenCurrent >= qCost && _encounter.BurstQCooldownRemaining <= 0f;
            DrawBar(tokRect, tokFrac, canQ ? new Color(0.26f, 0.92f, 0.74f, 1f) : new Color(0.26f, 0.62f, 0.96f, 1f));
            DrawBox(new Rect(tokRect.x + tokRect.width * 0.60f, tokRect.y - 2f, 3f, tokRect.height + 4f), Color.white);
            string qStatus = canQ ? " | [Q] 就绪!" : (_encounter.BurstQCooldownRemaining > 0f ? $" | Q CD {_encounter.BurstQCooldownRemaining:F1}s" : $" | Q 需 {qCost}");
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
            float w = 396f;
            float h;
            if (_compactModeForIsland && !_combatClusterVisible)
            {
                legend = "算力群岛 · 营地（[H] 收起）\n" +
                         "WASD 移动 · Space 跳/滑翔\n" +
                         "1/2 切人 · F 对话/出征\n" +
                         $"Esc/Alt 放/锁鼠{f6Hint}";
                w = 336f;
                h = 142f;
            }
            else if (_compactModeForIsland)
            {
                legend = "算力群岛键位（[H] 收起）\n" +
                         "WASD 移动 · Space 跳/空中滑翔\n" +
                         "左键 普攻 · 右键/Shift 闪避\n" +
                         "E 铺水核/标记 · R 接力 · Q 大招\n" +
                         "1/2 切人 · F 互动 · Tab 锁敌\n" +
                         "倍率: 外壳普攻 45% · 过载破防 1.55x · 失衡 1.25x\n" +
                         $"F7 实验场 · F8 金光 · F9 震屏{f6Hint}";
                h = 236f;
            }
            else
            {
                legend = "M1 战斗键位\n" +
                         "WASD 移动 · Space 跳/滑翔\n" +
                         "左键 普攻 · 右键/Shift 闪避\n" +
                         "E 铺水核/标记 · R 接力 · Q 大招\n" +
                         "1/2 切人 · Tab 锁敌\n" +
                         "倍率: 外壳普攻 45% · 过载破防 1.55x · 失衡 1.25x\n" +
                         "Esc/Alt 放/锁鼠 (左键回锁)\n" +
                         $"F5 重开{f6Hint} · F9 震屏";
                h = 242f;
            }

            DrawBox(new Rect(20f, 18f, w, h), new Color(0.06f, 0.08f, 0.13f, 0.76f));
            GUI.Label(new Rect(34f, 26f, w - 24f, h - 14f), legend, _smallStyle);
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

            // Avoid stacking a second bilingual caption box when a status banner is already showing.
            if (!_encounter.IsInputPausedForUi && _bannerRemaining <= 0f && !string.IsNullOrEmpty(_goldenStampText))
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
                status = $"[提示词注入] {lab.PromptInjection.RemainingSeconds:F1}s（2x 耗蓝 / 2x 伤害）";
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
            if (_encounter.IsInputPausedForUi || IsCampDialogueActive || _bannerRemaining <= 0f || string.IsNullOrEmpty(_bannerText)) return;
            float boxHeight = ComputeBannerBoxHeight(_bannerText);
            LastMeasuredBannerHeight = boxHeight;
            float boxX = (1920f - BannerBoxWidth) * 0.5f;
            float textX = (1920f - BannerTextWidth) * 0.5f;
            DrawBox(new Rect(boxX, 160f, BannerBoxWidth, boxHeight), new Color(0.08f, 0.11f, 0.18f, 0.88f));
            GUI.Label(new Rect(textX, 164f, BannerTextWidth, boxHeight - 8f), _bannerText, _centerBoldStyle);
        }

        private void DrawDialogueBubble()
        {
            if (_encounter.IsInputPausedForUi || _dialogueRemaining <= 0f || _activeDialogue == null)
            {
                HasActiveDialoguePortrait = false;
                _campOverlay.ClearVisibleState();
                return;
            }

            if (IsCampDialogueActive)
            {
                CharacterEmotion activeEmo = _activeDialogue.ResolveEmotionAt(_dialogueElapsed);
                _campOverlay.DrawCampDialogue(_activeDialogue, EnsurePortraitProvider(), _whiteTex, _cjkFont, emotionOverride: activeEmo);
                HasActiveDialoguePortrait = _campOverlay.IsCampBustPortraitVisible;
                return;
            }

            _campOverlay.ClearVisibleState();
            if (IsDailyCampMode)
            {
                _campOverlay.DrawCompactCampSubtitle(_activeDialogue, _whiteTex, _cjkFont);
                HasActiveDialoguePortrait = EnsurePortraitProvider().TryResolvePortrait(
                    _activeDialogue.SpeakerId, _activeDialogue.Emotion, out Sprite campPortrait, out _) && campPortrait != null;
                return;
            }
            bool hasPortrait = EnsurePortraitProvider().TryResolvePortrait(
                _activeDialogue.SpeakerId,
                _activeDialogue.Emotion,
                out Sprite portrait,
                out Color accent);
            HasActiveDialoguePortrait = hasPortrait && portrait != null;

            if (HasActiveDialoguePortrait)
            {
                Rect box = new Rect(1196f, 756f, 684f, 114f);
                DrawBox(box, new Color(0.06f, 0.08f, 0.13f, 0.90f));
                DrawBox(new Rect(box.x, box.y, 8f, box.height), accent);
                CharacterPortraitDrawer.DrawFramedPortrait(
                    new Rect(box.x + 18f, box.y + 10f, 88f, 94f),
                    portrait,
                    accent,
                    _whiteTex);
                GUI.Label(new Rect(box.x + 120f, box.y + 12f, box.width - 134f, 30f), _activeDialogue.SpeakerName, _labelStyle);
                GUI.Label(new Rect(box.x + 120f, box.y + 44f, box.width - 134f, 62f), _activeDialogue.Text, _smallStyle);
                return;
            }

            // 3D-only / no-portrait mode: draw zero empty portrait frame.
            Rect compactBox = new Rect(1280f, 760f, 600f, 108f);
            DrawBox(compactBox, new Color(0.06f, 0.08f, 0.13f, 0.88f));
            DrawBox(new Rect(compactBox.x, compactBox.y, 8f, compactBox.height), accent);
            GUI.Label(new Rect(compactBox.x + 20f, compactBox.y + 10f, compactBox.width - 30f, 30f), _activeDialogue.SpeakerName, _labelStyle);
            GUI.Label(new Rect(compactBox.x + 20f, compactBox.y + 42f, compactBox.width - 30f, 58f), _activeDialogue.Text, _smallStyle);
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
            _centerBoldStyle = new GUIStyle(_labelStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 20, wordWrap = true };
            _smallStyle = new GUIStyle(_labelStyle) { fontSize = 18, fontStyle = FontStyle.Normal, wordWrap = true };
            _damageStyle = new GUIStyle(_labelStyle) { alignment = TextAnchor.MiddleCenter, fontSize = 30 };
        }

        private GUIStyle GetBannerMeasureStyle()
        {
            if (_centerBoldStyle != null) return _centerBoldStyle;
            if (_bannerMeasureStyle == null)
            {
                _bannerMeasureStyle = new GUIStyle
                {
                    font = _cjkFont,
                    fontSize = 20,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = true
                };
            }

            return _bannerMeasureStyle;
        }

        private static float EstimateWrappedTextHeight(string text, float maxWidth, float fontSize)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float safeWidth = Mathf.Max(64f, maxWidth);
            int totalLines = 0;
            float lineWidth = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n')
                {
                    totalLines += Mathf.Max(1, Mathf.CeilToInt(lineWidth / safeWidth));
                    lineWidth = 0f;
                    continue;
                }

                lineWidth += c > 0x00FF ? (fontSize * 1.05f) : (fontSize * 0.58f);
            }

            totalLines += Mathf.Max(1, Mathf.CeilToInt(lineWidth / safeWidth));
            return totalLines * (fontSize * 1.30f);
        }

        private CombatPromptInput BuildPromptInput(bool overrideEliteGold, float eliteGoldRemainingSec)
        {
            int eCost = _encounter != null && _encounter.Lab != null
                ? _encounter.Lab.ScaleSkillTokenCost(CombatBalanceDefaults.DeepSeekLow.TokenCost)
                : CombatBalanceDefaults.DeepSeekLow.TokenCost;
            int qCost = _encounter != null && _encounter.Lab != null
                ? _encounter.Lab.ScaleSkillTokenCost(CombatBalanceDefaults.BurstQTokenCost)
                : CombatBalanceDefaults.BurstQTokenCost;
            bool qReady = _encounter != null && _tokenCurrent >= qCost && _encounter.BurstQCooldownRemaining <= 0f;

            bool targetInGold = overrideEliteGold;
            bool targetIsBoss = !overrideEliteGold && _bossBarVisible;
            bool targetBroken = false;
            BossBreakKind breakKind = BossBreakKind.None;
            float breakRemaining = 0f;
            float goldRemaining = overrideEliteGold ? eliteGoldRemainingSec : 0f;
            float targetDistanceMeters = 0f;

            Transform playerTr = ResolvePlayerTransform();

            if (!overrideEliteGold)
            {
                if (_bossBarVisible)
                {
                    targetIsBoss = true;
                    targetInGold = _bossSnap.State == BossCombatState.GoldChargeTelegraph;
                    targetBroken = _bossSnap.State == BossCombatState.Broken;
                    breakKind = _bossSnap.BreakKind;
                    if (targetInGold) goldRemaining = _bossSnap.StateRemainingSeconds;
                    if (targetBroken) breakRemaining = _bossSnap.StateRemainingSeconds;
                    if (playerTr != null && _encounter != null && _encounter.Boss != null)
                    {
                        targetDistanceMeters = CombatTargetRegistry.FlatDistance(playerTr.position, _encounter.Boss.Position);
                    }
                }
                else if (_encounter != null)
                {
                    ICombatTarget primary = _encounter.GetPrimaryTarget();
                    if (primary != null && primary.IsAlive)
                    {
                        targetIsBoss = primary.IsBoss;
                        targetInGold = primary.IsInGoldTelegraph;
                        targetBroken = primary.IsBroken;
                        breakKind = primary.CurrentBreakKind;
                        if (playerTr != null)
                        {
                            targetDistanceMeters = CombatTargetRegistry.FlatDistance(playerTr.position, primary.Position);
                        }
                        if (targetInGold && primary.IsElite)
                        {
                            goldRemaining = GetTrackedEliteGoldRemainingSeconds(primary.EntityId);
                        }
                        else if (!targetInGold)
                        {
                            _trackedEliteGoldId = -1;
                        }
                    }
                }
            }
            else if (playerTr != null && _encounter != null)
            {
                ICombatTarget primary = _encounter.GetPrimaryTarget();
                if (primary != null && primary.IsAlive)
                {
                    targetDistanceMeters = CombatTargetRegistry.FlatDistance(playerTr.position, primary.Position);
                }
            }

            int zoneTargets = _encounter != null && _eligiblePayload != null && _eligiblePayload.Type == PayloadType.FieldZone
                ? _encounter.GetCollapsibleFieldZoneTargetCount(_eligiblePayload)
                : 0;
            int tokenGain = CombatBalanceDefaults.GoldenHandoffTokenGain
                + (_encounter != null && _encounter.Mods != null ? _encounter.Mods.GoldenHandoffExtraHitRefund : 0);

            return new CombatPromptInput
            {
                ActiveCharacterId = _encounter != null ? _encounter.ActiveCharacterId : CharacterIds.DeepSeek,
                EligiblePayload = _eligiblePayload,
                TokenCurrent = _tokenCurrent,
                SkillETokenCost = eCost,
                BurstQTokenCost = qCost,
                BurstQReady = qReady,
                TargetInGoldTelegraph = targetInGold,
                TargetIsBoss = targetIsBoss,
                TargetBroken = targetBroken,
                TargetBreakKind = breakKind,
                BreakRemainingSeconds = breakRemaining,
                GoldRemainingSeconds = goldRemaining,
                TargetDistanceMeters = targetDistanceMeters,
                IsHoldingSkillE = _encounter != null && _encounter.IsHoldingSkillE,
                PreviewHoldEffortTier = _encounter != null ? _encounter.PreviewHoldEffortTier : EffortTier.Low,
                GoldenHandoffTotalTokenGain = tokenGain,
                GoldenWindowMin = _encounter != null && _encounter.Mods != null ? _encounter.Mods.GoldenWindowMin : CombatBalanceDefaults.GoldenWindowMin,
                GoldenWindowMax = _encounter != null && _encounter.Mods != null ? _encounter.Mods.GoldenWindowMax : CombatBalanceDefaults.GoldenWindowMax,
                CollapsibleFieldZoneTargets = zoneTargets
            };
        }

        private MainIslandExpeditionController ResolveExpedition()
        {
            if (_expedition == null) _expedition = GetComponent<MainIslandExpeditionController>();
            return _expedition;
        }

        private ThirdPersonMover ResolvePlayerMover()
        {
            MainIslandExpeditionController exp = ResolveExpedition();
            if (exp != null && exp.ActiveMover != null) return exp.ActiveMover;
            if (_cachedPlayerMover == null) _cachedPlayerMover = FindAnyObjectByType<ThirdPersonMover>();
            return _cachedPlayerMover;
        }

        private Transform ResolvePlayerTransform()
        {
            MainIslandExpeditionController exp = ResolveExpedition();
            if (exp != null && exp.IsDailyModeActive && exp.ActivePlayerTransform != null)
            {
                return exp.ActivePlayerTransform;
            }

            if (_encounter != null && _encounter.WeaponRig != null && _encounter.WeaponRig.gameObject.activeInHierarchy)
            {
                return _encounter.WeaponRig.transform;
            }

            ThirdPersonMover mover = ResolvePlayerMover();
            return mover != null ? mover.transform : null;
        }

        private Transform ResolveCampNpcTransform()
        {
            MainIslandExpeditionController exp = ResolveExpedition();
            if (exp != null && exp.IsDailyModeActive && exp.ActivePartnerTransform != null)
            {
                return exp.ActivePartnerTransform;
            }

            if (_cachedCampNpc == null) _cachedCampNpc = FindAnyObjectByType<CampPartnerNpc>();
            return _cachedCampNpc != null ? _cachedCampNpc.transform : null;
        }

        private Camera ResolveMainCamera()
        {
            if (_mainCamera == null) _mainCamera = Camera.main;
            return _mainCamera;
        }

        private void DismissActiveDialogue()
        {
            _activeDialogue = null;
            _dialogueRemaining = 0f;
            _dialogueElapsed = 0f;
            HasActiveDialoguePortrait = false;
            _campOverlay.ClearVisibleState();
            _campOverlay.ResetDismissWatch();
        }

        private void ApplyMidLineExpressionToSpeaker(string speakerId, CharacterEmotion emotion, float holdSeconds)
        {
            Transform npcTr = ResolveCampNpcTransform();
            if (npcTr == null) return;
            var actor = npcTr.GetComponent<ContextIsles.Runtime.Companion.IslandCharacterActor>();
            if (actor != null && actor.Expression != null
                && string.Equals(actor.CharacterId, speakerId, StringComparison.OrdinalIgnoreCase))
            {
                actor.Expression.SetEmotion(emotion, holdSeconds);
            }
        }

        private void RefreshDialoguePortraitState()
        {
            if (_dialogueRemaining <= 0f || _activeDialogue == null)
            {
                HasActiveDialoguePortrait = false;
                _campOverlay.ClearVisibleState();
                return;
            }

            CharacterEmotion activeEmo = _activeDialogue.ResolveEmotionAt(_dialogueElapsed);
            if (IsCampDialogueActive)
            {
                float sw = Screen.width > 0 ? Screen.width : 1920f;
                float sh = Screen.height > 0 ? Screen.height : 1080f;
                HasActiveDialoguePortrait = _campOverlay.ResolveCampBustState(true, _activeDialogue, EnsurePortraitProvider(), sw, sh, out _, activeEmo);
                return;
            }

            _campOverlay.ClearVisibleState();
            HasActiveDialoguePortrait = EnsurePortraitProvider().TryResolvePortrait(
                _activeDialogue.SpeakerId, activeEmo, out Sprite portrait, out _) && portrait != null;
        }

        private static string GetBossActionPrompt(in BossTelemetrySnapshot snap, in CombatPromptOutput resolved, bool compactModeForIsland)
        {
            switch (snap.State)
            {
                case BossCombatState.RedSlamTelegraph:
                    return $"红光重击 {snap.StateRemainingSeconds:F1}s — [右键/Shift] 极限闪避 (+25 Token) 或跑出红圈";
                case BossCombatState.GoldChargeTelegraph:
                case BossCombatState.Broken:
                    return resolved.TopActionText;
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

        private ICharacterPortraitProvider EnsurePortraitProvider()
        {
            if (_portraitProvider == null)
            {
                _portraitProvider = new DefaultCharacterPortraitProvider(_publicPortraitSets);
            }

            return _portraitProvider;
        }

        private void HandleTokenChanged(int cur, int max) { _tokenCurrent = cur; _tokenMax = max; }
        private void HandlePayloadChanged(ContextPayload p) => _eligiblePayload = p;
        private void HandleBossTelemetry(BossTelemetrySnapshot snap) => _bossSnap = snap;
        private void HandleDialogue(DialogueLine line)
        {
            _activeDialogue = line;
            _dialogueRemaining = line != null ? line.DisplaySeconds : 0f;
            _dialogueElapsed = 0f;
            _lastAppliedDialogueEmotion = line != null ? line.Emotion : CharacterEmotion.Neutral;
            _activeDialogueFrame = Time.frameCount;
            if (line == null)
            {
                DismissActiveDialogue();
                return;
            }

            if (IsDailyCampMode && line.IsExplicitCampChat)
                _campOverlay.BeginDismissWatch(ResolvePlayerTransform(), ResolvePlayerMover(), ResolveMainCamera(), ResolveCampNpcTransform());
            else _campOverlay.ResetDismissWatch();
            RefreshDialoguePortraitState();
        }

        private void HandleCharacterSwitched(int _, CharacterBaseSO newCharacter)
        {
            // Dismiss stale Camp partner dialogue bubble when switching characters in CampCasual,
            // while preserving any newly emitted CharacterSwitch line published on this same frame.
            if (_combatClusterVisible || _activeDialogue == null) return;
            if (_activeDialogueFrame >= Time.frameCount) return;
            DismissActiveDialogue();
        }
        private void HandleBanner(string text) { _bannerText = text; _bannerRemaining = 2.8f; }
        private void HandleHandoffExecuted(HandoffResult result, int _)
        {
            if (result == null || !result.IsGolden) return;
            _goldenFlashRemaining = 0.48f;
            _goldenStampText = result.InterruptedBoss
                ? "★ 黄金接力 · 完美打断！"
                : "★ 黄金接力！";
        }
        private void HandleDamagePop(Vector3 pos, int amt, DamagePopKind kind)
        {
            _damagePops.Add(new FloatingDamage { WorldPos = pos, Amount = amt, Kind = kind, Remaining = 0.85f });
        }
    }
}
