using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Owns all Boss presentation: high-contrast core silhouette, translucent URP telegraph fill with crisp
    /// outer border & expanding countdown ring, orbit-shard spin, and Claude TargetMark stack pips.
    /// </summary>
    public sealed class BossVisualPresenter
    {
        private const int RingSegments = 48;

        public static readonly Color BaseCoreColor = new Color(0.32f, 0.16f, 0.56f, 1f);
        public static readonly Color RedAlertColor = new Color(0.95f, 0.20f, 0.22f, 1f);
        public static readonly Color GoldAlertColor = new Color(1.0f, 0.82f, 0.16f, 1f);
        public static readonly Color StaggerColor = new Color(0.24f, 0.58f, 0.68f, 1f);
        public static readonly Color BrokenColor = new Color(0.24f, 0.84f, 1.0f, 1f);

        private static readonly Color RedCoreTint = new Color(0.74f, 0.14f, 0.22f, 1f);
        private static readonly Color GoldCoreTint = new Color(0.62f, 0.36f, 0.06f, 1f);
        private static readonly Color DefeatedColor = new Color(0.22f, 0.25f, 0.30f, 1f);
        private static readonly Color RedFillColor = new Color(0.95f, 0.16f, 0.20f, 0.22f);
        private static readonly Color GoldFillColor = new Color(1.00f, 0.78f, 0.10f, 0.18f);

        private readonly Renderer _coreRenderer;
        private readonly Renderer _telegraphRingRenderer;
        private readonly Transform _orbitRing;
        private readonly Transform[] _markPips;
        private Material _coreMat;
        private Material _telegraphFillMat;
        private Material _borderRingMat;
        private Material _progressRingMat;
        private LineRenderer _borderRing;
        private LineRenderer _progressRing;
        private float _activeTelegraphRadius;

        public BossVisualPresenter(Renderer coreRenderer, Renderer telegraphRingRenderer, Transform orbitRing, Transform[] markPips)
        {
            _coreRenderer = coreRenderer;
            _telegraphRingRenderer = telegraphRingRenderer;
            _orbitRing = orbitRing;
            _markPips = markPips ?? Array.Empty<Transform>();

            if (_coreRenderer != null)
            {
                _coreMat = CombatVfxPrimitives.CreateUrpColorMaterial(BaseCoreColor);
                _coreRenderer.sharedMaterial = _coreMat;
            }

            if (_telegraphRingRenderer != null)
            {
                _telegraphFillMat = CombatVfxPrimitives.CreateUrpTransparentMaterial(RedFillColor);
                _telegraphRingRenderer.sharedMaterial = _telegraphFillMat;
                _telegraphRingRenderer.enabled = false;

                Transform root = _telegraphRingRenderer.transform.parent != null
                    ? _telegraphRingRenderer.transform.parent
                    : _telegraphRingRenderer.transform;
                _borderRingMat = CombatVfxPrimitives.CreateUrpColorMaterial(RedAlertColor);
                _progressRingMat = CombatVfxPrimitives.CreateUrpColorMaterial(Color.white);
                _borderRing = CreateRingLine(root, "TelegraphBorderRing", 0.22f, _borderRingMat);
                _progressRing = CreateRingLine(root, "TelegraphProgressRing", 0.15f, _progressRingMat);
                SetRingsVisible(false);
            }
        }

        /// <summary>World radius of the currently visible telegraph ring (0 when hidden). Ring is a unit-diameter cylinder.</summary>
        public float TelegraphRingRadius =>
            _telegraphRingRenderer != null && _telegraphRingRenderer.enabled
                ? _telegraphRingRenderer.transform.lossyScale.x * 0.5f
                : 0f;

        public void ShowTelegraphFor(BossCombatState state, float redRadius, float goldRadius)
        {
            if (_telegraphRingRenderer == null) return;

            bool red = state == BossCombatState.RedSlamTelegraph;
            bool gold = state == BossCombatState.GoldChargeTelegraph;
            _telegraphRingRenderer.enabled = red || gold;
            SetRingsVisible(red || gold);

            if (red)
            {
                _activeTelegraphRadius = redRadius;
                _telegraphRingRenderer.transform.localScale = new Vector3(redRadius * 2f, 0.02f, redRadius * 2f);
                SetColor(_telegraphFillMat, RedFillColor);
                SetColor(_borderRingMat, RedAlertColor);
                SetColor(_progressRingMat, new Color(1.0f, 0.62f, 0.62f, 1f));
                UpdateCircle(_borderRing, redRadius, 0.08f);
                UpdateCircle(_progressRing, redRadius * 0.15f, 0.10f);
            }
            else if (gold)
            {
                _activeTelegraphRadius = goldRadius;
                _telegraphRingRenderer.transform.localScale = new Vector3(goldRadius * 2f, 0.02f, goldRadius * 2f);
                SetColor(_telegraphFillMat, GoldFillColor);
                SetColor(_borderRingMat, GoldAlertColor);
                SetColor(_progressRingMat, new Color(1.0f, 0.96f, 0.68f, 1f));
                UpdateCircle(_borderRing, goldRadius, 0.08f);
                UpdateCircle(_progressRing, goldRadius * 0.15f, 0.10f);
            }
            else
            {
                _activeTelegraphRadius = 0f;
            }
        }

        public void UpdateTelegraphProgress(float progress)
        {
            if (_progressRing == null || !_progressRing.enabled || _activeTelegraphRadius <= 0.01f) return;
            float r = Mathf.Lerp(_activeTelegraphRadius * 0.15f, _activeTelegraphRadius, Mathf.Clamp01(progress));
            UpdateCircle(_progressRing, r, 0.10f);
        }

        public void Spin(BossCombatState state, float dt)
        {
            if (_orbitRing == null || state == BossCombatState.Defeated) return;
            float speed = state == BossCombatState.Broken ? 18f : (state == BossCombatState.GoldChargeTelegraph ? 260f : 75f);
            _orbitRing.Rotate(0f, speed * dt, 0f);
        }

        public void UpdateTint(BossCombatState state, BossBreakKind breakKind, bool hitFlash)
        {
            Color target = BaseCoreColor;
            if (hitFlash) target = Color.white;
            else if (state == BossCombatState.RedSlamTelegraph) target = RedCoreTint;
            else if (state == BossCombatState.GoldChargeTelegraph) target = GoldCoreTint;
            else if (state == BossCombatState.Broken) target = breakKind == BossBreakKind.OverloadBreak ? BrokenColor : StaggerColor;
            else if (state == BossCombatState.Defeated) target = DefeatedColor;
            SetColor(_coreMat, target);
        }

        public void UpdateMarkPips(int activeStacks)
        {
            for (int i = 0; i < _markPips.Length; i++)
            {
                if (_markPips[i] != null) _markPips[i].gameObject.SetActive(i < activeStacks);
            }
        }

        public void Dispose()
        {
            if (_coreMat != null) UnityEngine.Object.Destroy(_coreMat);
            if (_telegraphFillMat != null) UnityEngine.Object.Destroy(_telegraphFillMat);
            if (_borderRingMat != null) UnityEngine.Object.Destroy(_borderRingMat);
            if (_progressRingMat != null) UnityEngine.Object.Destroy(_progressRingMat);
            if (_borderRing != null) UnityEngine.Object.Destroy(_borderRing.gameObject);
            if (_progressRing != null) UnityEngine.Object.Destroy(_progressRing.gameObject);
            _coreMat = null;
            _telegraphFillMat = null;
            _borderRingMat = null;
            _progressRingMat = null;
            _borderRing = null;
            _progressRing = null;
        }

        private void SetRingsVisible(bool visible)
        {
            if (_borderRing != null) _borderRing.enabled = visible;
            if (_progressRing != null) _progressRing.enabled = visible;
        }

        private static LineRenderer CreateRingLine(Transform parent, string name, float width, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = RingSegments;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = mat;
            return lr;
        }

        private static void UpdateCircle(LineRenderer lr, float radius, float y)
        {
            if (lr == null) return;
            for (int i = 0; i < RingSegments; i++)
            {
                float rad = (i / (float)RingSegments) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(rad) * radius, y, Mathf.Sin(rad) * radius));
            }
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
        }
    }
}
