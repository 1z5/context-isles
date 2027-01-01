using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Photo;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.UI
{
    /// <summary>
    /// Clean, minimal daily-mode overlay (Phase C1a):
    /// - Drives the [F] chat prompt directly from MainIslandExpeditionController.NearbyInteractable so
    ///   displayed prompts ALWAYS match actual [F] interaction targets (with TideAnchor strict priority).
    /// - Shows [G] invite/dismiss prompt (keyboard-hint chip under locked cursor; clickable button unlocked).
    /// - Collapses daily key hints to a tiny unobtrusive [H] chip.
    /// </summary>
    public sealed class DailyCompanionHudOverlay : MonoBehaviour
    {
        [SerializeField] private MainIslandExpeditionController _expedition;
        [SerializeField] private DailyPossessionController _possession;
        [SerializeField] private CombatHudController _combatHud;
        [SerializeField] private CampReadingInteractionDirector _readingDirector;
        [SerializeField] private FreeObservePhotoController _photoController;

        private const float InviteChipSeconds = 3.0f;
        private const float StillRevealSeconds = 0.6f;

        private Texture2D _whiteTex;
        private Font _cjkFont;
        private bool _ownsCjkFont;
        private GUIStyle _promptStyle;
        private GUIStyle _chipStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _buttonStyle;
        private bool _hintsExpanded;
        private bool _wasStrollingState;
        private float _sinceInviteSeconds;
        private float _leaderStillSeconds;
        private DailyPossessionController _subscribedPossession;

        public bool AreHintsExpanded => _hintsExpanded;
        public bool IsShowingChatPrompt { get; private set; }
        public bool IsShowingInvitePrompt { get; private set; }
        public bool IsShowingTidePrompt { get; private set; }
        public string LastPromptText { get; private set; } = string.Empty;

        public void ConfigureForSetup(
            MainIslandExpeditionController expedition,
            DailyPossessionController possession,
            CombatHudController combatHud,
            CampReadingInteractionDirector readingDirector = null,
            FreeObservePhotoController photoController = null)
        {
            _expedition = expedition;
            _possession = possession;
            _combatHud = combatHud;
            if (readingDirector != null) _readingDirector = readingDirector;
            if (photoController != null) _photoController = photoController;
            if (isActiveAndEnabled) SyncStrollSubscription();
        }

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
            _cjkFont = RuntimeUiFontProvider.AcquireFont(22, out _ownsCjkFont);
        }

        private void OnEnable()
        {
            if (_expedition != null) _expedition.HasCustomDailyInteractPrompt = true;
            SyncStrollSubscription();
            _wasStrollingState = _possession != null && _possession.IsCompanionStrollActive;
            _sinceInviteSeconds = _wasStrollingState ? InviteChipSeconds : 0f;
            _leaderStillSeconds = 0f;
        }

        private void OnDisable()
        {
            if (_expedition != null) _expedition.HasCustomDailyInteractPrompt = false;
            if (_subscribedPossession != null)
            {
                _subscribedPossession.StrollStateChanged -= HandleStrollStateChanged;
                _subscribedPossession = null;
            }
        }

        private void SyncStrollSubscription()
        {
            if (ReferenceEquals(_subscribedPossession, _possession)) return;
            if (_subscribedPossession != null) _subscribedPossession.StrollStateChanged -= HandleStrollStateChanged;
            _subscribedPossession = _possession;
            if (_subscribedPossession != null) _subscribedPossession.StrollStateChanged += HandleStrollStateChanged;
        }

        private void HandleStrollStateChanged(bool active, IslandCharacterActor _)
        {
            if (active && !_wasStrollingState)
            {
                _sinceInviteSeconds = 0f;
                _leaderStillSeconds = 0f;
            }
            else if (!active)
            {
                _sinceInviteSeconds = 0f;
                _leaderStillSeconds = 0f;
            }

            _wasStrollingState = active;
        }

        private void OnDestroy()
        {
            if (_whiteTex != null) Destroy(_whiteTex);
            RuntimeUiFontProvider.ReleaseIfOwned(ref _cjkFont, ref _ownsCjkFont);
        }

        private void Update()
        {
            if (_expedition == null || !_expedition.IsDailyModeActive
                || _expedition.IsModDraftOpen || _expedition.IsSettlementOpen)
            {
                ClearPromptTelemetry();
                return;
            }

            Keyboard kb = Keyboard.current;
            bool freeObserve = _photoController != null && _photoController.IsActive;
            if (!freeObserve && kb != null && kb.hKey.wasPressedThisFrame) _hintsExpanded = !_hintsExpanded;
            SyncStrollSubscription();

            float dt = Time.deltaTime;
            bool strolling = _possession != null && _possession.IsCompanionStrollActive;
            if (strolling)
            {
                if (!_wasStrollingState)
                {
                    _wasStrollingState = true;
                    _sinceInviteSeconds = 0f;
                    _leaderStillSeconds = 0f;
                }
                else
                {
                    _sinceInviteSeconds += dt;
                }

                float leaderSpeed = _possession.PossessedActor != null && _possession.PossessedActor.Mover != null
                    ? _possession.PossessedActor.Mover.NormalizedSpeed
                    : 0f;
                if (leaderSpeed >= 0.05f) _leaderStillSeconds = 0f;
                else _leaderStillSeconds += dt;
            }
            else
            {
                _wasStrollingState = false;
                _sinceInviteSeconds = 0f;
                _leaderStillSeconds = 0f;
            }

            ResolveDailyPromptState(out _, out _, out _, out _, out _);
        }

        private void OnGUI()
        {
            if (_expedition == null || !_expedition.IsDailyModeActive || _whiteTex == null) return;
            if (_expedition.IsModDraftOpen || _expedition.IsSettlementOpen || _expedition.IsBurstCinematicPlaying) return;
            EnsureStyles();

            Matrix4x4 prev = GUI.matrix;
            float scale = Screen.height > 0 ? Screen.height / 1080f : 1f;
            float canvasW = Screen.width > 0 ? Screen.width / Mathf.Max(0.001f, scale) : 1920f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            DrawShutterFlashAndToast(canvasW);
            bool photoHudHidden = _photoController != null && _photoController.IsActive && _photoController.IsHudHidden;
            if (!photoHudHidden)
            {
                if (_photoController != null && _photoController.IsActive)
                {
                    DrawFreeObserveBar(canvasW);
                }
                else
                {
                    DrawHintsChip();
                    bool hidePromptForReading = _readingDirector != null && _readingDirector.IsPlaying && !_readingDirector.IsApproaching;
                    if (!hidePromptForReading) DrawBottomDailyPrompt(canvasW);
                }

                DrawReadingInteractionSubtitle(canvasW);
            }

            GUI.matrix = prev;
        }

        private void DrawShutterFlashAndToast(float canvasW)
        {
            if (_photoController == null) return;
            float flash = _photoController.ShutterFlashAlpha;
            if (flash > 0.01f)
            {
                DrawBox(new Rect(0f, 0f, canvasW, 1080f), new Color(1f, 0.99f, 0.96f, flash));
            }

            string toast = _photoController.ToastText;
            if (!string.IsNullOrEmpty(toast))
            {
                const float w = 276f;
                Rect r = new Rect(canvasW - w - 28f, 22f, w, 38f);
                DrawBox(r, new Color(0.06f, 0.16f, 0.28f, 0.84f));
                DrawBox(new Rect(r.x, r.y, 4f, r.height), new Color(0.46f, 0.88f, 1f, 0.95f));
                GUI.Label(r, toast, _chipStyle);
            }
        }

        private void DrawFreeObserveBar(float canvasW)
        {
            string moodLabel = FreeObservePhotoController.GetMoodLabel(_photoController.CurrentMood);
            string text = $"[V] 退出观察 · [WASD/QE] 运镜 · [P] 拍照 · [T] 天色：{moodLabel} · [H] 隐藏界面 · [1/2] 接管";
            float w = Mathf.Min(canvasW - 48f, 1040f);
            Rect bar = new Rect(24f, 1020f, w, 40f);
            DrawBox(bar, new Color(0.05f, 0.12f, 0.22f, 0.72f));
            DrawBox(new Rect(bar.x, bar.y, 4f, bar.height), new Color(0.46f, 0.88f, 1f, 0.92f));
            GUI.Label(bar, text, _chipStyle);
        }

        private void DrawReadingInteractionSubtitle(float canvasW)
        {
            if (_readingDirector == null || !_readingDirector.IsPlaying) return;
            string sub = _readingDirector.ActiveSubtitle;
            if (string.IsNullOrEmpty(sub)) return;

            bool freeObserve = _photoController != null && _photoController.IsActive;
            float y = freeObserve ? 956f : 892f;
            const float w = 680f;
            Rect box = new Rect((canvasW - w) * 0.5f, y, w, 38f);
            DrawBox(box, new Color(0.05f, 0.11f, 0.20f, 0.66f));
            DrawBox(new Rect(box.x, box.y, 4f, box.height), new Color(0.97f, 0.82f, 0.45f, 0.90f));
            GUI.Label(box, sub, _chipStyle);
        }

        private void DrawHintsChip()
        {
            bool slowWalkOn = _possession != null
                && (_possession.IsDailySlowWalkEnabled
                    || (_possession.PossessedActor != null && _possession.PossessedActor.Mover != null && _possession.PossessedActor.Mover.IsDailySlowWalkActive));

            if (!_hintsExpanded)
            {
                DrawBox(new Rect(24f, 20f, 118f, 34f), new Color(0.06f, 0.14f, 0.24f, 0.62f));
                GUI.Label(new Rect(24f, 20f, 118f, 34f), "[H] 键位", _chipStyle);
                if (slowWalkOn)
                {
                    DrawBox(new Rect(152f, 20f, 134f, 34f), new Color(0.08f, 0.20f, 0.30f, 0.72f));
                    DrawBox(new Rect(152f, 20f, 3f, 34f), new Color(0.46f, 0.88f, 1f, 0.92f));
                    GUI.Label(new Rect(155f, 20f, 131f, 34f), "慢走中 · [C]", _chipStyle);
                }
                return;
            }

            const float w = 406f;
            const float h = 176f;
            DrawBox(new Rect(24f, 20f, w, h), new Color(0.06f, 0.14f, 0.24f, 0.78f));
            DrawBox(new Rect(24f, 20f, 4f, h), new Color(0.42f, 0.84f, 1f, 0.85f));
            string txt =
                "鲸潮观测站 · 日常（[H] 收起）\n" +
                "WASD 移动 · C/Ctrl 慢走 · Shift 轻跑 · Space 跳/滑翔\n" +
                "1 / 2 无瞬移切换操控角色\n" +
                "F 交谈 / 潮汐锚点（优先） · G 邀请同行 / 休息\n" +
                "V 自由观察 · P 拍照 · Esc/Alt 鼠锁";
            GUI.Label(new Rect(38f, 28f, w - 24f, h - 14f), txt, _hintStyle);
        }

        private void DrawBottomDailyPrompt(float canvasW)
        {
            ResolveDailyPromptState(out bool chatting, out bool nearTide, out bool showBar, out bool isCompactChip, out string text);
            if (chatting)
            {
                Rect pill = new Rect(64f, 728f, 250f, 42f);
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    DrawBox(pill, new Color(0.06f, 0.16f, 0.28f, 0.84f));
                    DrawBox(new Rect(pill.x, pill.y, 4f, pill.height), new Color(0.97f, 0.82f, 0.45f, 0.95f));
                    GUI.Label(pill, text, _chipStyle);
                }
                else if (GUI.Button(pill, text, _buttonStyle))
                {
                    _possession?.TryToggleStrollWithNearbyOrCurrentPartner();
                }

                return;
            }

            if (!showBar || string.IsNullOrEmpty(text)) return;

            if (isCompactChip)
            {
                const float w = 460f;
                Rect box = new Rect((canvasW - w) * 0.5f, 962f, w, 34f);
                DrawBox(box, new Color(0.06f, 0.14f, 0.24f, 0.62f));
                GUI.Label(box, text, _chipStyle);
                return;
            }

            float barW = nearTide ? 440f : (IsShowingChatPrompt && IsShowingInvitePrompt ? 620f : 380f);
            Color accent = nearTide ? new Color(0.32f, 0.86f, 1f, 1f) : new Color(0.97f, 0.82f, 0.45f, 0.95f);
            Rect bar = new Rect((canvasW - barW) * 0.5f, 948f, barW, 46f);
            DrawBox(bar, new Color(0.06f, 0.16f, 0.28f, 0.86f));
            DrawBox(new Rect(bar.x, bar.y, 5f, bar.height), accent);
            GUI.Label(bar, text, _promptStyle);
        }

        private void ResolveDailyPromptState(
            out bool chatting,
            out bool nearTide,
            out bool showBar,
            out bool isCompactChip,
            out string text)
        {
            chatting = _combatHud != null && _combatHud.IsCampDialogueActive;
            bool strolling = _possession != null && _possession.IsCompanionStrollActive;
            IslandWorldInteractable nearby = _expedition != null ? _expedition.NearbyInteractable : null;
            nearTide = nearby != null && nearby.Kind == WorldInteractableKind.TideAnchor;
            bool canChatPartner = nearby != null && nearby.Kind == WorldInteractableKind.CampPartnerNpc;
            IslandCharacterActor nearPartner = _possession != null ? _possession.FindNearestPartnerInRange() : null;

            IsShowingChatPrompt = false;
            IsShowingInvitePrompt = false;
            IsShowingTidePrompt = false;
            showBar = false;
            isCompactChip = false;
            text = string.Empty;
            LastPromptText = string.Empty;

            if (chatting)
            {
                IsShowingInvitePrompt = true;
                text = strolling ? "[G] 让她原地休息" : "[G] 邀请一起逛岛";
                LastPromptText = text;
                return;
            }

            if (nearTide)
            {
                IsShowingTidePrompt = true;
                showBar = true;
                text = nearby.PromptLabel;
                LastPromptText = text;
                return;
            }

            if (strolling && _possession.StrollingPartnerActor != null)
            {
                if (_sinceInviteSeconds < InviteChipSeconds)
                {
                    IsShowingInvitePrompt = true;
                    showBar = true;
                    isCompactChip = true;
                    text = $"与 {_possession.StrollingPartnerActor.DisplayName} 散步中   ·   [G] 原地休息";
                    LastPromptText = text;
                    return;
                }

                if (_leaderStillSeconds < StillRevealSeconds)
                {
                    return;
                }
            }

            if (canChatPartner)
            {
                string displayName = nearPartner != null ? nearPartner.DisplayName : "伙伴";
                string inviteText = strolling ? "[G] 让她原地休息" : "[G] 邀请一起逛岛";
                IsShowingChatPrompt = true;
                IsShowingInvitePrompt = true;
                showBar = true;
                text = $"[F] 与 {displayName} 交谈   ·   {inviteText}";
                LastPromptText = text;
                return;
            }

            if (nearPartner != null || (strolling && _possession.StrollingPartnerActor != null))
            {
                IsShowingInvitePrompt = true;
                showBar = true;
                isCompactChip = strolling && nearPartner == null;
                text = strolling
                    ? $"与 {_possession.StrollingPartnerActor.DisplayName} 散步中   ·   [G] 原地休息"
                    : "[G] 邀请一起逛岛";
                LastPromptText = text;
                return;
            }

            LastPromptText = string.Empty;
        }

        private void ClearPromptTelemetry()
        {
            IsShowingChatPrompt = false;
            IsShowingInvitePrompt = false;
            IsShowingTidePrompt = false;
            LastPromptText = string.Empty;
        }

        private void DrawBox(Rect rect, Color col)
        {
            Color prev = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(rect, _whiteTex);
            GUI.color = prev;
        }

        private void EnsureStyles()
        {
            if (_promptStyle != null) return;
            _promptStyle = new GUIStyle(GUI.skin.label)
            {
                font = _cjkFont,
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _promptStyle.normal.textColor = Color.white;

            _chipStyle = new GUIStyle(_promptStyle) { fontSize = 16, fontStyle = FontStyle.Normal };
            _hintStyle = new GUIStyle(GUI.skin.label) { font = _cjkFont, fontSize = 17, wordWrap = true };
            _hintStyle.normal.textColor = new Color(0.92f, 0.96f, 1f, 0.96f);
            _buttonStyle = new GUIStyle(GUI.skin.button) { font = _cjkFont, fontSize = 18, fontStyle = FontStyle.Bold };
        }
    }
}
