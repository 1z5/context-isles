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
        public static readonly int BaseColorPropId = Shader.PropertyToID("_BaseColor");
        public static readonly int RimStrengthPropId = Shader.PropertyToID("_RimStrength");
        public static readonly int SpecStrengthPropId = Shader.PropertyToID("_SpecStrength");
        public static readonly int FlashColorPropId = Shader.PropertyToID("_FlashColor");
        public static readonly int FlashAmountPropId = Shader.PropertyToID("_FlashAmount");
        public static readonly int CrackColorPropId = Shader.PropertyToID("_CrackColor");
        public static readonly int CrackAmountPropId = Shader.PropertyToID("_CrackAmount");
        public static readonly int JellyRimBoostPropId = Shader.PropertyToID("_JellyRimBoost");
        public static readonly int ModePropId = Shader.PropertyToID("_Mode");
        public static readonly int AgePropId = Shader.PropertyToID("_Age");
        public static readonly int AlphaScalePropId = Shader.PropertyToID("_AlphaScale");

        private static readonly int SrcBlendPropId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendPropId = Shader.PropertyToID("_DstBlend");
        private static readonly int ZWritePropId = Shader.PropertyToID("_ZWrite");
        private static readonly int BaseMapPropId = Shader.PropertyToID("_BaseMap");
        private static Texture2D _softContactShadowTex;

        public static Material CreateUrpColorMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");
            Material mat = new Material(shader);
            if (mat.HasProperty(BaseColorPropId)) mat.SetColor(BaseColorPropId, color);
            else mat.color = color;
            return mat;
        }

        public static Material CreateEnemyToonMaterial(Color baseColor, float rimStrength = 0.35f, float specStrength = 0.25f)
        {
            ContextIsles.Runtime.Core.StylizedVisualLibrarySO lib = ContextIsles.Runtime.Core.StylizedVisualLibrarySO.Active;
            Shader shader = (lib != null && lib.EnemyToonShader != null)
                ? lib.EnemyToonShader
                : Shader.Find("ContextIsles/StylizedEnemyToon");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Standard");
            }

            Material mat = new Material(shader);
            if (mat.HasProperty(BaseColorPropId)) mat.SetColor(BaseColorPropId, baseColor);
            else mat.color = baseColor;

            if (mat.HasProperty(RimStrengthPropId)) mat.SetFloat(RimStrengthPropId, rimStrength);
            if (mat.HasProperty(SpecStrengthPropId)) mat.SetFloat(SpecStrengthPropId, specStrength);
            if (mat.HasProperty(FlashAmountPropId)) mat.SetFloat(FlashAmountPropId, 0f);
            if (mat.HasProperty(CrackAmountPropId)) mat.SetFloat(CrackAmountPropId, 0f);

            bool translucent = baseColor.a < 0.98f;
            if (mat.HasProperty(SrcBlendPropId))
            {
                if (translucent)
                {
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.SetFloat(SrcBlendPropId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetFloat(DstBlendPropId, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat(ZWritePropId, 1f);
                    if (mat.HasProperty(JellyRimBoostPropId)) mat.SetFloat(JellyRimBoostPropId, 0.65f);
                    // Queue 2450 renders over opaque inner cores (2000) while remaining <= 2500 for URP shadow casting.
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
                else
                {
                    mat.SetOverrideTag("RenderType", "Opaque");
                    mat.SetFloat(SrcBlendPropId, (float)UnityEngine.Rendering.BlendMode.One);
                    mat.SetFloat(DstBlendPropId, (float)UnityEngine.Rendering.BlendMode.Zero);
                    mat.SetFloat(ZWritePropId, 1f);
                    if (mat.HasProperty(JellyRimBoostPropId)) mat.SetFloat(JellyRimBoostPropId, 0f);
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
                }
            }

            return mat;
        }

        public static GameObject CreateContactShadowBlob(
            Transform parent,
            float radius,
            float opacity,
            out Material ownedMaterial,
            float yOffset = 0.025f)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "ContactShadow";
            DestroyCollider(quad);
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = new Vector3(0f, yOffset, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            float diameter = Mathf.Max(0.4f, radius * 2f);
            quad.transform.localScale = new Vector3(diameter, diameter, 1f);

            ownedMaterial = CreateUrpTransparentMaterial(new Color(0.08f, 0.11f, 0.20f, Mathf.Clamp01(opacity)));
            Texture2D radialTex = GetSoftContactShadowTexture();
            if (ownedMaterial.HasProperty(BaseMapPropId)) ownedMaterial.SetTexture(BaseMapPropId, radialTex);
            ownedMaterial.mainTexture = radialTex;
            // Render below danger telegraph rings (3000) so ground contact shadows never obscure attack warnings.
            ownedMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 50;

            Renderer r = quad.GetComponent<Renderer>();
            r.sharedMaterial = ownedMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return quad;
        }

        private static Texture2D GetSoftContactShadowTexture()
        {
            if (_softContactShadowTex != null) return _softContactShadowTex;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false)
            {
                name = "ContextIsles_SoftContactShadow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny) / 0.94f;
                    float fade = 1f - Mathf.SmoothStep(0.14f, 1.0f, Mathf.Clamp01(dist));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, fade * fade);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _softContactShadowTex = tex;
            return _softContactShadowTex;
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

        public static Material CreateSkillVfxMaterial(Color color, float mode, float alphaScale = 1f)
        {
            ContextIsles.Runtime.Core.StylizedVisualLibrarySO lib = ContextIsles.Runtime.Core.StylizedVisualLibrarySO.Active;
            Shader shader = (lib != null && lib.SkillVfxShader != null)
                ? lib.SkillVfxShader
                : Shader.Find("ContextIsles/StylizedSkillVfx");
            if (shader == null) return CreateUrpTransparentMaterial(color);

            Material mat = new Material(shader);
            if (mat.HasProperty(BaseColorPropId)) mat.SetColor(BaseColorPropId, color);
            else mat.color = color;
            if (mat.HasProperty(ModePropId)) mat.SetFloat(ModePropId, mode);
            if (mat.HasProperty(AgePropId)) mat.SetFloat(AgePropId, 0f);
            if (mat.HasProperty(AlphaScalePropId)) mat.SetFloat(AlphaScalePropId, Mathf.Clamp(alphaScale, 0f, 2f));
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
            Material mat = CreateSkillVfxMaterial(color, mode: 2f, alphaScale: Mathf.Clamp01(color.a));
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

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
                    mat.SetFloat(AlphaScalePropId, 1.05f * Mathf.Clamp01(color.a));
                }
                else
                {
                    mat = CreateUrpTransparentMaterial(color);
                }

                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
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
            Material fbMat = color.a < 0.98f ? CreateUrpTransparentMaterial(color) : CreateUrpColorMaterial(color);
            r.sharedMaterial = fbMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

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
        private bool _hasAgeProp;

        public void Init(Material ownedMat, Vector3 startScale, Vector3 endScale, float duration)
        {
            _ownedMat = ownedMat;
            _startScale = startScale;
            _endScale = endScale;
            _duration = Mathf.Max(0.05f, duration);
            _elapsed = 0f;
            transform.localScale = _startScale;
            _hasAgeProp = _ownedMat != null && _ownedMat.HasProperty(CombatVfxPrimitives.AgePropId);
            if (_hasAgeProp) _ownedMat.SetFloat(CombatVfxPrimitives.AgePropId, 0f);
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            transform.localScale = Vector3.Lerp(_startScale, _endScale, t);
            if (_hasAgeProp && _ownedMat != null) _ownedMat.SetFloat(CombatVfxPrimitives.AgePropId, t);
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
            coreGo.transform.localScale = Vector3.one * 0.45f;
            _core = coreGo.transform;
            _coreMat = CombatVfxPrimitives.CreateSkillVfxMaterial(WaterBlue, mode: 0f);
            Renderer coreRenderer = coreGo.GetComponent<Renderer>();
            coreRenderer.sharedMaterial = _coreMat;
            coreRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            coreRenderer.receiveShadows = false;

            GameObject ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ringGo.name = "TimingRing";
            CombatVfxPrimitives.DestroyCollider(ringGo);
            ringGo.transform.SetParent(transform, false);
            ringGo.transform.localPosition = new Vector3(0f, -0.75f, 0f);
            ringGo.transform.localScale = new Vector3(2.8f, 0.03f, 2.8f);
            _ring = ringGo.transform;
            _ringMat = CombatVfxPrimitives.CreateSkillVfxMaterial(WaterBlue, mode: 1f);
            Renderer ringRenderer = ringGo.GetComponent<Renderer>();
            ringRenderer.sharedMaterial = _ringMat;
            ringRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ringRenderer.receiveShadows = false;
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
            if (mat.HasProperty(CombatVfxPrimitives.BaseColorPropId)) mat.SetColor(CombatVfxPrimitives.BaseColorPropId, color);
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
