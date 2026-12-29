using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Attaches character-authentic visible weapon visuals and cast origin sockets directly to hand bones
    /// (zero finger-bone dependency, compatible with Claude V3's 22-bone Humanoid rig and public fallbacks).
    /// Also drives Claude's dynamic blade-tip ribbon trail and DeepSeek's palm gather orb.
    /// </summary>
    [RequireComponent(typeof(CharacterAvatarSpawner))]
    public sealed class CharacterWeaponRig : MonoBehaviour
    {
        // Local grip alignment inside Mixamo RightHand space (calibrated visually on Claude V3; imported blade extends along -Z, procedural fallback along +Z).
        private static readonly Vector3 RapierHandLocalPos = new Vector3(-0.02f, 0.08f, 0.02f);
        private static readonly Vector3 RapierHandLocalEuler = new Vector3(0f, 90f, 0f);

        private CharacterAvatarSpawner _spawner;
        private GameObject _activeVisual;
        private bool _isClaude;

        private Transform _rightHand;
        private Transform _leftHand;
        private GameObject _rapierRoot;
        private Renderer _bladeRenderer;
        private Transform _bladeBase;
        private Transform _bladeTip;
        private WeaponBladeTrail _bladeTrail;
        private Material _hiltMat;
        private Material _bladeMat;
        private float _bladeGlowRemaining;
        private float _bladeGlowDuration;

        private GameObject _gatherOrb;
        private Transform _gatherOrbRing;
        private Material _gatherMat;
        private float _gatherRemaining;
        private float _gatherDuration;

        public GameObject ActiveWeaponRoot => _rapierRoot;
        public Renderer ActiveBladeRenderer => _bladeRenderer;
        public Transform BladeBase => _bladeBase;
        public Transform BladeTip => _bladeTip;
        public WeaponBladeTrail BladeTrail => _bladeTrail;

        private void Awake()
        {
            _spawner = GetComponent<CharacterAvatarSpawner>();
        }

        private void OnEnable()
        {
            if (_spawner != null) _spawner.VisualSpawned += HandleVisualSpawned;
        }

        private void Start()
        {
            if (_spawner != null && _spawner.SpawnedInstance != null && _activeVisual == null)
            {
                BindVisual(_spawner.SpawnedInstance);
            }
        }

        private void OnDisable()
        {
            if (_spawner != null) _spawner.VisualSpawned -= HandleVisualSpawned;
            CancelActiveEffects();
        }

        private void OnDestroy()
        {
            ClearWeaponObjects();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_bladeGlowRemaining > 0f && _bladeMat != null)
            {
                _bladeGlowRemaining = Mathf.Max(0f, _bladeGlowRemaining - dt);
                float t = _bladeGlowDuration > 0.01f ? (_bladeGlowRemaining / _bladeGlowDuration) : 0f;
                if (_bladeMat.HasProperty("_EmissionColor"))
                {
                    _bladeMat.SetColor("_EmissionColor", Color.Lerp(new Color(0.55f, 0.28f, 0.06f), new Color(2.6f, 1.85f, 0.55f), t));
                }
            }

            if (_gatherRemaining > 0f && _gatherOrb != null)
            {
                _gatherRemaining = Mathf.Max(0f, _gatherRemaining - dt);
                float prog = _gatherDuration > 0.01f ? 1f - (_gatherRemaining / _gatherDuration) : 1f;
                float coreScale = Mathf.Lerp(0.10f, 0.30f, prog);
                _gatherOrb.transform.localScale = Vector3.one * coreScale;
                if (_gatherOrbRing != null)
                {
                    float ringScale = Mathf.Lerp(2.4f, 0.9f, prog);
                    _gatherOrbRing.localScale = new Vector3(ringScale, 0.08f, ringScale);
                    _gatherOrbRing.Rotate(Vector3.up, 260f * dt, Space.Self);
                }

                if (_gatherRemaining <= 0f)
                {
                    DestroySafe(_gatherOrb);
                    _gatherOrb = null;
                    _gatherOrbRing = null;
                }
            }
        }

        public Vector3 GetWeaponOriginWorld(bool isClaude, int comboStep)
        {
            if (isClaude)
            {
                if (_bladeTip != null) return _bladeTip.position;
                if (_rightHand != null) return _rightHand.position + transform.forward * 0.45f;
                return transform.position + transform.forward * 0.85f + Vector3.up * 1.15f;
            }

            Transform hand = comboStep == 2 && _leftHand != null ? _leftHand : _rightHand;
            if (comboStep == 3 && _leftHand != null && _rightHand != null)
            {
                return (_leftHand.position + _rightHand.position) * 0.5f + transform.forward * 0.22f;
            }

            if (hand != null) return hand.position + transform.forward * 0.16f;
            return transform.position + transform.forward * 0.55f + Vector3.up * 1.25f;
        }

        public Vector3 GetBladeTipWorld()
            => _bladeTip != null ? _bladeTip.position : GetWeaponOriginWorld(true, 1);

        public void BeginMeleeSwingTrail(int comboStep, float duration, bool isGolden = false, bool isWhiff = false)
        {
            if (!_isClaude || _bladeTrail == null) return;

            Color core = isGolden
                ? new Color(2.4f, 1.95f, 0.55f, 1f)
                : (isWhiff ? new Color(0.85f, 0.86f, 0.90f, 0.45f) : new Color(1.95f, 1.42f, 0.48f, 1f));
            Color trail = isGolden
                ? new Color(2.0f, 1.25f, 0.14f, 0.82f)
                : (isWhiff ? new Color(0.75f, 0.78f, 0.84f, 0.25f) : new Color(1.68f, 0.70f, 0.12f, 0.76f));

            float alpha = isWhiff ? 0.22f : (comboStep == 3 ? 0.82f : 0.66f);
            float widthBoost = comboStep == 3 ? 1.18f : (comboStep == 2 ? 1.08f : 1.0f);
            _bladeTrail.BeginTrail(duration, core, trail, alpha, widthBoost, startDelay: 0.045f);

            _bladeGlowDuration = Mathf.Max(0.10f, duration);
            _bladeGlowRemaining = _bladeGlowDuration;
        }

        public void PlayCastGather(int comboStep, float windupSeconds)
        {
            if (_isClaude) return;
            if (_gatherOrb != null)
            {
                DestroySafe(_gatherOrb);
                _gatherOrb = null;
                _gatherOrbRing = null;
            }

            Transform anchor = comboStep == 2 && _leftHand != null ? _leftHand : _rightHand;
            if (anchor == null) anchor = transform;

            _gatherOrb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _gatherOrb.name = "CastGatherOrb";
            StripCollider(_gatherOrb);
            _gatherOrb.transform.SetParent(anchor, false);
            _gatherOrb.transform.localPosition = anchor == transform ? new Vector3(0.24f, 1.22f, 0.45f) : Vector3.zero;
            _gatherOrb.transform.localScale = Vector3.one * 0.12f;

            if (_gatherMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                _gatherMat = new Material(sh);
                Color c = new Color(0.45f, 0.92f, 1.0f, 1f);
                if (_gatherMat.HasProperty("_BaseColor")) _gatherMat.SetColor("_BaseColor", c);
                else _gatherMat.color = c;
            }

            _gatherOrb.GetComponent<Renderer>().sharedMaterial = _gatherMat;

            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "CastGatherRing";
            StripCollider(ring);
            ring.transform.SetParent(_gatherOrb.transform, false);
            ring.transform.localScale = new Vector3(2.2f, 0.08f, 2.2f);
            ring.GetComponent<Renderer>().sharedMaterial = _gatherMat;
            _gatherOrbRing = ring.transform;

            _gatherDuration = Mathf.Max(0.06f, windupSeconds);
            _gatherRemaining = _gatherDuration;
        }

        public void ClearTrail()
        {
            if (_bladeTrail != null) _bladeTrail.StopImmediate();
        }

        public void CancelActiveEffects()
        {
            ClearTrail();
            _bladeGlowRemaining = 0f;
            if (_gatherOrb != null)
            {
                DestroySafe(_gatherOrb);
                _gatherOrb = null;
                _gatherOrbRing = null;
            }

            _gatherRemaining = 0f;
        }

        private void HandleVisualSpawned(GameObject visual, RuntimeAnimatorController _) => BindVisual(visual);

        private void BindVisual(GameObject visual)
        {
            ClearWeaponObjects();
            _activeVisual = visual;
            if (visual == null) return;

            _isClaude = _spawner != null && _spawner.CharacterData != null
                && string.Equals(_spawner.CharacterData.CharacterId, CharacterIds.Claude, StringComparison.Ordinal);

            Animator anim = visual.GetComponentInChildren<Animator>(true);
            if (anim != null && anim.isHuman)
            {
                _rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand) ?? anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand) ?? anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            }
            else
            {
                _rightHand = null;
                _leftHand = null;
            }

            if (_isClaude)
            {
                AttachClaudeRapier(visual);
            }
        }

        private void AttachClaudeRapier(GameObject visual)
        {
            Transform parent = _rightHand != null ? _rightHand : visual.transform;
            _rapierRoot = new GameObject("ClaudeRefactorRapier");
            _rapierRoot.transform.SetParent(parent, false);
            if (_rightHand != null)
            {
                // Keep weapon invariant to any non-uniform character import scale.
                _rapierRoot.transform.localPosition = RapierHandLocalPos;
                _rapierRoot.transform.localRotation = Quaternion.Euler(RapierHandLocalEuler);
                float invScale = Mathf.Abs(parent.lossyScale.x) > 0.01f ? 1f / parent.lossyScale.x : 1f;
                _rapierRoot.transform.localScale = Vector3.one * Mathf.Clamp(invScale, 0.25f, 4.0f);
            }
            else
            {
                _rapierRoot.transform.localPosition = new Vector3(0.28f, 0.92f, 0.18f);
                _rapierRoot.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            }

            _hiltMat = CreateUrpLitMat(new Color(0.95f, 0.74f, 0.28f, 1f), metallic: 0.75f, smoothness: 0.72f, emission: Color.black);
            _bladeMat = CreateUrpLitMat(new Color(1.0f, 0.88f, 0.56f, 1f), metallic: 0.35f, smoothness: 0.90f, emission: new Color(0.55f, 0.28f, 0.06f));

            StylizedVisualLibrarySO lib = StylizedVisualLibrarySO.Active;
            Mesh hiltMesh = lib != null ? lib.ClaudeRapierHiltMesh : null;
            Mesh bladeMesh = lib != null ? lib.ClaudeRapierBladeMesh : null;

            if (hiltMesh != null)
            {
                CreateMeshChild(_rapierRoot.transform, "RapierHilt", hiltMesh, _hiltMat);
            }
            else
            {
                GameObject fbHilt = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                fbHilt.name = "RapierHiltFallback";
                StripCollider(fbHilt);
                fbHilt.transform.SetParent(_rapierRoot.transform, false);
                fbHilt.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                fbHilt.transform.localScale = new Vector3(0.06f, 0.11f, 0.06f);
                fbHilt.GetComponent<Renderer>().sharedMaterial = _hiltMat;
            }

            Vector3 bladeBaseLocal;
            Vector3 bladeTipLocal;
            if (bladeMesh != null)
            {
                _bladeRenderer = CreateMeshChild(_rapierRoot.transform, "RapierBlade", bladeMesh, _bladeMat);
                // Derive sockets directly from the imported mesh bounds (Claude_Rapier_Blade.fbx spans Z = -1.120..-0.080)
                // without flipping _rapierRoot so grip, visual size, and warm gold look remain unchanged.
                Bounds b = bladeMesh.bounds;
                bool extendsNegativeZ = Mathf.Abs(b.min.z) > Mathf.Abs(b.max.z);
                float baseZ = extendsNegativeZ ? b.max.z : b.min.z;
                float tipZ = extendsNegativeZ ? b.min.z : b.max.z;
                bladeBaseLocal = new Vector3(b.center.x, b.center.y, baseZ);
                bladeTipLocal = new Vector3(b.center.x, b.center.y, tipZ);
            }
            else
            {
                // Procedural fallback blade spans +Z from +0.10m to +1.12m (length 1.02m, center +0.61m).
                GameObject fbBlade = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fbBlade.name = "RapierBladeFallback";
                StripCollider(fbBlade);
                fbBlade.transform.SetParent(_rapierRoot.transform, false);
                fbBlade.transform.localPosition = new Vector3(0f, 0f, 0.61f);
                fbBlade.transform.localScale = new Vector3(0.025f, 0.045f, 1.02f);
                _bladeRenderer = fbBlade.GetComponent<Renderer>();
                _bladeRenderer.sharedMaterial = _bladeMat;

                bladeBaseLocal = new Vector3(0f, 0f, 0.10f);
                bladeTipLocal = new Vector3(0f, 0f, 1.12f);
            }

            _bladeBase = new GameObject("BladeBase").transform;
            _bladeBase.SetParent(_rapierRoot.transform, false);
            _bladeBase.localPosition = bladeBaseLocal;

            _bladeTip = new GameObject("BladeTip").transform;
            _bladeTip.SetParent(_rapierRoot.transform, false);
            _bladeTip.localPosition = bladeTipLocal;

            _bladeTrail = _rapierRoot.AddComponent<WeaponBladeTrail>();
            _bladeTrail.Initialize(_bladeBase, _bladeTip, transform);
        }

        private void ClearWeaponObjects()
        {
            CancelActiveEffects();
            if (_rapierRoot != null) DestroySafe(_rapierRoot);
            if (_hiltMat != null) DestroySafe(_hiltMat);
            if (_bladeMat != null) DestroySafe(_bladeMat);
            if (_gatherMat != null) DestroySafe(_gatherMat);
            _rapierRoot = null;
            _bladeRenderer = null;
            _bladeBase = null;
            _bladeTip = null;
            _bladeTrail = null;
            _hiltMat = null;
            _bladeMat = null;
            _gatherMat = null;
            _rightHand = null;
            _leftHand = null;
        }

        private static MeshRenderer CreateMeshChild(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return mr;
        }

        private static Material CreateUrpLitMat(Color baseColor, float metallic, float smoothness, Color emission)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = new Material(sh);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            else mat.color = baseColor;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.maxColorComponent > 0.01f && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission);
            }

            return mat;
        }

        private static void StripCollider(GameObject go)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                c.enabled = false;
                DestroySafe(c);
            }
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
