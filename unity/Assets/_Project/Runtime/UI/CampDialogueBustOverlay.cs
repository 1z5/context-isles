using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.UI
{
    /// <summary>
    /// M3.10d.1 proposal-grade Camp dialogue overlay & toggleable Claude right-side half-body 2D bust.
    /// Uniform screen-height scaling (screenH / 1080), Linear-correct UI/Default rendering,
    /// coast-safe movement/camera dismiss, and compact non-overlapping subtitles for non-chat Camp lines.
    /// </summary>
    public sealed class CampDialogueBustOverlay : IDisposable
    {
        private const float CoastMaxSeconds = 0.45f, CoastSettleSpeed = 0.15f, PostSettleDismissMeters = 0.20f;
        private const float HeldInputGraceSeconds = 0.12f, NpcWalkAwayMeters = 4.5f, NpcStartNearMeters = 4.3f;
        private const float CamGraceSeconds = 0.12f, CamDismissDeg = 2.5f, CamGraceDismissDeg = 6.0f, MoverMaxSpeed = 5.5f;
        private static readonly Rect FullUv = new Rect(0f, 0f, 1f, 1f);

        private static readonly Color NavyBg = new Color(14f / 255f, 47f / 255f, 74f / 255f, 0.978f);
        private static readonly Color WarmGold = new Color(0.97f, 0.82f, 0.45f, 1f), DeepSeekCyan = new Color(0.42f, 0.84f, 1.00f, 1f);
        private static readonly Color GoldBorderTop = new Color(0.92f, 0.76f, 0.40f, 0.90f), GoldBorderBottom = new Color(0.92f, 0.76f, 0.40f, 0.46f);
        private static readonly Color TitleMuted = new Color(0.84f, 0.89f, 0.95f, 0.90f), PipeMuted = new Color(0.68f, 0.75f, 0.86f, 0.52f);
        private static readonly Color BodyWhite = new Color(0.97f, 0.98f, 1.00f, 1f);

        private static readonly Color HaloWarmGold = new Color(1.0f, 0.96f, 0.87f, 1f);
        private static readonly Color HaloSkyCyan = new Color(0.76f, 0.94f, 1.0f, 1f);

        private Texture2D _radialHaloTex, _radialHaloCyanTex, _slantedBoxTex, _controlABoxTex, _starGoldTex, _diamondGoldTex, _starCyanTex, _diamondCyanTex;
        private GUIStyle _speakerStyle, _titleStyle, _bodyStyle, _bodyShadowStyle, _subtitleSpeakerStyle, _subtitleStyle;
        private Font _cachedFont;

        private bool _watchActive, _coasting, _hadMoveInputOnOpen, _camGraceSettled, _hasPlayerAnchor, _hasCameraAnchor, _startedNearNpc;
        private float _watchAgeSeconds, _anchorCamYaw;
        private Vector3 _prevPlayerPos, _settledPlayerPos, _anchorCamForward;

        public bool EnableCampBustPortraitExperiment { get; set; } = true;
        public bool IsCampBustPortraitVisible { get; private set; }
        public Rect LastCampBustDrawRect { get; private set; }
        public Rect LastCampBustScreenPixelRect { get; private set; }

        public bool ResolveCampBustState(
            bool isDailyCamp, DialogueLine line, ICharacterPortraitProvider provider, float screenW, float screenH, out Sprite bustSprite,
            CharacterEmotion? emotionOverride = null)
        {
            bustSprite = null;
            if (!EnableCampBustPortraitExperiment || !isDailyCamp || line == null || !line.IsExplicitCampChat || provider == null)
            {
                ClearVisibleState();
                return false;
            }

            CharacterEmotion resolvedEmotion = emotionOverride ?? line.Emotion;
            if (provider.TryResolvePortrait(line.SpeakerId, resolvedEmotion, out Sprite sprite, out _) && sprite != null && sprite.texture != null)
            {
                Rect screenRect = CharacterPortraitDrawer.ComputeHalfBodyBustScreenRect(screenW, screenH, sprite);
                if (screenRect.width > 0f && screenRect.height > 0f)
                {
                    bustSprite = sprite;
                    IsCampBustPortraitVisible = true;
                    LastCampBustScreenPixelRect = screenRect;
                    LastCampBustDrawRect = CharacterPortraitDrawer.ComputeHalfBodyBustRect(sprite);
                    return true;
                }
            }

            ClearVisibleState();
            return false;
        }

        public void BeginDismissWatch(Transform playerTransform, ThirdPersonMover mover, Camera mainCamera, Transform npcTransform)
        {
            _watchActive = true; _watchAgeSeconds = 0f; _camGraceSettled = false;
            _hadMoveInputOnOpen = HasActiveDirectionalInput();
            _coasting = _hadMoveInputOnOpen || (mover != null && mover.NormalizedSpeed > 0.025f);
            _hasPlayerAnchor = playerTransform != null;
            if (_hasPlayerAnchor) _prevPlayerPos = _settledPlayerPos = playerTransform.position;
            _startedNearNpc = _hasPlayerAnchor && npcTransform != null && FlatDist(_prevPlayerPos, npcTransform.position) <= NpcStartNearMeters;
            CaptureCameraAnchor(mainCamera);
        }

        public bool ShouldDismissForPlayerMotion(
            Transform playerTransform, ThirdPersonMover mover, Camera mainCamera, Transform npcTransform, float unscaledDt)
        {
            if (!_watchActive) return false;
            float dt = Mathf.Max(0f, unscaledDt);
            _watchAgeSeconds += dt;

            // 1. Fresh directional input, sustained hold past 0.12s, or dodge dismisses immediately.
            bool moveInputNow = HasActiveDirectionalInput();
            if (moveInputNow) { if (!_hadMoveInputOnOpen || _watchAgeSeconds >= HeldInputGraceSeconds) return true; }
            else _hadMoveInputOnOpen = false;
            if (mover != null && mover.IsDodging) return true;

            // 2. Camera turn check (>6 deg flick immediately, >2.5 deg after 0.12s settle).
            if (mainCamera != null)
            {
                if (_hasCameraAnchor)
                {
                    float camTurn = Mathf.Max(Vector3.Angle(_anchorCamForward, mainCamera.transform.forward),
                        Mathf.Abs(Mathf.DeltaAngle(_anchorCamYaw, mainCamera.transform.eulerAngles.y)));
                    if (_watchAgeSeconds < CamGraceSeconds) { if (camTurn > CamGraceDismissDeg) return true; }
                    else if (!_camGraceSettled) { _camGraceSettled = true; if (camTurn > CamDismissDeg) return true; CaptureCameraAnchor(mainCamera); }
                    else if (camTurn > CamDismissDeg) return true;
                }
                else CaptureCameraAnchor(mainCamera);
            }

            // 3. Distinguish post-release deceleration coasting from intentional movement after settling.
            if (playerTransform == null) return false;
            Vector3 pos = playerTransform.position;
            if (!_hasPlayerAnchor) { _prevPlayerPos = _settledPlayerPos = pos; _hasPlayerAnchor = true; return false; }

            float simDt = Time.deltaTime > 0.0001f ? Time.deltaTime : Mathf.Max(0.008f, dt);
            float stepSpeed = FlatDist(pos, _prevPlayerPos) / simDt;
            _prevPlayerPos = pos;
            float liveSpeed = mover != null ? mover.NormalizedSpeed * MoverMaxSpeed : stepSpeed;

            if (_startedNearNpc && npcTransform != null && FlatDist(pos, npcTransform.position) > NpcWalkAwayMeters) return true;
            if (_coasting)
            {
                if ((liveSpeed <= CoastSettleSpeed && stepSpeed <= CoastSettleSpeed) || _watchAgeSeconds >= CoastMaxSeconds)
                {
                    _coasting = false;
                    _settledPlayerPos = pos;
                }
                return false;
            }
            return Vector3.Distance(pos, _settledPlayerPos) > PostSettleDismissMeters;
        }

        public void ClearVisibleState() { IsCampBustPortraitVisible = false; LastCampBustDrawRect = Rect.zero; LastCampBustScreenPixelRect = Rect.zero; }
        public void ResetDismissWatch() { _watchActive = false; _coasting = false; _camGraceSettled = false; _watchAgeSeconds = 0f; }

        public void DrawCampDialogue(DialogueLine line, ICharacterPortraitProvider provider, Texture2D whiteTex, Font cjkFont, CharacterEmotion? emotionOverride = null)
        {
            if (line == null || whiteTex == null) { ClearVisibleState(); return; }
            EnsureAssetsAndStyles(cjkFont);

            float sw = Screen.width > 0 ? Screen.width : 1920f, sh = Screen.height > 0 ? Screen.height : 1080f;
            float scale = sh / 1080f, uniformCanvasW = sw / Mathf.Max(0.001f, scale);
            Matrix4x4 prevMatrix = GUI.matrix;
            try
            {
                if (ResolveCampBustState(true, line, provider, sw, sh, out Sprite bustSprite, emotionOverride))
                {
                    GUI.matrix = Matrix4x4.identity;
                    float haloSize = 980f * scale;
                    Rect b = LastCampBustScreenPixelRect;
                    bool isDeepSeek = string.Equals(line.SpeakerId, CharacterIds.DeepSeek, StringComparison.OrdinalIgnoreCase);
                    CharacterPortraitDrawer.DrawLinearCorrectTexture(
                        new Rect(b.x + b.width * 0.50f - haloSize * 0.5f, b.y + 365f * scale - haloSize * 0.5f, haloSize, haloSize),
                        isDeepSeek ? _radialHaloCyanTex : _radialHaloTex, FullUv);

                    GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
                    float boxW = Mathf.Clamp(b.x / Mathf.Max(0.001f, scale) + 34f, 760f, 1240f);
                    DrawDialoguePanel(new Rect(0f, 782f, boxW, 224f), line, slantedRight: true);

                    GUI.matrix = Matrix4x4.identity;
                    LastCampBustScreenPixelRect = CharacterPortraitDrawer.DrawHalfBodyBustScreen(bustSprite, sw, sh);
                    IsCampBustPortraitVisible = LastCampBustScreenPixelRect.width > 0f && LastCampBustScreenPixelRect.height > 0f;
                }
                else
                {
                    GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
                    float boxW = Mathf.Min(1320f, uniformCanvasW - 120f);
                    DrawDialoguePanel(new Rect((uniformCanvasW - boxW) * 0.5f, 796f, boxW, 212f), line, slantedRight: false);
                }
            }
            finally { GUI.matrix = prevMatrix; }
        }

        public void DrawCompactCampSubtitle(DialogueLine line, Texture2D whiteTex, Font cjkFont)
        {
            if (line == null || whiteTex == null) return;
            EnsureAssetsAndStyles(cjkFont);
            bool isDeepSeek = string.Equals(line.SpeakerId, CharacterIds.DeepSeek, StringComparison.OrdinalIgnoreCase);
            bool isClaude = string.Equals(line.SpeakerId, CharacterIds.Claude, StringComparison.OrdinalIgnoreCase);
            Color accent = isDeepSeek ? DeepSeekCyan : WarmGold;
            string speaker = isClaude ? "Claude" : (isDeepSeek ? "DeepSeek" : (line.SpeakerName ?? string.Empty));
            string bodyText = line.Text ?? string.Empty;

            float sw = Screen.width > 0 ? Screen.width : 1920f, sh = Screen.height > 0 ? Screen.height : 1080f;
            float scale = sh / 1080f, uniformCanvasW = sw / Mathf.Max(0.001f, scale);

            const float leftPad = 24f, rightPad = 24f, topPad = 12f, gap = 4f, bottomPad = 14f, bottomAnchorY = 798f;
            float boxW = Mathf.Clamp(uniformCanvasW - 160f, 520f, 840f);
            float innerW = Mathf.Max(200f, boxW - leftPad - rightPad);

            float speakerH = Mathf.Max(
                Mathf.Ceil(_subtitleSpeakerStyle.CalcHeight(new GUIContent(speaker), innerW)),
                Mathf.Ceil(_subtitleSpeakerStyle.fontSize * 1.50f));
            float bodyH = Mathf.Max(
                Mathf.Ceil(_subtitleStyle.CalcHeight(new GUIContent(bodyText), innerW)) + 4f,
                Mathf.Ceil(_subtitleStyle.fontSize * 1.45f));
            float totalH = topPad + speakerH + gap + bodyH + bottomPad;

            // Anchor by bottom edge cleanly ABOVE bottom [F] interact prompt (y=825..873) so multi-line text grows upward.
            Rect bar = new Rect((uniformCanvasW - boxW) * 0.5f, bottomAnchorY - totalH, boxW, totalH);

            Matrix4x4 prevMatrix = GUI.matrix;
            Color prevColor = GUI.color;
            try
            {
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
                CharacterPortraitDrawer.DrawLinearCorrectTexture(bar, _controlABoxTex, FullUv);
                GUI.color = accent;
                GUI.DrawTexture(new Rect(bar.x, bar.y, 6f, bar.height), whiteTex);
                GUI.Label(new Rect(bar.x + leftPad, bar.y + topPad, innerW, speakerH), speaker, _subtitleSpeakerStyle);
                GUI.color = BodyWhite;
                GUI.Label(new Rect(bar.x + leftPad, bar.y + topPad + speakerH + gap, innerW, bodyH), bodyText, _subtitleStyle);
            }
            finally
            {
                GUI.color = prevColor;
                GUI.matrix = prevMatrix;
            }
        }

        public void Dispose()
        {
            DestroyTex(ref _radialHaloTex); DestroyTex(ref _radialHaloCyanTex); DestroyTex(ref _slantedBoxTex); DestroyTex(ref _controlABoxTex);
            DestroyTex(ref _starGoldTex); DestroyTex(ref _diamondGoldTex); DestroyTex(ref _starCyanTex); DestroyTex(ref _diamondCyanTex);
        }

        private static bool HasActiveDirectionalInput()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed
                || kb.upArrowKey.isPressed || kb.downArrowKey.isPressed || kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed))
                return true;
            Gamepad gp = Gamepad.current;
            return gp != null && (gp.leftStick.ReadValue().sqrMagnitude > 0.06f || gp.dpad.ReadValue().sqrMagnitude > 0.06f);
        }

        private static float FlatDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        private void CaptureCameraAnchor(Camera mainCamera)
        {
            _hasCameraAnchor = mainCamera != null;
            if (_hasCameraAnchor) { _anchorCamForward = mainCamera.transform.forward; _anchorCamYaw = mainCamera.transform.eulerAngles.y; }
        }

        private void DrawDialoguePanel(Rect box, DialogueLine line, bool slantedRight)
        {
            CharacterPortraitDrawer.DrawLinearCorrectTexture(box, slantedRight ? _slantedBoxTex : _controlABoxTex, FullUv);
            bool isClaude = string.Equals(line.SpeakerId, CharacterIds.Claude, StringComparison.OrdinalIgnoreCase);
            bool isDeepSeek = string.Equals(line.SpeakerId, CharacterIds.DeepSeek, StringComparison.OrdinalIgnoreCase);
            Color accent = isDeepSeek ? DeepSeekCyan : WarmGold;
            string displayName = isClaude ? "Claude" : (isDeepSeek ? "DeepSeek" : line.SpeakerName);
            string roleTitle = isClaude ? "大小姐" : (isDeepSeek ? "鲸潮向导" : string.Empty);

            float textLeft = slantedRight ? 82f : box.x + 86f, headerY = box.y + 30f;
            CharacterPortraitDrawer.DrawLinearCorrectTexture(new Rect(textLeft - 42f, headerY + 7f, 24f, 24f), isDeepSeek ? _starCyanTex : _starGoldTex, FullUv);

            Color prev = GUI.color;
            GUI.color = accent;
            Vector2 nameSize = _speakerStyle.CalcSize(new GUIContent(displayName));
            float nameWidth = Mathf.Max(92f, nameSize.x + 8f);
            float nameHeight = Mathf.Max(56f, nameSize.y + 8f);
            GUI.Label(new Rect(textLeft, headerY - 6f, nameWidth, nameHeight), displayName, _speakerStyle);
            if (!string.IsNullOrEmpty(roleTitle))
            {
                Vector2 titleSize = _titleStyle.CalcSize(new GUIContent(roleTitle));
                float titleHeight = Mathf.Max(44f, titleSize.y + 6f);
                GUI.color = PipeMuted; GUI.Label(new Rect(textLeft + nameWidth + 4f, headerY + 1f, 20f, titleHeight), "|", _titleStyle);
                GUI.color = TitleMuted; GUI.Label(new Rect(textLeft + nameWidth + 26f, headerY + 1f, Mathf.Max(260f, titleSize.x + 12f), titleHeight), roleTitle, _titleStyle);
            }

            float bodyW = slantedRight ? Mathf.Max(460f, box.width - 220f) : box.width - 170f;
            Rect bodyRect = new Rect(textLeft, box.y + 92f, bodyW, box.height - 110f);
            GUI.color = Color.white;
            GUI.Label(new Rect(bodyRect.x + 1.5f, bodyRect.y + 1.5f, bodyRect.width, bodyRect.height), line.Text, _bodyShadowStyle);
            GUI.Label(bodyRect, line.Text, _bodyStyle);
            GUI.color = prev;

            float diamondX = slantedRight ? box.x + box.width * 0.855f : box.xMax - 58f;
            CharacterPortraitDrawer.DrawLinearCorrectTexture(new Rect(diamondX, box.yMax - 50f, 26f, 26f), isDeepSeek ? _diamondCyanTex : _diamondGoldTex, FullUv);
        }

        private void EnsureAssetsAndStyles(Font cjkFont)
        {
            if (_radialHaloTex == null) _radialHaloTex = BuildTex(512, 512, (x, y, w, h) => SampleRadialHalo(x, y, w, h, HaloWarmGold));
            if (_radialHaloCyanTex == null) _radialHaloCyanTex = BuildTex(512, 512, (x, y, w, h) => SampleRadialHalo(x, y, w, h, HaloSkyCyan));
            if (_slantedBoxTex == null) _slantedBoxTex = BuildTex(512, 128, SampleSlantedPanel);
            if (_controlABoxTex == null) _controlABoxTex = BuildTex(16, 128, (x, y, w, h) => y >= h - 2 ? GoldBorderTop : (y <= 1 ? GoldBorderBottom : NavyBg));
            if (_starGoldTex == null) _starGoldTex = BuildTex(32, 32, (x, y, w, h) => SampleGlyph(x, y, w, true, WarmGold));
            if (_diamondGoldTex == null) _diamondGoldTex = BuildTex(32, 32, (x, y, w, h) => SampleGlyph(x, y, w, false, WarmGold));
            if (_starCyanTex == null) _starCyanTex = BuildTex(32, 32, (x, y, w, h) => SampleGlyph(x, y, w, true, DeepSeekCyan));
            if (_diamondCyanTex == null) _diamondCyanTex = BuildTex(32, 32, (x, y, w, h) => SampleGlyph(x, y, w, false, DeepSeekCyan));
            if (_speakerStyle != null && _cachedFont == cjkFont) return;

            _cachedFont = cjkFont;
            _speakerStyle = new GUIStyle(GUI.skin.label)
            {
                font = cjkFont, fontSize = 33, fontStyle = FontStyle.Bold, wordWrap = false,
                clipping = TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0)
            };
            _speakerStyle.normal.textColor = Color.white;
            _titleStyle = new GUIStyle(_speakerStyle) { fontSize = 22, fontStyle = FontStyle.Normal };
            _subtitleSpeakerStyle = new GUIStyle(_speakerStyle)
            {
                fontSize = 22, fontStyle = FontStyle.Bold, wordWrap = false,
                clipping = TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0)
            };
            _subtitleStyle = new GUIStyle(_speakerStyle)
            {
                fontSize = 21, fontStyle = FontStyle.Normal, wordWrap = true,
                clipping = TextClipping.Overflow, padding = new RectOffset(0, 0, 0, 0)
            };
            _bodyStyle = new GUIStyle(_speakerStyle) { fontSize = 30, fontStyle = FontStyle.Normal, wordWrap = true };
            _bodyStyle.normal.textColor = BodyWhite;
            _bodyShadowStyle = new GUIStyle(_bodyStyle);
            _bodyShadowStyle.normal.textColor = new Color(0.02f, 0.04f, 0.08f, 0.72f);
        }

        private static Texture2D BuildTex(int w, int h, Func<int, int, int, int, Color> sampler)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) pixels[y * w + x] = sampler(x, y, w, h);
            tex.SetPixels(pixels); tex.Apply(); return tex;
        }

        private static Color SampleRadialHalo(int x, int y, int w, int h, Color tint)
        {
            float half = (w - 1) * 0.5f, r = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half, g = Mathf.Clamp01(1f - r);
            float rings = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.0028f, 2f)) * 0.44f + Mathf.Exp(-Mathf.Pow((r - 0.89f) / 0.0024f, 2f)) * 0.26f;
            return new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(g * g * 0.50f + rings));
        }

        private static Color SampleSlantedPanel(int x, int y, int w, int h)
        {
            float slantRight = Mathf.Lerp(w * 0.945f, w * 0.895f, 1f - (y / (float)(h - 1)));
            float solid = Mathf.Clamp01((slantRight - x) * 0.75f);
            float tail = x >= slantRight ? Mathf.Clamp01(1f - (x - slantRight) / Mathf.Max(1f, w * 0.055f)) * 0.46f : 0f;
            float mask = Mathf.Max(solid, tail);
            if (mask <= 0.001f) return Color.clear;
            Color c = NavyBg;
            if (y >= h - 2 && solid > 0.25f) c = Color.Lerp(c, GoldBorderTop, 0.95f);
            else if (y <= 1 && solid > 0.25f) c = Color.Lerp(c, GoldBorderBottom, 0.90f);
            c.a *= mask; return c;
        }

        private static Color SampleGlyph(int x, int y, int size, bool isStar, Color tint)
        {
            float half = (size - 1) * 0.5f, nx = Mathf.Abs(x - half) / half, ny = Mathf.Abs(y - half) / half;
            float a = isStar ? Mathf.Clamp01((0.92f - (Mathf.Pow(nx, 0.62f) + Mathf.Pow(ny, 0.62f))) * 4.5f)
                : Mathf.Clamp01(Mathf.Max((0.10f - Mathf.Abs(nx + ny - 0.82f)) * 12f, (0.40f - (nx + ny)) * 8f));
            return new Color(tint.r, tint.g, tint.b, a);
        }

        private static void DestroyTex(ref Texture2D tex)
        {
            if (tex == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(tex); else UnityEngine.Object.DestroyImmediate(tex);
            tex = null;
        }
    }
}
