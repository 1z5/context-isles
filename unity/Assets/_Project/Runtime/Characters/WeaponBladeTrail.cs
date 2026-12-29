using System.Collections.Generic;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Smooth world-space blade-tip ribbon trail rendered with ContextIsles/AnimeSlashVfx.
    /// Detects character-root teleports (>1.5m) to clear stale trails while using spherical
    /// hand-pivot interpolation during fast normal swings so ribbons never break mid-swing.
    /// </summary>
    public sealed class WeaponBladeTrail : MonoBehaviour
    {
        private readonly struct Sample
        {
            public readonly Vector3 BasePos;
            public readonly Vector3 TipPos;
            public readonly Vector3 PivotPos;
            public readonly Vector3 BladeDir;
            public readonly float InnerDist;
            public readonly float TipDist;
            public readonly float BirthTime;

            public Sample(
                Vector3 basePos,
                Vector3 tipPos,
                Vector3 pivotPos,
                Vector3 bladeDir,
                float innerDist,
                float tipDist,
                float birthTime)
            {
                BasePos = basePos;
                TipPos = tipPos;
                PivotPos = pivotPos;
                BladeDir = bladeDir;
                InnerDist = innerDist;
                TipDist = tipDist;
                BirthTime = birthTime;
            }
        }

        private const int MaxSamples = 40;
        private const int SubdivisionsPerSeg = 2;
        private const int MaxOutputVerts = (MaxSamples * SubdivisionsPerSeg + 2) * 2;
        private const float SampleLifetime = 0.14f;
        private const float RootTeleportClearMeters = 1.5f;
        private const float SubSampleStepMeters = 0.16f;
        private const int MaxSubSamplesPerFrame = 6;

        private readonly List<Sample> _samples = new List<Sample>(MaxSamples);
        private Transform _bladeBase;
        private Transform _bladeTip;
        private Transform _characterRoot;
        private GameObject _meshHost;
        private Mesh _mesh;
        private Material _material;
        private MeshRenderer _renderer;

        private Vector3 _lastRootPos;
        private bool _hasLastRootPos;
        private float _emitDelayRemaining;
        private float _emitRemaining;
        private float _widthBoost = 1.0f;
        private float _baseAlphaScale = 0.65f;
        private readonly Vector3[] _verts = new Vector3[MaxOutputVerts];
        private readonly Vector2[] _uvs = new Vector2[MaxOutputVerts];
        private readonly int[] _tris = new int[(MaxOutputVerts / 2) * 6];

        public bool IsEmitting => _emitRemaining > 0f || _emitDelayRemaining > 0f;
        public int ActiveVertexCount => _mesh != null ? _mesh.vertexCount : 0;

        public void Initialize(Transform bladeBase, Transform bladeTip, Transform characterRoot = null)
        {
            _bladeBase = bladeBase;
            _bladeTip = bladeTip;
            _characterRoot = characterRoot != null ? characterRoot : transform.root;
            SyncRootPosition();
            EnsureMeshHost();
        }

        public void BeginTrail(
            float duration,
            Color coreColor,
            Color trailColor,
            float alphaScale = 0.68f,
            float widthBoost = 1.0f,
            float startDelay = 0.045f)
        {
            if (_bladeBase == null || _bladeTip == null) return;
            EnsureMeshHost();

            // Clear stale ribbon from prior combo step or pre-teleport pose so ribbons never bridge across body.
            _samples.Clear();
            SyncRootPosition();
            _emitDelayRemaining = Mathf.Max(0f, startDelay);
            _emitRemaining = Mathf.Max(0.05f, duration);
            _widthBoost = Mathf.Clamp(widthBoost, 0.9f, 1.25f);
            _baseAlphaScale = Mathf.Clamp(alphaScale, 0.1f, 1.0f);

            if (_material != null)
            {
                if (_material.HasProperty("_CoreColor")) _material.SetColor("_CoreColor", coreColor);
                if (_material.HasProperty("_TrailColor")) _material.SetColor("_TrailColor", trailColor);
                if (_material.HasProperty("_AlphaScale")) _material.SetFloat("_AlphaScale", _baseAlphaScale);
                if (_material.HasProperty("_BaseColor"))
                {
                    _material.SetColor("_BaseColor", new Color(trailColor.r, trailColor.g, trailColor.b, Mathf.Clamp01(_baseAlphaScale * 0.6f)));
                }
            }

            if (_emitDelayRemaining <= 0.001f)
            {
                AppendSample(Time.time);
            }
        }

        public void StopImmediate()
        {
            _emitDelayRemaining = 0f;
            _emitRemaining = 0f;
            _samples.Clear();
            SyncRootPosition();
            if (_mesh != null) _mesh.Clear();
            if (_renderer != null) _renderer.enabled = false;
        }

        private void LateUpdate()
        {
            if (_bladeBase == null || _bladeTip == null || _mesh == null) return;

            if (_characterRoot != null)
            {
                Vector3 currentRoot = _characterRoot.position;
                if (_hasLastRootPos && Vector3.Distance(_lastRootPos, currentRoot) > RootTeleportClearMeters)
                {
                    // Only genuine character-root teleports clear the ribbon; fast blade swings interpolate smoothly.
                    StopImmediate();
                    return;
                }

                _lastRootPos = currentRoot;
                _hasLastRootPos = true;
            }

            float dt = Time.deltaTime;
            float now = Time.time;

            if (_emitDelayRemaining > 0f)
            {
                _emitDelayRemaining = Mathf.Max(0f, _emitDelayRemaining - dt);
                if (_emitDelayRemaining <= 0f && _emitRemaining > 0f)
                {
                    AppendSample(now);
                }
            }
            else if (_emitRemaining > 0f)
            {
                _emitRemaining = Mathf.Max(0f, _emitRemaining - dt);
                AppendSample(now);
            }

            for (int i = _samples.Count - 1; i >= 0; i--)
            {
                if (now - _samples[i].BirthTime > SampleLifetime)
                {
                    _samples.RemoveAt(i);
                }
            }

            if (_samples.Count < 2)
            {
                _mesh.Clear();
                if (_renderer != null) _renderer.enabled = false;
                return;
            }

            RebuildSmoothMesh(now);
        }

        private void AppendSample(float now)
        {
            Vector3 hilt = _bladeBase.position;
            Vector3 rawTip = _bladeTip.position;
            Vector3 rawSpan = rawTip - hilt;
            float rawLen = rawSpan.magnitude;
            if (rawLen < 0.05f) return;

            Vector3 bladeDir = rawSpan / rawLen;
            // Ribbon covers the sleek outer 58% of the rapier blade so it never covers Claude's torso/skirt.
            float innerDist = rawLen * 0.42f;
            float tipDist = innerDist + (rawLen - innerDist) * _widthBoost;
            Vector3 inner = hilt + bladeDir * innerDist;
            Vector3 tip = hilt + bladeDir * tipDist;

            if (_samples.Count > 0)
            {
                Sample prev = _samples[_samples.Count - 1];
                float tipMove = Vector3.Distance(prev.TipPos, tip);
                if (tipMove < 0.02f && (now - prev.BirthTime) < 0.012f)
                {
                    return;
                }

                if (tipMove > SubSampleStepMeters)
                {
                    int steps = Mathf.Clamp(Mathf.CeilToInt(tipMove / SubSampleStepMeters), 2, MaxSubSamplesPerFrame);
                    for (int s = 1; s < steps; s++)
                    {
                        float u = s / (float)steps;
                        Vector3 subPivot = Vector3.Lerp(prev.PivotPos, hilt, u);
                        Vector3 subDir = SlerpDirectionSafe(prev.BladeDir, bladeDir, u);
                        float subInnerDist = Mathf.Lerp(prev.InnerDist, innerDist, u);
                        float subTipDist = Mathf.Lerp(prev.TipDist, tipDist, u);
                        float subTime = Mathf.Lerp(prev.BirthTime, now, u);
                        PushSample(new Sample(
                            subPivot + subDir * subInnerDist,
                            subPivot + subDir * subTipDist,
                            subPivot,
                            subDir,
                            subInnerDist,
                            subTipDist,
                            subTime));
                    }
                }
            }

            PushSample(new Sample(inner, tip, hilt, bladeDir, innerDist, tipDist, now));
        }

        private void PushSample(in Sample sample)
        {
            if (_samples.Count >= MaxSamples)
            {
                _samples.RemoveAt(0);
            }

            _samples.Add(sample);
        }

        private void SyncRootPosition()
        {
            if (_characterRoot != null)
            {
                _lastRootPos = _characterRoot.position;
                _hasLastRootPos = true;
            }
            else
            {
                _hasLastRootPos = false;
            }
        }

        private static Vector3 SlerpDirectionSafe(Vector3 fromDir, Vector3 toDir, float t)
        {
            float dot = Vector3.Dot(fromDir, toDir);
            if (dot > 0.9995f) return Vector3.Lerp(fromDir, toDir, t).normalized;
            if (dot < -0.98f)
            {
                Vector3 axis = Vector3.Cross(fromDir, Vector3.up);
                if (axis.sqrMagnitude < 0.001f) axis = Vector3.Cross(fromDir, Vector3.right);
                axis.Normalize();
                return (Quaternion.AngleAxis(180f * t, axis) * fromDir).normalized;
            }

            return Vector3.Slerp(fromDir, toDir, t).normalized;
        }

        private void RebuildSmoothMesh(float now)
        {
            int n = _samples.Count;
            int outCount = 0;

            for (int i = 0; i < n - 1; i++)
            {
                Sample p0 = _samples[Mathf.Max(0, i - 1)];
                Sample p1 = _samples[i];
                Sample p2 = _samples[i + 1];
                Sample p3 = _samples[Mathf.Min(n - 1, i + 2)];

                int steps = i == n - 2 ? SubdivisionsPerSeg + 1 : SubdivisionsPerSeg;
                for (int s = 0; s < steps; s++)
                {
                    if (outCount * 2 + 1 >= MaxOutputVerts) break;
                    float t = s / (float)SubdivisionsPerSeg;
                    _verts[outCount * 2] = CatmullRom(p0.BasePos, p1.BasePos, p2.BasePos, p3.BasePos, t);
                    _verts[outCount * 2 + 1] = CatmullRom(p0.TipPos, p1.TipPos, p2.TipPos, p3.TipPos, t);
                    outCount++;
                }
            }

            if (outCount < 2)
            {
                _mesh.Clear();
                if (_renderer != null) _renderer.enabled = false;
                return;
            }

            float inv = 1f / (outCount - 1);
            for (int i = 0; i < outCount; i++)
            {
                float u = i * inv;
                _uvs[i * 2] = new Vector2(u, 0f);
                _uvs[i * 2 + 1] = new Vector2(u, 1f);
            }

            int triIndex = 0;
            for (int i = 0; i < outCount - 1; i++)
            {
                int vi = i * 2;
                _tris[triIndex++] = vi;
                _tris[triIndex++] = vi + 1;
                _tris[triIndex++] = vi + 2;
                _tris[triIndex++] = vi + 1;
                _tris[triIndex++] = vi + 3;
                _tris[triIndex++] = vi + 2;
            }

            float ageTail = Mathf.Clamp01(1f - (now - _samples[n - 1].BirthTime) / SampleLifetime);
            if (_material != null && _material.HasProperty("_AlphaScale"))
            {
                _material.SetFloat("_AlphaScale", _baseAlphaScale * ageTail);
            }

            _mesh.Clear();
            _mesh.SetVertices(_verts, 0, outCount * 2);
            _mesh.SetUVs(0, _uvs, 0, outCount * 2);
            _mesh.SetTriangles(_tris, 0, (outCount - 1) * 6, 0);
            _mesh.RecalculateBounds();
            if (_renderer != null) _renderer.enabled = true;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        private void EnsureMeshHost()
        {
            if (_meshHost != null) return;

            _meshHost = new GameObject("BladeTrailMesh");
            _meshHost.hideFlags = HideFlags.DontSave;
            _mesh = new Mesh { name = "DynamicBladeTrail" };
            _mesh.MarkDynamic();

            _meshHost.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _meshHost.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;

            StylizedVisualLibrarySO lib = StylizedVisualLibrarySO.Active;
            Shader slashShader = (lib != null && lib.AnimeSlashShader != null)
                ? lib.AnimeSlashShader
                : Shader.Find("ContextIsles/AnimeSlashVfx");
            if (slashShader != null)
            {
                _material = new Material(slashShader);
                _material.SetFloat("_SweepSpeed", 9.0f);
            }
            else
            {
                Shader fallback = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                _material = new Material(fallback);
            }

            _renderer.sharedMaterial = _material;
        }

        private void OnDestroy()
        {
            if (_meshHost != null) Destroy(_meshHost);
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
        }
    }
}
