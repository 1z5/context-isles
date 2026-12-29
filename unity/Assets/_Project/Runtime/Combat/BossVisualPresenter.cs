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
        private const float RecoilDuration = 0.28f;
        private const float CrackPulseDuration = 0.24f;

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
        private static readonly Color HitCrackColor = new Color(1.00f, 0.84f, 0.36f, 1f);
        private static readonly Color BrokenCrackColor = new Color(0.45f, 0.96f, 1.00f, 1f);

        private readonly Renderer _coreRenderer;
        private readonly Renderer _telegraphRingRenderer;
        private readonly Transform _orbitRing;
        private readonly Transform[] _markPips;
        private readonly Vector3 _orbitRingBaseLocalPos;
        private readonly Quaternion _orbitRingBaseLocalRot;
        private Material _coreMat;
        private Material _telegraphFillMat;
        private Material _borderRingMat;
        private Material _progressRingMat;
        private Material _contactShadowMat;
        private GameObject _contactShadowGo;
        private LineRenderer _borderRing;
        private LineRenderer _progressRing;
        private float _activeTelegraphRadius;
        private float _spinYawDegrees;

        private bool _recoilActive;
        private float _recoilElapsed;
        private float _recoilAmplitude;
        private float _currentRecoilValue;
        private Vector3 _recoilLocalDir = Vector3.back;
        private float _crackPulseRemaining;
        private float _crackPulsePeak;
        private Color _crackPulseColor = HitCrackColor;

        public BossVisualPresenter(Renderer coreRenderer, Renderer telegraphRingRenderer, Transform orbitRing, Transform[] markPips)
        {
            _coreRenderer = coreRenderer;
            _telegraphRingRenderer = telegraphRingRenderer;
            _orbitRing = orbitRing;
            _markPips = markPips ?? Array.Empty<Transform>();

            if (_orbitRing != null)
            {
                _orbitRingBaseLocalPos = _orbitRing.localPosition;
                _orbitRingBaseLocalRot = _orbitRing.localRotation;
            }
            else
            {
                _orbitRingBaseLocalPos = Vector3.zero;
                _orbitRingBaseLocalRot = Quaternion.identity;
            }

            if (_coreRenderer != null)
            {
                _coreMat = CombatVfxPrimitives.CreateEnemyToonMaterial(BaseCoreColor, rimStrength: 0.45f, specStrength: 0.38f);
                _coreRenderer.sharedMaterial = _coreMat;
                _coreRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                _coreRenderer.receiveShadows = true;
            }

            Transform bossRoot = _telegraphRingRenderer != null && _telegraphRingRenderer.transform.parent != null
                ? _telegraphRingRenderer.transform.parent
                : (_coreRenderer != null ? _coreRenderer.transform.parent : null);
            if (bossRoot != null)
            {
                _contactShadowGo = CombatVfxPrimitives.CreateContactShadowBlob(
                    bossRoot, radius: 2.2f, opacity: 0.38f, out _contactShadowMat, yOffset: 0.025f);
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

        public float ActiveRingRecoilMagnitude => _recoilActive ? Mathf.Abs(_currentRecoilValue) : 0f;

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
            _spinYawDegrees = (_spinYawDegrees + speed * dt) % 360f;
        }

        public void TriggerHitReaction(Vector3 localPushDir, float strength, bool isBreak)
        {
            localPushDir.y = 0f;
            _recoilLocalDir = localPushDir.sqrMagnitude > 0.0001f ? localPushDir.normalized : Vector3.back;
            _recoilAmplitude = Mathf.Clamp(strength, 0.2f, 1.6f);
            _recoilElapsed = 0f;
            _recoilActive = true;

            _crackPulsePeak = Mathf.Clamp(0.55f + _recoilAmplitude * 0.62f, 0.55f, 1.45f);
            _crackPulseRemaining = CrackPulseDuration;
            _crackPulseColor = isBreak ? BrokenCrackColor : HitCrackColor;
            ApplyOrbitRingTransform();
        }

        public void TickHitFeedback(float dt, bool isVisualHitstop)
        {
            if (!isVisualHitstop)
            {
                if (_recoilActive)
                {
                    _recoilElapsed += dt;
                    if (_recoilElapsed >= RecoilDuration)
                    {
                        _recoilActive = false;
                        _currentRecoilValue = 0f;
                    }
                }

                if (_crackPulseRemaining > 0f)
                {
                    _crackPulseRemaining = Mathf.Max(0f, _crackPulseRemaining - dt);
                }
            }

            ApplyOrbitRingTransform();
        }

        public void ResetHitFeedback()
        {
            _recoilActive = false;
            _recoilElapsed = 0f;
            _recoilAmplitude = 0f;
            _currentRecoilValue = 0f;
            _crackPulseRemaining = 0f;
            _crackPulsePeak = 0f;
            ApplyOrbitRingTransform();
        }

        public void UpdateTint(BossCombatState state, BossBreakKind breakKind, float hitFlashNormalized)
        {
            if (_coreMat == null) return;
            Color target = BaseCoreColor;
            if (state == BossCombatState.RedSlamTelegraph) target = RedCoreTint;
            else if (state == BossCombatState.GoldChargeTelegraph) target = GoldCoreTint;
            else if (state == BossCombatState.Broken) target = breakKind == BossBreakKind.OverloadBreak ? BrokenColor : StaggerColor;
            else if (state == BossCombatState.Defeated) target = DefeatedColor;

            float flashAmt = Mathf.Clamp01(hitFlashNormalized) * 0.72f;
            if (_coreMat.HasProperty(CombatVfxPrimitives.FlashAmountPropId))
            {
                SetColor(_coreMat, target);
                _coreMat.SetFloat(CombatVfxPrimitives.FlashAmountPropId, flashAmt);
            }
            else
            {
                SetColor(_coreMat, Color.Lerp(target, Color.white, flashAmt));
            }

            if (_coreMat.HasProperty(CombatVfxPrimitives.CrackAmountPropId))
            {
                float pulseCrack = _crackPulseRemaining > 0f
                    ? Mathf.Clamp01(_crackPulseRemaining / CrackPulseDuration) * _crackPulsePeak
                    : 0f;
                float brokenCrack = state == BossCombatState.Broken
                    ? (breakKind == BossBreakKind.OverloadBreak ? 0.55f : 0.32f)
                    : 0f;
                _coreMat.SetFloat(CombatVfxPrimitives.CrackAmountPropId, Mathf.Max(pulseCrack, brokenCrack));
                if (_coreMat.HasProperty(CombatVfxPrimitives.CrackColorPropId))
                {
                    Color crackCol = state == BossCombatState.Broken ? BrokenCrackColor : _crackPulseColor;
                    _coreMat.SetColor(CombatVfxPrimitives.CrackColorPropId, crackCol);
                }
            }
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
            if (_contactShadowMat != null) UnityEngine.Object.Destroy(_contactShadowMat);
            if (_contactShadowGo != null) UnityEngine.Object.Destroy(_contactShadowGo);
            if (_borderRing != null) UnityEngine.Object.Destroy(_borderRing.gameObject);
            if (_progressRing != null) UnityEngine.Object.Destroy(_progressRing.gameObject);
            _coreMat = null;
            _telegraphFillMat = null;
            _borderRingMat = null;
            _progressRingMat = null;
            _contactShadowMat = null;
            _contactShadowGo = null;
            _borderRing = null;
            _progressRing = null;
        }

        private void ApplyOrbitRingTransform()
        {
            if (_orbitRing == null) return;

            float deflect = 0f;
            if (_recoilActive)
            {
                float u = Mathf.Clamp01(_recoilElapsed / RecoilDuration);
                float env = (1f - u) * (1f - u);
                float response = Mathf.Cos(u * Mathf.PI * 1.85f) * env;
                deflect = response * _recoilAmplitude;
            }

            _currentRecoilValue = deflect;
            Quaternion spinRot = _orbitRingBaseLocalRot * Quaternion.Euler(0f, _spinYawDegrees, 0f);
            if (Mathf.Abs(deflect) > 0.0005f)
            {
                Vector3 tiltAxis = Vector3.Cross(Vector3.up, _recoilLocalDir);
                Quaternion tiltRot = tiltAxis.sqrMagnitude > 0.0001f
                    ? Quaternion.AngleAxis(deflect * 18f, tiltAxis.normalized)
                    : Quaternion.identity;
                _orbitRing.localRotation = tiltRot * spinRot;
                _orbitRing.localPosition = _orbitRingBaseLocalPos + _recoilLocalDir * (deflect * 0.22f);
            }
            else
            {
                _orbitRing.localRotation = spinRot;
                _orbitRing.localPosition = _orbitRingBaseLocalPos;
            }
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
