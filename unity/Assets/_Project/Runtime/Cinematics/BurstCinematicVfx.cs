using System.Collections.Generic;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Cinematics
{
    /// <summary>
    /// M3.9 Stylized anime Ultimate Q VFX (MIT sculpted meshes + URP 17 HDR shaders + ParticleSystems):
    /// - DeepSeek Q: Sculpted bioluminescent Abyssal Whale mesh with constellation-vein shader & stardust particle trail.
    /// - Claude Q: Sculpted razor-tapered crescent SlashArc meshes with additive HDR slash shader & golden diamond sparks.
    /// Gracefully falls back to primitives when StylizedVisualLibrarySO is absent in unit-only scenes.
    /// </summary>
    public static class BurstCinematicVfx
    {
        public static GameObject SpawnAbyssalWhaleUlt(Vector3 casterPos, Vector3 targetPos, float duration)
        {
            var root = new GameObject("UltVFX_AbyssalWhale");
            var driver = root.AddComponent<AbyssalWhaleUltRunner>();
            driver.Initialize(casterPos, targetPos, duration);
            return root;
        }

        public static GameObject SpawnRefactorStormUlt(Vector3 casterPos, Vector3 targetPos, float duration)
        {
            var root = new GameObject("UltVFX_RefactorStorm");
            var driver = root.AddComponent<RefactorStormUltRunner>();
            driver.Initialize(casterPos, targetPos, duration);
            return root;
        }

        private static GameObject CreateMeshPart(Transform parent, Mesh mesh, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private static GameObject CreatePrimitivePart(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            CombatVfxPrimitives.DestroyCollider(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private static ParticleSystem AttachSparkleParticles(Transform parent, Color colorA, Color colorB, float radius, float rate, float speed, Material sharedMat)
        {
            var go = new GameObject("UltSparkleParticles");
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.useUnscaledTime = true;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.68f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            if (sharedMat != null) psr.sharedMaterial = sharedMat;
            return ps;
        }

        private sealed class AbyssalWhaleUltRunner : MonoBehaviour
        {
            private Transform _whalePivot;
            private Vector3 _startPos;
            private Vector3 _apexPos;
            private Vector3 _crashPos;
            private float _elapsed;
            private float _duration;
            private bool _crashRingSpawned;
            private readonly List<Material> _mats = new List<Material>(4);
            private Texture2D _particleTex;

            public void Initialize(Vector3 casterPos, Vector3 targetPos, float duration)
            {
                _duration = Mathf.Max(0.4f, duration);
                Vector3 dir = targetPos - casterPos;
                dir.y = 0f;
                Vector3 forward = dir.sqrMagnitude > 0.05f ? dir.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

                // Graceful broadside arc keeping the ENTIRE sculpted whale (snout to crescent tail fluke)
                // cleanly inside the upper-right/center aurora sky behind DeepSeek's hero portrait.
                _startPos = casterPos - right * 4.4f - forward * 1.9f + Vector3.up * 1.55f;
                _apexPos = casterPos - right * 2.15f - forward * 1.15f + Vector3.up * 3.05f;
                _crashPos = targetPos + Vector3.up * 0.6f;

                StylizedVisualLibrarySO lib = StylizedVisualLibrarySO.Active;
                Mesh whaleMesh = lib != null ? lib.AbyssalWhaleMesh : null;
                Material whaleMat = CreateWhaleMat(lib);
                Material sparkleMat = CreateSoftGlowParticleMat(new Color(0.65f, 0.96f, 1.0f, 0.95f), out _particleTex);
                _mats.Add(whaleMat);
                _mats.Add(sparkleMat);

                var pivot = new GameObject("WhaleBody");
                pivot.transform.SetParent(transform, false);
                _whalePivot = pivot.transform;
                _whalePivot.position = _startPos;

                if (whaleMesh != null)
                {
                    GameObject body = CreateMeshPart(_whalePivot, whaleMesh, "SculptedAbyssalWhale", Vector3.zero, Vector3.one * 0.56f, whaleMat);
                    body.transform.localRotation = Quaternion.Euler(0f, 0f, -8f);
                }
                else
                {
                    CreatePrimitivePart(_whalePivot, PrimitiveType.Sphere, "WhaleFallback", Vector3.zero, new Vector3(1.6f, 1.2f, 4.4f), whaleMat);
                }

                AttachSparkleParticles(
                    _whalePivot,
                    new Color(0.32f, 0.88f, 1.0f, 0.95f),
                    new Color(0.85f, 0.98f, 1.0f, 0.95f),
                    radius: 1.25f,
                    rate: 72f,
                    speed: 2.2f,
                    sharedMat: sparkleMat);

                CombatVfxPrimitives.SpawnExpandingRing(casterPos + Vector3.up * 0.25f, new Color(0.22f, 0.84f, 1.0f, 1f), 0.6f, 6.5f, 0.42f);
            }

            private void Update()
            {
                _elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_elapsed / _duration);

                float inv = 1f - u;
                Vector3 pos = inv * inv * _startPos + 2f * inv * u * _apexPos + u * u * _crashPos;
                Vector3 tangent = 2f * inv * (_apexPos - _startPos) + 2f * u * (_crashPos - _apexPos);
                if (_whalePivot != null)
                {
                    _whalePivot.position = pos;
                    if (tangent.sqrMagnitude > 0.01f)
                    {
                        _whalePivot.rotation = Quaternion.LookRotation(tangent.normalized, Vector3.up);
                    }

                    float scalePulse = Mathf.Sin(u * Mathf.PI) * 0.30f + 0.82f;
                    _whalePivot.localScale = Vector3.one * scalePulse;
                }

                if (!_crashRingSpawned && u >= 0.78f)
                {
                    _crashRingSpawned = true;
                    CombatVfxPrimitives.SpawnExpandingRing(_crashPos, new Color(0.24f, 0.88f, 1.0f, 1f), 1.0f, 13.5f, 0.42f);
                    CombatVfxPrimitives.SpawnExpandingRing(_crashPos + Vector3.up * 0.3f, new Color(0.65f, 0.96f, 1f, 1f), 0.8f, 9.5f, 0.35f);
                }

                if (_elapsed >= _duration) Destroy(gameObject);
            }

            private void OnDestroy()
            {
                for (int i = 0; i < _mats.Count; i++) if (_mats[i] != null) Destroy(_mats[i]);
                if (_particleTex != null) Destroy(_particleTex);
            }
        }

        private sealed class RefactorStormUltRunner : MonoBehaviour
        {
            private Vector3 _center;
            private Quaternion _baseRot;
            private float _elapsed;
            private float _duration;
            private int _slashesSpawned;
            private Transform _gridHalo;
            private Mesh _slashMesh;
            private Material _slashMat;
            private Texture2D _particleTex;
            private readonly List<Transform> _spawnedArcs = new List<Transform>(6);
            private readonly List<Material> _mats = new List<Material>(4);

            private static readonly float[] SlashTimes = { 0.04f, 0.14f, 0.25f, 0.40f, 0.56f };
            private static readonly Vector3[] SlashEulers =
            {
                new Vector3(16f, -22f, -32f),
                new Vector3(-18f, 34f, 36f),
                new Vector3(24f, -48f, -18f),
                new Vector3(-12f, 58f, 26f),
                new Vector3(6f, 8f, -6f)
            };

            public void Initialize(Vector3 casterPos, Vector3 targetPos, float duration)
            {
                _duration = Mathf.Max(0.4f, duration);
                Vector3 dir = targetPos - casterPos;
                dir.y = 0f;
                Vector3 fwd = dir.sqrMagnitude > 0.05f ? dir.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

                // Backdrop anchor behind Claude's left shoulder for dramatic crisscrossing crescent arcs.
                _center = casterPos - right * 2.2f - fwd * 0.9f + Vector3.up * 1.65f;
                _baseRot = Quaternion.LookRotation(fwd, Vector3.up);

                StylizedVisualLibrarySO lib = StylizedVisualLibrarySO.Active;
                _slashMesh = lib != null ? lib.SlashArcMesh : null;
                Material haloMat = CreateHdrHoloMat(new Color(1.95f, 1.25f, 0.24f, 0.62f));
                _slashMat = CreateSlashMat(lib, new Color(2.85f, 2.38f, 1.15f, 1f), new Color(2.15f, 0.90f, 0.16f, 0.92f));
                Material sparkMat = CreateSoftGlowParticleMat(new Color(1.0f, 0.88f, 0.42f, 0.98f), out _particleTex);
                _mats.Add(haloMat);
                _mats.Add(_slashMat);
                _mats.Add(sparkMat);

                Mesh ringMesh = lib != null ? lib.BossRingMesh : null;
                GameObject halo = ringMesh != null
                    ? CreateMeshPart(transform, ringMesh, "RefactorGridRing", targetPos + Vector3.up * 0.30f, new Vector3(2.8f, 0.8f, 2.8f), haloMat)
                    : CreatePrimitivePart(transform, PrimitiveType.Cylinder, "RefactorGridRing", targetPos + Vector3.up * 0.25f, new Vector3(7.6f, 0.04f, 7.6f), haloMat);
                _gridHalo = halo.transform;

                var sparkAnchor = new GameObject("SlashSparkAnchor");
                sparkAnchor.transform.SetParent(transform, false);
                sparkAnchor.transform.position = _center;
                AttachSparkleParticles(
                    sparkAnchor.transform,
                    new Color(1.0f, 0.92f, 0.45f, 1f),
                    new Color(1.0f, 0.56f, 0.14f, 0.95f),
                    radius: 2.0f,
                    rate: 88f,
                    speed: 3.6f,
                    sharedMat: sparkMat);

                CombatVfxPrimitives.SpawnExpandingRing(casterPos + Vector3.up * 0.35f, new Color(1.0f, 0.72f, 0.20f, 1f), 0.7f, 6.5f, 0.38f);
            }

            private void Update()
            {
                float dt = Time.unscaledDeltaTime;
                _elapsed += dt;
                if (_gridHalo != null) _gridHalo.Rotate(0f, 140f * dt, 0f, Space.Self);

                for (int i = 0; i < _spawnedArcs.Count; i++)
                {
                    if (_spawnedArcs[i] != null)
                    {
                        _spawnedArcs[i].Rotate(0f, (i % 2 == 0 ? 115f : -115f) * dt, 0f, Space.Self);
                    }
                }

                while (_slashesSpawned < SlashTimes.Length && _elapsed >= SlashTimes[_slashesSpawned] * _duration)
                {
                    int idx = _slashesSpawned++;
                    Quaternion rot = _baseRot * Quaternion.Euler(SlashEulers[idx]);
                    float scale = idx == SlashTimes.Length - 1 ? 1.48f : 1.08f + (idx % 2) * 0.16f;
                    Vector3 pos = _center + Vector3.up * ((idx - 2) * 0.28f);
                    GameObject blade = _slashMesh != null
                        ? CreateMeshPart(transform, _slashMesh, $"RefactorSlashArc_{idx}", pos, Vector3.one * scale, _slashMat)
                        : CreatePrimitivePart(transform, PrimitiveType.Cube, $"RefactorSlashArc_{idx}", pos, new Vector3(5.8f, 0.06f, 0.34f), _slashMat);
                    blade.transform.rotation = rot;
                    _spawnedArcs.Add(blade.transform);

                    if (idx == SlashTimes.Length - 1)
                    {
                        CombatVfxPrimitives.SpawnExpandingRing(_center - Vector3.up * 1.1f, new Color(1.0f, 0.80f, 0.26f, 1f), 0.9f, 11.5f, 0.40f);
                    }
                }

                if (_elapsed >= _duration) Destroy(gameObject);
            }

            private void OnDestroy()
            {
                for (int i = 0; i < _mats.Count; i++) if (_mats[i] != null) Destroy(_mats[i]);
                if (_particleTex != null) Destroy(_particleTex);
            }
        }

        private static Material CreateSoftGlowParticleMat(Color tint, out Texture2D tex)
        {
            const int size = 32;
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.1f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material m = CombatVfxPrimitives.CreateUrpTransparentMaterial(tint);
            if (s != null) m.shader = s;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            else m.mainTexture = tex;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);
            return m;
        }

        private static Material CreateWhaleMat(StylizedVisualLibrarySO lib)
        {
            Shader s = (lib != null ? lib.AbyssalWhaleShader : null) ?? Shader.Find("ContextIsles/AbyssalWhaleVfx");
            if (s != null)
            {
                var m = new Material(s);
                m.SetColor("_BodyColor", new Color(0.10f, 0.46f, 1.18f, 0.88f));
                m.SetColor("_RimColor", new Color(0.55f, 1.92f, 2.65f, 1.0f));
                m.SetColor("_VeinColor", new Color(0.82f, 2.25f, 2.80f, 1.0f));
                m.SetFloat("_FlowSpeed", 2.8f);
                return m;
            }

            return CreateHdrHoloMat(new Color(0.18f, 0.82f, 1.65f, 0.86f));
        }

        internal static Material CreateSlashMat(StylizedVisualLibrarySO lib, Color coreColor, Color trailColor)
        {
            Shader s = (lib != null ? lib.AnimeSlashShader : null) ?? Shader.Find("ContextIsles/AnimeSlashVfx");
            if (s != null)
            {
                var m = new Material(s);
                m.SetColor("_CoreColor", coreColor);
                m.SetColor("_TrailColor", trailColor);
                m.SetFloat("_SweepSpeed", 6.2f);
                m.SetFloat("_AlphaScale", 1.15f);
                return m;
            }

            return CreateHdrHoloMat(trailColor);
        }

        private static Material CreateHdrHoloMat(Color color)
        {
            Shader holo = Shader.Find("ContextIsles/HologramRunes");
            if (holo != null)
            {
                Material m = new Material(holo);
                m.SetColor("_BaseColor", color);
                m.SetColor("_RimColor", color * 1.45f);
                m.SetFloat("_ScanDensity", 4.5f);
                m.SetFloat("_ScrollSpeed", 3.2f);
                return m;
            }

            return CombatVfxPrimitives.CreateUrpTransparentMaterial(color);
        }
    }
}
