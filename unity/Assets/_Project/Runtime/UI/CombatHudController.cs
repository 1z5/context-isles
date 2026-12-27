using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Combat;
using UnityEngine;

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

        private Texture2D _whiteTex;
        private Font _cjkFont;
        private Camera _mainCamera;
        private GUIStyle _labelStyle;
        private GUIStyle _centerBoldStyle;
        private GUIStyle _damageStyle;
        private GUIStyle _smallStyle;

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
        }

        private void OnDestroy()
        {
            if (_whiteTex != null) Destroy(_whiteTex);
            if (_cjkFont != null) Destroy(_cjkFont);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_dialogueRemaining > 0f) _dialogueRemaining = Mathf.Max(0f, _dialogueRemaining - dt);
            if (_bannerRemaining > 0f) _bannerRemaining = Mathf.Max(0f, _bannerRemaining - dt);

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
            EnsureStyles();

            Matrix4x4 prevMatrix = GUI.matrix;
            float scaleX = Screen.width / 1920f;
            float scaleY = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scaleX, scaleY, 1f));

            DrawBossBar();
            DrawBottomCombatCluster();
            DrawKeybindLegend();
            DrawBanner();
            DrawDialogueBubble();
            DrawDamageNumbers();

            GUI.matrix = prevMatrix;
        }

        private void DrawBossBar()
        {
            float barW = 760f;
            float x = (1920f - barW) * 0.5f;
            DrawBox(new Rect(x - 14f, 20f, barW + 28f, 108f), new Color(0.06f, 0.08f, 0.13f, 0.78f));

            string stateTag = GetBossStateLabel(_bossSnap.State, _bossSnap.StateRemainingSeconds);
            GUI.Label(new Rect(x, 26f, barW, 30f),
                $"死循环哨卫 · OOM 构造体   [金光 {_bossSnap.GoldTelegraphDurationSeconds:F1}s · F8切换]   {stateTag}",
                _centerBoldStyle);

            float hpFrac = _bossSnap.MaxHp > 0 ? (float)_bossSnap.CurrentHp / _bossSnap.MaxHp : 0f;
            DrawBar(new Rect(x, 60f, barW, 24f), hpFrac, new Color(0.88f, 0.24f, 0.30f, 1f));
            GUI.Label(new Rect(x, 58f, barW, 26f), $"{_bossSnap.CurrentHp} / {_bossSnap.MaxHp}", _centerBoldStyle);

            float toughFrac = _bossSnap.MaxToughness > 0.01f ? _bossSnap.CurrentToughness / _bossSnap.MaxToughness : 0f;
            Color toughCol = _bossSnap.State == BossCombatState.Broken ? new Color(0.28f, 0.80f, 1f, 1f) : new Color(0.95f, 0.78f, 0.22f, 1f);
            DrawBar(new Rect(x, 90f, barW, 12f), _bossSnap.State == BossCombatState.Broken ? (1f - _bossSnap.StateProgress) : toughFrac, toughCol);
        }

        private void DrawBottomCombatCluster()
        {
            float w = 720f;
            float x = (1920f - w) * 0.5f;
            float y = 900f;
            DrawBox(new Rect(x - 16f, y - 12f, w + 32f, 162f), new Color(0.06f, 0.08f, 0.13f, 0.82f));

            // 1. Active ContextPayload bar (maturity + golden window 65%-90% highlight).
            Rect ctxRect = new Rect(x, y, w, 30f);
            if (_eligiblePayload != null && _eligiblePayload.IsActive)
            {
                if (_eligiblePayload.Type == PayloadType.ChargeOrb)
                {
                    bool golden = _eligiblePayload.IsInGoldenWindow();
                    DrawBar(ctxRect, _eligiblePayload.Maturity, golden ? new Color(1.0f, 0.84f, 0.18f, 1f) : new Color(0.22f, 0.68f, 1.0f, 1f));
                    DrawBox(new Rect(ctxRect.x + ctxRect.width * 0.65f, ctxRect.y, ctxRect.width * 0.25f, 4f), new Color(1f, 0.92f, 0.25f, 1f));
                    string msg = golden
                        ? $"★ 黄金窗口 ({_eligiblePayload.Maturity * 100f:F0}%) — 立刻按 [R] 截断 +10 Token!"
                        : $"DeepSeek [{_eligiblePayload.EffortTier}] 蓄力核 {_eligiblePayload.Maturity * 100f:F0}% — [R] 改写截断";
                    GUI.Label(ctxRect, msg, _centerBoldStyle);
                }
                else if (_eligiblePayload.Type == PayloadType.TargetMark)
                {
                    float frac = _eligiblePayload.MaxRecordedHits > 0 ? (float)_eligiblePayload.RecordedHits / _eligiblePayload.MaxRecordedHits : 0f;
                    DrawBar(ctxRect, frac, new Color(1.0f, 0.56f, 0.20f, 1f));
                    string msg = _eligiblePayload.RecordedHits >= _eligiblePayload.MaxRecordedHits
                        ? $"★ Claude 标记满层 ({_eligiblePayload.RecordedHits}/{_eligiblePayload.MaxRecordedHits}) — 下刀近战终结 或 [R] 6发追踪导弹!"
                        : $"Claude 断点标记 ({_eligiblePayload.RecordedHits}/{_eligiblePayload.MaxRecordedHits}) — 普攻叠层 或 [R] 追踪弹幕";
                    GUI.Label(ctxRect, msg, _centerBoldStyle);
                }
                else
                {
                    DrawBar(ctxRect, 1f - _eligiblePayload.Maturity, new Color(0.25f, 0.78f, 0.92f, 1f));
                    GUI.Label(ctxRect, "DeepSeek 领域生效中 — 按 [R] 领域坍缩爆发", _centerBoldStyle);
                }
            }
            else
            {
                DrawBox(ctxRect, new Color(0.16f, 0.19f, 0.25f, 0.7f));
                string holdHint = _encounter.IsHoldingSkillE
                    ? $"长按 E 思考强度预览: [{_encounter.PreviewHoldEffortTier}]（松手释放 / 闪避取消）"
                    : "无活跃上下文载体 — 按 [E] 释放技能生成（[R] 暗置）";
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
            Rect hpRect = new Rect(x, y + 80f, 360f, 22f);
            DrawBar(hpRect, (float)_encounter.PlayerHp / Mathf.Max(1, _encounter.PlayerMaxHp), new Color(0.32f, 0.84f, 0.44f, 1f));
            GUI.Label(hpRect, $"HP {_encounter.PlayerHp}/{_encounter.PlayerMaxHp}", _smallStyle);

            bool isDeep = _encounter.ActiveCharacterId == CharacterIds.DeepSeek;
            DrawBox(new Rect(x + 380f, y + 76f, 165f, 32f), isDeep ? new Color(0.18f, 0.54f, 0.96f, 0.95f) : new Color(0.16f, 0.20f, 0.28f, 0.8f));
            GUI.Label(new Rect(x + 380f, y + 78f, 165f, 28f), $"[1] 蓝鲸娘 ({_encounter.DeepSeekChainFocusStacks}/3)", _centerBoldStyle);

            DrawBox(new Rect(x + 555f, y + 76f, 165f, 32f), !isDeep ? new Color(0.95f, 0.50f, 0.20f, 0.95f) : new Color(0.16f, 0.20f, 0.28f, 0.8f));
            GUI.Label(new Rect(x + 555f, y + 78f, 165f, 28f), "[2] Claude", _centerBoldStyle);

            GUI.Label(new Rect(x, y + 114f, w, 28f),
                "标准循环：极限闪避(+25) → DeepSeek 长按E[Med](-25) → 黄金窗按R(+10)破防 → 按Q(-60)",
                _smallStyle);
        }

        private void DrawKeybindLegend()
        {
            DrawBox(new Rect(24f, 24f, 330f, 250f), new Color(0.06f, 0.08f, 0.13f, 0.72f));
            GUI.Label(new Rect(38f, 34f, 310f, 232f),
                "M1 战斗键位\n" +
                "WASD: 移动   Space: 跳跃\n" +
                "左键: 3段普攻 (+5/+5/+10)\n" +
                "右键 / Shift: 闪避 (极限+25)\n" +
                "E 点按/长按: Low(-15)/Med(-25)\n" +
                "R: 零死锁上下文接力\n" +
                "Q: 爆发终结技 (-60)\n" +
                "1/2: 切人   Tab: 锁定Boss\n" +
                "Esc/Alt: 放/锁鼠标(左键回锁)  F5: 重置  F6: 切场景",
                _smallStyle);
        }

        private void DrawBanner()
        {
            if (_bannerRemaining <= 0f || string.IsNullOrEmpty(_bannerText)) return;
            DrawBox(new Rect(560f, 140f, 800f, 40f), new Color(0.08f, 0.11f, 0.18f, 0.85f));
            GUI.Label(new Rect(560f, 144f, 800f, 34f), _bannerText, _centerBoldStyle);
        }

        private void DrawDialogueBubble()
        {
            if (_dialogueRemaining <= 0f || _activeDialogue == null) return;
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

        private static string GetBossStateLabel(BossCombatState state, float rem)
        {
            switch (state)
            {
                case BossCombatState.RedSlamTelegraph: return $"[红光重击 {rem:F1}s!]";
                case BossCombatState.GoldChargeTelegraph: return $"[★ 金光蓄力 {rem:F1}s — 按R截断或躲掩体!]";
                case BossCombatState.Broken: return $"[破防瘫痪 {rem:F1}s · 1.5x伤害!]";
                case BossCombatState.Defeated: return "[已击败 · 按F5重开]";
                default: return string.Empty;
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
        private void HandleDamagePop(Vector3 pos, int amt, DamagePopKind kind)
        {
            _damagePops.Add(new FloatingDamage { WorldPos = pos, Amount = amt, Kind = kind, Remaining = 0.85f });
        }
    }
}
