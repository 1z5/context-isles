using System;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Owns all Boss presentation: runtime URP materials, hit-flash/state tint, telegraph ring sized to the
    /// real hazard radius, orbit-shard spin, and Claude TargetMark stack pips. Disposes materials explicitly.
    /// </summary>
    public sealed class BossVisualPresenter
    {
        public static readonly Color BaseCoreColor = new Color(0.55f, 0.25f, 0.85f, 1f);
        public static readonly Color RedAlertColor = new Color(0.95f, 0.20f, 0.22f, 1f);
        public static readonly Color GoldAlertColor = new Color(1.0f, 0.82f, 0.16f, 1f);
        public static readonly Color BrokenColor = new Color(0.32f, 0.72f, 0.96f, 1f);
        private static readonly Color DefeatedColor = new Color(0.25f, 0.28f, 0.34f, 1f);

        private readonly Renderer _coreRenderer;
        private readonly Renderer _telegraphRingRenderer;
        private readonly Transform _orbitRing;
        private readonly Transform[] _markPips;
        private Material _coreMat;
        private Material _telegraphMat;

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
                _telegraphMat = CombatVfxPrimitives.CreateUrpColorMaterial(RedAlertColor);
                _telegraphRingRenderer.sharedMaterial = _telegraphMat;
                _telegraphRingRenderer.enabled = false;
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
            if (red)
            {
                _telegraphRingRenderer.transform.localScale = new Vector3(redRadius * 2f, 0.03f, redRadius * 2f);
                SetColor(_telegraphMat, RedAlertColor);
            }
            else if (gold)
            {
                _telegraphRingRenderer.transform.localScale = new Vector3(goldRadius * 2f, 0.02f, goldRadius * 2f);
                SetColor(_telegraphMat, GoldAlertColor);
            }
        }

        public void Spin(BossCombatState state, float dt)
        {
            if (_orbitRing == null || state == BossCombatState.Defeated) return;
            float speed = state == BossCombatState.Broken ? 18f : (state == BossCombatState.GoldChargeTelegraph ? 260f : 75f);
            _orbitRing.Rotate(0f, speed * dt, 0f);
        }

        public void UpdateTint(BossCombatState state, bool hitFlash)
        {
            Color target = BaseCoreColor;
            if (hitFlash) target = Color.white;
            else if (state == BossCombatState.RedSlamTelegraph) target = RedAlertColor;
            else if (state == BossCombatState.GoldChargeTelegraph) target = GoldAlertColor;
            else if (state == BossCombatState.Broken) target = BrokenColor;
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
            if (_telegraphMat != null) UnityEngine.Object.Destroy(_telegraphMat);
            _coreMat = null;
            _telegraphMat = null;
        }

        private static void SetColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
        }
    }
}
