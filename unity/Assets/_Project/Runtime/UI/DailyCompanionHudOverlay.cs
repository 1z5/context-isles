using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.UI
{
    /// <summary>
    /// Clean, minimal daily-mode overlay (Phase C1a):
    /// - Shows ONLY the active world action (TideAnchor takes strict [F] priority over a following partner).
    /// - Shows [F] chat + [G] invite/dismiss prompt near a partner, or a clickable [G] pill during active Camp chat.
    /// - Collapses daily key hints to a tiny unobtrusive [H] chip (no crystals, no objective bar, no combat chrome).
    /// </summary>
    public sealed class DailyCompanionHudOverlay : MonoBehaviour
    {
        [SerializeField] private MainIslandExpeditionController _expedition;
        [SerializeField] private DailyPossessionController _possession;
        [SerializeField] private CombatHudController _combatHud;

        private Texture2D _whiteTex;
        private Font _cjkFont;
        private GUIStyle _promptStyle;
        private GUIStyle _chipStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _buttonStyle;
        private bool _hintsExpanded;

        public bool AreHintsExpanded => _hintsExpanded;

        public void ConfigureForSetup(
            MainIslandExpeditionController expedition,
            DailyPossessionController possession,
            CombatHudController combatHud)
        {
            _expedition = expedition;
            _possession = possession;
            _combatHud = combatHud;
        }

        private void Awake()
        {
            _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _whiteTex.SetPixel(0, 0, Color.white);
            _whiteTex.Apply();
            _cjkFont = Font.CreateDynamicFontFromOSFont(
                new[] { "PingFang SC", "Hiragino Sans GB", "Heiti SC", "STHeiti", "Arial" }, 22);
        }

        private void OnEnable()
        {
            if (_expedition != null) _expedition.HasCustomDailyInteractPrompt = true;
        }

        private void OnDisable()
        {
            if (_expedition != null) _expedition.HasCustomDailyInteractPrompt = false;
        }

        private void OnDestroy()
        {
            if (_whiteTex != null) Destroy(_whiteTex);
            if (_cjkFont != null) Destroy(_cjkFont);
        }

        private void Update()
        {
            if (_expedition == null || !_expedition.IsDailyModeActive) return;
            if (_expedition.IsModDraftOpen || _expedition.IsSettlementOpen) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.hKey.wasPressedThisFrame) _hintsExpanded = !_hintsExpanded;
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

            DrawHintsChip();
            DrawBottomDailyPrompt(canvasW);

            GUI.matrix = prev;
        }

        private void DrawHintsChip()
        {
            if (!_hintsExpanded)
            {
                DrawBox(new Rect(24f, 20f, 118f, 34f), new Color(0.06f, 0.14f, 0.24f, 0.62f));
                GUI.Label(new Rect(24f, 20f, 118f, 34f), "[H] 键位", _chipStyle);
                return;
            }

            const float w = 368f;
            const float h = 152f;
            DrawBox(new Rect(24f, 20f, w, h), new Color(0.06f, 0.14f, 0.24f, 0.78f));
            DrawBox(new Rect(24f, 20f, 4f, h), new Color(0.42f, 0.84f, 1f, 0.85f));
            string txt =
                "鲸潮观测站 · 日常（[H] 收起）\n" +
                "WASD 移动 · Space 跳跃 / 滑翔\n" +
                "1 / 2 无瞬移切换操控角色\n" +
                "F 交谈 / 潮汐锚点（优先）\n" +
                "G 邀请同行 / 原地休息 · Esc/Alt 鼠锁";
            GUI.Label(new Rect(38f, 28f, w - 24f, h - 14f), txt, _hintStyle);
        }

        private void DrawBottomDailyPrompt(float canvasW)
        {
            bool chatting = _combatHud != null && _combatHud.IsCampDialogueActive;
            bool strolling = _possession != null && _possession.IsCompanionStrollActive;
            IslandWorldInteractable nearby = _expedition.NearbyInteractable;
            bool nearTide = nearby != null && nearby.Kind == WorldInteractableKind.TideAnchor;

            if (chatting)
            {
                string toggleLabel = strolling ? "[G] 让她原地休息" : "[G] 邀请一起逛岛";
                Rect pill = new Rect(64f, 728f, 250f, 42f);
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    DrawBox(pill, new Color(0.06f, 0.16f, 0.28f, 0.84f));
                    DrawBox(new Rect(pill.x, pill.y, 4f, pill.height), new Color(0.97f, 0.82f, 0.45f, 0.95f));
                    GUI.Label(pill, toggleLabel, _chipStyle);
                }
                else if (GUI.Button(pill, toggleLabel, _buttonStyle))
                {
                    _possession?.TryToggleStrollWithNearbyOrCurrentPartner();
                }

                return;
            }

            // TideAnchor ALWAYS shows single unambiguous prompt so a following companion never obscures launch.
            if (nearTide)
            {
                const float w = 440f;
                Rect box = new Rect((canvasW - w) * 0.5f, 948f, w, 46f);
                DrawBox(box, new Color(0.06f, 0.16f, 0.28f, 0.86f));
                DrawBox(new Rect(box.x, box.y, 5f, box.height), new Color(0.32f, 0.86f, 1f, 1f));
                GUI.Label(box, nearby.PromptLabel, _promptStyle);
                return;
            }

            IslandCharacterActor nearPartner = _possession != null ? _possession.FindNearestPartnerInRange(3.6f) : null;
            if (nearPartner != null)
            {
                string inviteText = strolling ? "[G] 让她原地休息" : "[G] 邀请一起逛岛";
                string text = $"[F] 与 {nearPartner.DisplayName} 交谈   ·   {inviteText}";
                const float w = 620f;
                Rect box = new Rect((canvasW - w) * 0.5f, 948f, w, 46f);
                DrawBox(box, new Color(0.06f, 0.16f, 0.28f, 0.84f));
                DrawBox(new Rect(box.x, box.y, 5f, box.height), new Color(0.97f, 0.82f, 0.45f, 0.95f));
                GUI.Label(box, text, _promptStyle);
                return;
            }

            if (strolling && _possession.StrollingPartnerActor != null)
            {
                string text = $"与 {_possession.StrollingPartnerActor.DisplayName} 散步中   ·   [G] 原地休息";
                const float w = 460f;
                Rect box = new Rect((canvasW - w) * 0.5f, 962f, w, 34f);
                DrawBox(box, new Color(0.06f, 0.14f, 0.24f, 0.62f));
                GUI.Label(box, text, _chipStyle);
            }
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
