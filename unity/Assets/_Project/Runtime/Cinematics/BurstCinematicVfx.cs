using System.Collections.Generic;
using ContextIsles.Runtime.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Cinematics
{
    /// <summary>
    /// Procedural anime Ultimate Q VFX (zero external asset dependencies, URP 17 HDR Bloom friendly):
    /// - DeepSeek Q: Colossal glowing sapphire Abyssal Whale silhouette breaching skyward and crashing onto the target.
    /// - Claude Q: Radiant golden-orange Refactor Grid ring + 5 staggered giant crisscrossing HDR slash planes.
    /// Runs on unscaled time so ultimates animate gracefully even during dramatic slow-mo.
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

        internal static GameObject CreatePart(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat)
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

            public void Initialize(Vector3 casterPos, Vector3 targetPos, float duration)
            {
                _duration = Mathf.Max(0.4f, duration);
                Vector3 dir = targetPos - casterPos;
                dir.y = 0f;
                Vector3 forward = dir.sqrMagnitude > 0.05f ? dir.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

                // Broadside breach arc rising through the open aurora sky to DeepSeek's left-rear so the
                // side-front 3/4 camera showcases BOTH her face and the full glowing whale silhouette cleanly.
                _startPos = casterPos - right * 4.4f - forward * 1.4f + Vector3.up * 1.4f;
                _apexPos = casterPos - right * 2.8f + forward * 1.2f + Vector3.up * 4.8f;
                _crashPos = targetPos + Vector3.up * 0.5f;

                Material bodyMat = CreateHdrMat(new Color(0.14f, 0.72f, 1.55f, 0.82f), transparent: true);
                Material crestMat = CreateHdrMat(new Color(0.55f, 1.75f, 2.35f, 0.95f), transparent: true);
                _mats.Add(bodyMat);
                _mats.Add(crestMat);

                var pivot = new GameObject("WhaleBody");
                pivot.transform.SetParent(transform, false);
                _whalePivot = pivot.transform;
                _whalePivot.position = _startPos;

                // Sculpted glowing Abyssal Whale silhouette (~6m span).
                CreatePart(_whalePivot, PrimitiveType.Sphere, "Head", new Vector3(0f, 0f, 1.4f), new Vector3(1.8f, 1.4f, 2.8f), bodyMat);
                CreatePart(_whalePivot, PrimitiveType.Sphere, "Torso", new Vector3(0f, -0.05f, -0.4f), new Vector3(1.45f, 1.15f, 2.6f), bodyMat);
                CreatePart(_whalePivot, PrimitiveType.Cube, "CrestLine", new Vector3(0f, 0.62f, 0.8f), new Vector3(0.28f, 0.16f, 3.2f), crestMat);
                CreatePart(_whalePivot, PrimitiveType.Cube, "PectoralFinL", new Vector3(-1.35f, -0.25f, 0.6f), new Vector3(1.8f, 0.14f, 0.85f), crestMat)
                    .transform.localRotation = Quaternion.Euler(0f, 24f, -18f);
                CreatePart(_whalePivot, PrimitiveType.Cube, "PectoralFinR", new Vector3(1.35f, -0.25f, 0.6f), new Vector3(1.8f, 0.14f, 0.85f), crestMat)
                    .transform.localRotation = Quaternion.Euler(0f, -24f, 18f);
                CreatePart(_whalePivot, PrimitiveType.Cube, "TailStalk", new Vector3(0f, 0.12f, -2.1f), new Vector3(0.55f, 0.45f, 1.6f), bodyMat)
                    .transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                CreatePart(_whalePivot, PrimitiveType.Cube, "FlukeL", new Vector3(-0.75f, 0.35f, -3.0f), new Vector3(1.55f, 0.14f, 0.85f), crestMat)
                    .transform.localRotation = Quaternion.Euler(12f, -26f, 10f);
                CreatePart(_whalePivot, PrimitiveType.Cube, "FlukeR", new Vector3(0.75f, 0.35f, -3.0f), new Vector3(1.55f, 0.14f, 0.85f), crestMat)
                    .transform.localRotation = Quaternion.Euler(12f, 26f, -10f);

                CombatVfxPrimitives.SpawnExpandingRing(casterPos + Vector3.up * 0.25f, new Color(0.22f, 0.84f, 1.0f, 1f), 0.6f, 6.5f, 0.42f);
            }

            private void Update()
            {
                _elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(_elapsed / _duration);

                // Quadratic Bezier breach arc: rises behind DeepSeek then dives smoothly onto target!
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

                    float scalePulse = Mathf.Sin(u * Mathf.PI) * 0.45f + 0.72f;
                    _whalePivot.localScale = Vector3.one * scalePulse;
                }

                if (!_crashRingSpawned && u >= 0.78f)
                {
                    _crashRingSpawned = true;
                    CombatVfxPrimitives.SpawnExpandingRing(_crashPos, new Color(0.24f, 0.88f, 1.0f, 1f), 1.0f, 13.5f, 0.42f);
                    CombatVfxPrimitives.SpawnExpandingRing(_crashPos + Vector3.up * 0.3f, new Color(0.65f, 0.96f, 1.0f, 1f), 0.8f, 9.5f, 0.35f);
                }

                if (_elapsed >= _duration) Destroy(gameObject);
            }

            private void OnDestroy()
            {
                for (int i = 0; i < _mats.Count; i++) if (_mats[i] != null) Destroy(_mats[i]);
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
            private Material _slashRibbonMat;
            private readonly List<Material> _mats = new List<Material>(3);

            private static readonly float[] SlashTimes = { 0.06f, 0.16f, 0.28f, 0.44f, 0.62f };
            private static readonly Vector3[] SlashEulers =
            {
                new Vector3(18f, 12f, -34f),
                new Vector3(-16f, 48f, 36f),
                new Vector3(26f, -36f, -24f),
                new Vector3(-22f, 92f, 22f),
                new Vector3(2f, 0f, 0f)
            };

            public void Initialize(Vector3 casterPos, Vector3 targetPos, float duration)
            {
                _duration = Mathf.Max(0.4f, duration);
                Vector3 dir = targetPos - casterPos;
                dir.y = 0f;
                Vector3 fwd = dir.sqrMagnitude > 0.05f ? dir.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                // Anchor slashes cleanly in the open backdrop behind Claude's left shoulder so the right-front
                // 3/4 camera frames her face cleanly against radiant crisscrossing golden blades without clipping her!
                _center = casterPos - right * 2.6f - fwd * 0.8f + Vector3.up * 1.75f;
                _baseRot = Quaternion.LookRotation(fwd, Vector3.up);

                Material haloMat = CreateHdrMat(new Color(1.95f, 1.25f, 0.24f, 0.68f), transparent: true);
                _slashRibbonMat = CreateHdrMat(new Color(2.20f, 1.32f, 0.28f, 0.78f), transparent: true);
                _mats.Add(haloMat);
                _mats.Add(_slashRibbonMat);

                GameObject halo = CreatePart(transform, PrimitiveType.Cylinder, "RefactorGridRing", targetPos + Vector3.up * 0.25f, new Vector3(7.6f, 0.04f, 7.6f), haloMat);
                _gridHalo = halo.transform;
                CombatVfxPrimitives.SpawnExpandingRing(casterPos + Vector3.up * 0.35f, new Color(1.0f, 0.72f, 0.20f, 1f), 0.7f, 6.5f, 0.38f);
            }

            private void Update()
            {
                _elapsed += Time.unscaledDeltaTime;
                if (_gridHalo != null) _gridHalo.Rotate(0f, 140f * Time.unscaledDeltaTime, 0f, Space.Self);

                while (_slashesSpawned < SlashTimes.Length && _elapsed >= SlashTimes[_slashesSpawned] * _duration)
                {
                    int idx = _slashesSpawned++;
                    Quaternion rot = _baseRot * Quaternion.Euler(SlashEulers[idx]);
                    float width = idx == SlashTimes.Length - 1 ? 8.6f : 5.8f;
                    GameObject blade = CreatePart(
                        transform,
                        PrimitiveType.Cube,
                        $"RefactorSlashRibbon_{idx}",
                        _center + Vector3.up * ((idx - 2) * 0.36f),
                        new Vector3(width, 0.06f, 0.34f),
                        _slashRibbonMat);
                    blade.transform.rotation = rot;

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
            }
        }

        private static Material CreateHdrMat(Color color, bool transparent)
        {
            Shader holo = Shader.Find("ContextIsles/HologramRunes");
            if (holo != null && transparent)
            {
                Material m = new Material(holo);
                m.SetColor("_BaseColor", color);
                m.SetColor("_RimColor", color * 1.45f);
                m.SetFloat("_ScanDensity", 4.5f);
                m.SetFloat("_ScrollSpeed", 3.2f);
                return m;
            }

            return transparent ? CombatVfxPrimitives.CreateUrpTransparentMaterial(color) : CombatVfxPrimitives.CreateUrpColorMaterial(color);
        }
    }
}
