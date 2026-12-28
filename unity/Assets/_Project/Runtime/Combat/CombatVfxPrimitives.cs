using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Clean URP-safe procedural VFX primitives for M1/M2 combat feedback (zero missing shaders,
    /// immediate collider disable on creation, automatic Material disposal on destroy).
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
            mat.SetOverrideTag("RenderType", "Transparent");
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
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
            ContextIsles.Runtime.Core.StylizedVisualLibrarySO lib = ContextIsles.Runtime.Core.StylizedVisualLibrarySO.Active;
            Mesh arcMesh = lib != null ? lib.SlashArcMesh : null;
            if (arcMesh != null)
            {
                var go = new GameObject("VFX_SlashArc");
                go.transform.SetPositionAndRotation(pos, rot);
                go.AddComponent<MeshFilter>().sharedMesh = arcMesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();

                Shader slashShader = (lib.AnimeSlashShader != null ? lib.AnimeSlashShader : Shader.Find("ContextIsles/AnimeSlashVfx"));
                Material mat;
                if (slashShader != null)
                {
                    mat = new Material(slashShader);
                    mat.SetColor("_CoreColor", new Color(color.r * 2.4f + 0.4f, color.g * 2.2f + 0.35f, color.b * 1.9f + 0.25f, 1f));
                    mat.SetColor("_TrailColor", new Color(color.r * 1.8f, color.g * 1.4f, color.b * 1.2f, 0.9f));
                    mat.SetFloat("_SweepSpeed", 7.0f);
                    mat.SetFloat("_AlphaScale", 1.05f);
                }
                else
                {
                    mat = CreateUrpTransparentMaterial(color);
                }

                mr.sharedMaterial = mat;
                float s = Mathf.Max(0.35f, width * 0.24f);
                Vector3 start = new Vector3(s * 0.65f, s * 0.85f, s * 0.65f);
                Vector3 end = new Vector3(s * 1.18f, s * 0.95f, s * 1.18f);
                go.transform.localScale = start;
                go.AddComponent<TransientScaleFade>().Init(mat, start, end, duration);
                return;
            }

            GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fallback.name = "VFX_Slash";
            DestroyCollider(fallback);
            fallback.transform.SetPositionAndRotation(pos, rot);
            Vector3 fbStart = new Vector3(width * 0.4f, 0.08f, 0.55f);
            Vector3 fbEnd = new Vector3(width, 0.03f, 0.9f);
            fallback.transform.localScale = fbStart;

            Renderer r = fallback.GetComponent<Renderer>();
            Material fbMat = CreateUrpColorMaterial(color);
            r.sharedMaterial = fbMat;

            TransientScaleFade fx = fallback.AddComponent<TransientScaleFade>();
            fx.Init(fbMat, fbStart, fbEnd, duration);
        }

        public static void SpawnGoldenPillarBurst(Vector3 pos, float duration = 0.36f)
        {
            GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pillar.name = "VFX_GoldenPillar";
            DestroyCollider(pillar);
            pillar.transform.position = pos + Vector3.up * 2.2f;
            Vector3 start = new Vector3(1.1f, 3.0f, 1.1f);
            Vector3 end = new Vector3(0.18f, 4.6f, 0.18f);
            pillar.transform.localScale = start;

            Material mat = CreateUrpTransparentMaterial(new Color(1.0f, 0.88f, 0.24f, 0.65f));
            pillar.GetComponent<Renderer>().sharedMaterial = mat;
            pillar.AddComponent<TransientScaleFade>().Init(mat, start, end, duration);

            SpawnSlashArc(pos + Vector3.up * 1.35f, Quaternion.Euler(28f, 0f, 38f), new Color(1.0f, 0.92f, 0.32f, 1f), 4.2f, duration * 0.75f);
            SpawnSlashArc(pos + Vector3.up * 1.35f, Quaternion.Euler(-28f, 90f, -38f), new Color(1.0f, 0.72f, 0.18f, 1f), 4.2f, duration * 0.75f);
        }

        public static ChargeOrbVisual SpawnChargeOrb(
            Vector3 pos,
            ContextPayload payload,
            float goldenMin = CombatBalanceDefaults.GoldenWindowMin,
            float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            GameObject root = new GameObject($"ChargeOrb_{payload.Id}");
            root.transform.position = pos;
            ChargeOrbVisual orb = root.AddComponent<ChargeOrbVisual>();
            orb.Initialize(payload, goldenMin, goldenMax);
            return orb;
        }

        public static FieldZoneVisual SpawnFieldZone(Vector3 pos, ContextPayload payload, float radius)
        {
            GameObject root = new GameObject($"FieldZone_{payload.Id}");
            root.transform.position = pos;
            FieldZoneVisual zone = root.AddComponent<FieldZoneVisual>();
            zone.Initialize(payload, radius);
            return zone;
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
            if (_elapsed >= _duration) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_ownedMat != null) Destroy(_ownedMat);
        }
    }

    public sealed class ChargeOrbVisual : MonoBehaviour
    {
        private ContextPayload _payload;
        private float _goldenMin = CombatBalanceDefaults.GoldenWindowMin;
        private float _goldenMax = CombatBalanceDefaults.GoldenWindowMax;
        private Transform _core;
        private Transform _ring;
        private Material _coreMat;
        private Material _ringMat;

        private static readonly Color WaterBlue = new Color(0.20f, 0.68f, 1.0f, 1f);
        private static readonly Color GoldenGlow = new Color(1.0f, 0.84f, 0.22f, 1f);
        private static readonly Color OverMature = new Color(0.55f, 0.88f, 1f, 1f);

        public void Initialize(
            ContextPayload payload,
            float goldenMin = CombatBalanceDefaults.GoldenWindowMin,
            float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            _payload = payload;
            _goldenMin = goldenMin;
            _goldenMax = goldenMax;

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
            bool inGolden = _payload.IsInGoldenWindow(_goldenMin, _goldenMax);
            float coreScale = Mathf.Lerp(0.45f, 1.35f, m);
            _core.localScale = Vector3.one * coreScale;
            _core.Rotate(0f, 140f * Time.deltaTime, 0f);

            float ringScale = Mathf.Lerp(2.8f, 0.9f, m);
            _ring.localScale = new Vector3(ringScale, 0.03f, ringScale);

            Color activeColor = inGolden ? GoldenGlow : (m > _goldenMax ? OverMature : WaterBlue);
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

    public sealed class FieldZoneVisual : MonoBehaviour
    {
        private ContextPayload _payload;
        private Material _fillMat;
        private Material _rimMat;

        public void Initialize(ContextPayload payload, float radius)
        {
            _payload = payload;
            float r = Mathf.Max(1.5f, radius);

            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "ZoneDisc";
            CombatVfxPrimitives.DestroyCollider(disc);
            disc.transform.SetParent(transform, false);
            disc.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            disc.transform.localScale = new Vector3(r * 2f, 0.02f, r * 2f);
            _fillMat = CombatVfxPrimitives.CreateUrpTransparentMaterial(new Color(0.16f, 0.68f, 1.0f, 0.22f));
            disc.GetComponent<Renderer>().sharedMaterial = _fillMat;

            var rimGo = new GameObject("ZoneBorder");
            rimGo.transform.SetParent(transform, false);
            LineRenderer lr = rimGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = 40;
            lr.startWidth = 0.16f;
            lr.endWidth = 0.16f;
            _rimMat = CombatVfxPrimitives.CreateUrpColorMaterial(new Color(0.30f, 0.86f, 1.0f, 1f));
            lr.sharedMaterial = _rimMat;
            for (int i = 0; i < 40; i++)
            {
                float rad = (i / 40f) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(rad) * r, 0.09f, Mathf.Sin(rad) * r));
            }
        }

        private void Update()
        {
            if (_payload == null || !_payload.IsActive) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (_fillMat != null) Destroy(_fillMat);
            if (_rimMat != null) Destroy(_rimMat);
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
            if (toTarget.magnitude < 0.9f)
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
