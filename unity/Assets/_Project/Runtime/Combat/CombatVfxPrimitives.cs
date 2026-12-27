using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Clean URP-safe procedural VFX primitives for M1 combat feedback (zero missing shaders,
    /// automatic Material disposal on destroy).
    /// </summary>
    public static class CombatVfxPrimitives
    {
        public static Material CreateUrpColorMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            return mat;
        }

        public static Material CreateUrpTransparentMaterial(Color color)
        {
            Material mat = CreateUrpColorMaterial(color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return mat;
        }

        public static void SpawnExpandingRing(Vector3 pos, Color color, float startScale, float endScale, float duration)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "VFX_Ring";
            DestroyCollider(go);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(startScale, 0.04f, startScale);

            Renderer r = go.GetComponent<Renderer>();
            Material mat = CreateUrpColorMaterial(color);
            r.sharedMaterial = mat;

            TransientScaleFade fx = go.AddComponent<TransientScaleFade>();
            fx.Init(mat, new Vector3(startScale, 0.04f, startScale), new Vector3(endScale, 0.02f, endScale), duration);
        }

        public static void SpawnSlashArc(Vector3 pos, Quaternion rot, Color color, float width, float duration)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "VFX_Slash";
            DestroyCollider(go);
            go.transform.SetPositionAndRotation(pos, rot);
            Vector3 start = new Vector3(width * 0.4f, 0.08f, 0.55f);
            Vector3 end = new Vector3(width, 0.03f, 0.9f);
            go.transform.localScale = start;

            Renderer r = go.GetComponent<Renderer>();
            Material mat = CreateUrpColorMaterial(color);
            r.sharedMaterial = mat;

            TransientScaleFade fx = go.AddComponent<TransientScaleFade>();
            fx.Init(mat, start, end, duration);
        }

        public static ChargeOrbVisual SpawnChargeOrb(Vector3 pos, ContextPayload payload)
        {
            GameObject root = new GameObject($"ChargeOrb_{payload.Id}");
            root.transform.position = pos;
            ChargeOrbVisual orb = root.AddComponent<ChargeOrbVisual>();
            orb.Initialize(payload);
            return orb;
        }

        public static HomingMissileVisual SpawnHomingMissile(Vector3 startPos, Transform target, int damage, float arcSign, Action<int, Vector3> onImpact)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "VFX_HomingMissile";
            DestroyCollider(go);
            go.transform.position = startPos;
            go.transform.localScale = Vector3.one * 0.34f;

            Renderer r = go.GetComponent<Renderer>();
            Material mat = CreateUrpColorMaterial(new Color(0.24f, 0.78f, 1.0f, 1f));
            r.sharedMaterial = mat;

            HomingMissileVisual missile = go.AddComponent<HomingMissileVisual>();
            missile.Initialize(target, damage, arcSign, mat, onImpact);
            return missile;
        }

        public static void DestroyCollider(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                // Disable immediately so same-frame LateUpdate camera/cover casts never hit a doomed primitive collider.
                col.enabled = false;
                if (Application.isPlaying) UnityEngine.Object.Destroy(col);
                else UnityEngine.Object.DestroyImmediate(col);
            }
        }
    }

    public sealed class TransientScaleFade : MonoBehaviour
    {
        private Material _ownedMat;
        private Vector3 _startScale;
        private Vector3 _endScale;
        private float _duration;
        private float _elapsed;

        public void Init(Material ownedMat, Vector3 startScale, Vector3 endScale, float duration)
        {
            _ownedMat = ownedMat;
            _startScale = startScale;
            _endScale = endScale;
            _duration = Mathf.Max(0.05f, duration);
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            transform.localScale = Vector3.Lerp(_startScale, _endScale, t);
            if (_elapsed >= _duration)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (_ownedMat != null) Destroy(_ownedMat);
        }
    }

    public sealed class ChargeOrbVisual : MonoBehaviour
    {
        private ContextPayload _payload;
        private Transform _core;
        private Transform _ring;
        private Material _coreMat;
        private Material _ringMat;

        private static readonly Color WaterBlue = new Color(0.20f, 0.68f, 1.0f, 1f);
        private static readonly Color GoldenGlow = new Color(1.0f, 0.84f, 0.22f, 1f);
        private static readonly Color OverMature = new Color(0.55f, 0.88f, 1.0f, 1f);

        public void Initialize(ContextPayload payload)
        {
            _payload = payload;

            GameObject coreGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            coreGo.name = "OrbCore";
            CombatVfxPrimitives.DestroyCollider(coreGo);
            coreGo.transform.SetParent(transform, false);
            _core = coreGo.transform;
            _coreMat = CombatVfxPrimitives.CreateUrpColorMaterial(WaterBlue);
            coreGo.GetComponent<Renderer>().sharedMaterial = _coreMat;

            GameObject ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringGo.name = "TimingRing";
            CombatVfxPrimitives.DestroyCollider(ringGo);
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localPosition = new Vector3(0f, -0.75f, 0f);
            _ring = ringGo.transform;
            _ringMat = CombatVfxPrimitives.CreateUrpColorMaterial(WaterBlue);
            ringGo.GetComponent<Renderer>().sharedMaterial = _ringMat;
        }

        private void Update()
        {
            if (_payload == null || !_payload.IsActive)
            {
                Destroy(gameObject);
                return;
            }

            float m = Mathf.Clamp01(_payload.Maturity);
            bool inGolden = _payload.IsInGoldenWindow();
            float coreScale = Mathf.Lerp(0.45f, 1.35f, m);
            _core.localScale = Vector3.one * coreScale;
            _core.Rotate(0f, 140f * Time.deltaTime, 0f);

            float ringScale = Mathf.Lerp(2.8f, 0.9f, m);
            _ring.localScale = new Vector3(ringScale, 0.03f, ringScale);

            Color activeColor = inGolden ? GoldenGlow : (m > 0.9f ? OverMature : WaterBlue);
            SetMatColor(_coreMat, activeColor);
            SetMatColor(_ringMat, inGolden ? GoldenGlow : WaterBlue);
        }

        private static void SetMatColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
        }

        private void OnDestroy()
        {
            if (_coreMat != null) Destroy(_coreMat);
            if (_ringMat != null) Destroy(_ringMat);
        }
    }

    public sealed class HomingMissileVisual : MonoBehaviour
    {
        private Transform _target;
        private int _damage;
        private float _arcSign;
        private Material _ownedMat;
        private Action<int, Vector3> _onImpact;
        private Vector3 _velocity;
        private float _life;
        private bool _cancelled;

        public void Initialize(Transform target, int damage, float arcSign, Material ownedMat, Action<int, Vector3> onImpact)
        {
            _target = target;
            _damage = damage;
            _arcSign = arcSign;
            _ownedMat = ownedMat;
            _onImpact = onImpact;
            _cancelled = false;
            _velocity = (Vector3.up * 4.5f + Vector3.right * (_arcSign * 5.5f));
        }

        public void CancelAndDestroy()
        {
            _cancelled = true;
            _onImpact = null;
            Destroy(gameObject);
        }

        private void Update()
        {
            if (_cancelled) return;
            float dt = Time.deltaTime;
            _life += dt;
            if (_target == null || _life > 3.5f)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 aimPoint = _target.position + Vector3.up * 1.4f;
            Vector3 toTarget = aimPoint - transform.position;
            float dist = toTarget.magnitude;
            if (dist < 0.9f)
            {
                Action<int, Vector3> impact = _onImpact;
                _onImpact = null;
                _cancelled = true;
                impact?.Invoke(_damage, aimPoint);
                CombatVfxPrimitives.SpawnExpandingRing(aimPoint, new Color(0.22f, 0.78f, 1.0f, 1f), 0.3f, 1.8f, 0.22f);
                Destroy(gameObject);
                return;
            }

            Vector3 desiredVel = toTarget.normalized * 18f;
            _velocity = Vector3.Lerp(_velocity, desiredVel, 1f - Mathf.Exp(-7.5f * dt));
            transform.position += _velocity * dt;
        }

        private void OnDestroy()
        {
            if (_ownedMat != null) Destroy(_ownedMat);
        }
    }
}
