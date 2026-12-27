using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using UnityEngine;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// Deterministic 1080p standalone benchmark harness gated strictly behind `--m0-benchmark`.
    /// Note: CLI-only diagnostic component exempted from AGENTS.md's scene-lookup rule;
    /// disabled completely during normal gameplay when `--m0-benchmark` is absent.
    /// </summary>
    public sealed class M0StandaloneBenchmarkRunner : MonoBehaviour
    {
        private const int TargetPhysicalWidth = 1920;
        private const int TargetPhysicalHeight = 1080;

        private bool _active;
        private float _warmupSeconds = 5f;
        private float _measureSeconds = 60f;
        private int _targetFps = 0; // 0 => uncapped (-1) with vSyncCount=0 for true GPU/CPU frame time.
        private string _outputPath;

        // Private fields & DriveDeterministicRoute kept stable for PlayMode reflection regression tests.
        private ThirdPersonMover _mover;
        private PartyCharacterSwitcher _switcher;
        private CharacterAvatarSpawner _spawner;
        private SimpleOrbitCameraRig _cameraRig;

        private float _elapsed;
        private bool _resolutionAdjustedForRetina;
        private bool _measuring;
        private float _measureElapsed;
        private float _nextJumpTime = 3.5f;
        private float _nextDodgeTime = 5.5f;
        private float _nextSwitchTime = 15f;
        private readonly List<double> _frameTimesMs = new List<double>(8192);

        private readonly HashSet<string> _accumulatedErrorShaders = new HashSet<string>();
        private readonly Dictionary<string, double> _characterDwellSeconds = new Dictionary<string, double>(StringComparer.Ordinal);
        private int _switchCount;
        private double _maxSwitchFrameMs;
        private bool _switchedThisFrame;
        private int _fallResetCount;
        private float _maxRadiusMeters;
        private Vector3 _lastPlayerPos;
        private bool _hasLastPlayerPos;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--m0-benchmark", StringComparison.OrdinalIgnoreCase))
                {
                    _active = true;
                }
                else if (arg.StartsWith("--bench-warmup=", StringComparison.OrdinalIgnoreCase))
                {
                    TryParseFloat(arg.Substring("--bench-warmup=".Length), ref _warmupSeconds);
                }
                else if (arg.StartsWith("--bench-duration=", StringComparison.OrdinalIgnoreCase))
                {
                    TryParseFloat(arg.Substring("--bench-duration=".Length), ref _measureSeconds);
                }
                else if (arg.StartsWith("--bench-target-fps=", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(arg.Substring("--bench-target-fps=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int fps))
                    {
                        _targetFps = fps;
                    }
                }
                else if (arg.StartsWith("--bench-out=", StringComparison.OrdinalIgnoreCase))
                {
                    _outputPath = arg.Substring("--bench-out=".Length);
                }
            }

            if (!_active)
            {
                enabled = false;
                return;
            }

            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = _targetFps > 0 ? _targetFps : -1;
            Screen.SetResolution(TargetPhysicalWidth, TargetPhysicalHeight, FullScreenMode.Windowed);

            if (string.IsNullOrEmpty(_outputPath))
            {
                _outputPath = Path.Combine(Application.persistentDataPath, "m0-benchmark-report.json");
            }
        }

        private void Start()
        {
            if (!_active) return;

            _mover = FindAnyObjectByType<ThirdPersonMover>();
            _switcher = FindAnyObjectByType<PartyCharacterSwitcher>();
            _spawner = FindAnyObjectByType<CharacterAvatarSpawner>();
            _cameraRig = FindAnyObjectByType<SimpleOrbitCameraRig>();

            if (_spawner != null)
            {
                _spawner.VisualSpawned += HandleVisualSpawned;
                if (_spawner.SpawnedInstance != null)
                {
                    string id = _spawner.CharacterData != null ? _spawner.CharacterData.CharacterId : "unknown";
                    ScanVisualForErrorShaders(id, _spawner.SpawnedInstance);
                }
            }

            ScanSceneForErrorShaders();

            Debug.Log(
                $"[ContextIsles Bench] Started warmup={_warmupSeconds:F1}s measure={_measureSeconds:F1}s " +
                $"vSync={QualitySettings.vSyncCount} targetFps={Application.targetFrameRate} " +
                $"initialScreen={Screen.width}x{Screen.height} gpu='{SystemInfo.graphicsDeviceName}'");
        }

        private void OnDestroy()
        {
            if (_spawner != null)
            {
                _spawner.VisualSpawned -= HandleVisualSpawned;
            }
        }

        private void HandleVisualSpawned(GameObject visual, RuntimeAnimatorController _)
        {
            string id = _spawner != null && _spawner.CharacterData != null ? _spawner.CharacterData.CharacterId : "unknown";
            ScanVisualForErrorShaders(id, visual);
        }

        private void Update()
        {
            if (!_active) return;
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            _elapsed += dt;
            AdjustResolutionForRetinaOnce();
            TrackTrajectory();

            _switchedThisFrame = false;
            DriveDeterministicRoute(_elapsed);

            if (!_measuring)
            {
                if (_elapsed >= _warmupSeconds)
                {
                    BeginMeasurement();
                }

                return;
            }

            double frameMs = dt * 1000.0d;
            _measureElapsed += dt;
            _frameTimesMs.Add(frameMs);

            if (_switchedThisFrame)
            {
                _switchCount++;
                if (frameMs > _maxSwitchFrameMs) _maxSwitchFrameMs = frameMs;
            }

            string activeId = (_spawner != null && _spawner.CharacterData != null)
                ? _spawner.CharacterData.CharacterId
                : "unknown";
            _characterDwellSeconds.TryGetValue(activeId, out double prevDwell);
            _characterDwellSeconds[activeId] = prevDwell + dt;

            if (_measureElapsed >= _measureSeconds)
            {
                FinishAndQuit();
            }
        }

        private void AdjustResolutionForRetinaOnce()
        {
            if (_resolutionAdjustedForRetina || _elapsed <= 0.5f || Application.isBatchMode) return;
            _resolutionAdjustedForRetina = true;

            if (Screen.width > TargetPhysicalWidth + 16 && Screen.height > TargetPhysicalHeight + 16)
            {
                float scaleX = (float)Screen.width / TargetPhysicalWidth;
                float scaleY = (float)Screen.height / TargetPhysicalHeight;
                int reqW = Mathf.Max(640, Mathf.RoundToInt(TargetPhysicalWidth / scaleX));
                int reqH = Mathf.Max(360, Mathf.RoundToInt(TargetPhysicalHeight / scaleY));
                Debug.Log($"[ContextIsles Bench] Retina framebuffer ({Screen.width}x{Screen.height}); requesting {reqW}x{reqH} points.");
                Screen.SetResolution(reqW, reqH, FullScreenMode.Windowed);
            }
        }

        private void BeginMeasurement()
        {
            _measuring = true;
            _measureElapsed = 0f;
            _frameTimesMs.Clear();
            _characterDwellSeconds.Clear();
            _switchCount = 0;
            _maxSwitchFrameMs = 0d;
            _fallResetCount = 0;
            _maxRadiusMeters = 0f;
            Debug.Log($"[ContextIsles Bench] Warmup complete. Recording at Screen={Screen.width}x{Screen.height}...");
        }

        private void TrackTrajectory()
        {
            if (_mover == null) return;
            Vector3 now = _mover.transform.position;
            float radius = new Vector2(now.x, now.z).magnitude;
            if (radius > _maxRadiusMeters) _maxRadiusMeters = radius;

            if (_hasLastPlayerPos && _lastPlayerPos.y < -2f && Vector3.Distance(_lastPlayerPos, now) > 5f && now.magnitude < 1f)
            {
                _fallResetCount++;
            }

            _lastPlayerPos = now;
            _hasLastPlayerPos = true;
        }

        private void DriveDeterministicRoute(float t)
        {
            if (_cameraRig != null)
            {
                float yaw = (t * 28f) % 360f;
                float pitch = 15f + Mathf.Sin(t * 0.45f) * 6f;
                float dist = 4.2f + Mathf.Cos(t * 0.3f) * 0.4f;
                _cameraRig.SetExternalOrbit(true, yaw, pitch, dist);
            }

            if (_mover != null)
            {
                Vector3 pos = _mover.transform.position;
                Vector3 radial = new Vector3(pos.x, 0f, pos.z);
                float distFromCenter = radial.magnitude;

                Vector3 worldDir;
                if (distFromCenter > 9.0f)
                {
                    worldDir = (-radial).normalized;
                }
                else
                {
                    Vector3 orbitDir = new Vector3(Mathf.Cos(t * 0.7f), 0f, Mathf.Sin(t * 0.7f));
                    Vector3 centerPull = distFromCenter > 5.0f ? (-radial.normalized) * 0.45f : Vector3.zero;
                    worldDir = (orbitDir + centerPull).normalized;
                }

                Transform camTr = _cameraRig != null
                    ? _cameraRig.transform
                    : (Camera.main != null ? Camera.main.transform : null);
                Vector3 camForward = camTr != null ? camTr.forward : Vector3.forward;
                camForward.y = 0f;
                camForward = camForward.sqrMagnitude > 0.0001f ? camForward.normalized : Vector3.forward;

                Vector3 camRight = camTr != null ? camTr.right : Vector3.right;
                camRight.y = 0f;
                camRight = camRight.sqrMagnitude > 0.0001f ? camRight.normalized : Vector3.right;

                Vector2 moveInput = new Vector2(Vector3.Dot(worldDir, camRight), Vector3.Dot(worldDir, camForward));
                bool doJump = t >= _nextJumpTime;
                if (doJump) _nextJumpTime = t + 4.0f;
                bool doDodge = t >= _nextDodgeTime;
                if (doDodge) _nextDodgeTime = t + 5.0f;

                _mover.SetExternalInputOverride(true, moveInput, doJump, doDodge);
            }

            if (_switcher != null && _switcher.PartyCount >= 2 && t >= _nextSwitchTime)
            {
                int nextIdx = (_switcher.CurrentIndex + 1) % _switcher.PartyCount;
                if (_switcher.SwitchToIndex(nextIdx)) _switchedThisFrame = true;
                _nextSwitchTime = t + 15f;
            }
        }

        private void FinishAndQuit()
        {
            _active = false;
            if (_mover != null) _mover.SetExternalInputOverride(false);
            if (_cameraRig != null) _cameraRig.SetExternalOrbit(false);

            ScanSceneForErrorShaders();
            _characterDwellSeconds.TryGetValue(CharacterIds.DeepSeek, out double deepSeekDwell);
            _characterDwellSeconds.TryGetValue(CharacterIds.Claude, out double claudeDwell);

            var report = new M0BenchmarkReportData
            {
                WarmupSeconds = _warmupSeconds,
                MeasuredSeconds = _measureElapsed,
                FrameTimesMs = _frameTimesMs,
                ErrorShaderCount = _accumulatedErrorShaders.Count,
                FallResetCount = _fallResetCount,
                MaxRadiusMeters = _maxRadiusMeters,
                SwitchCount = _switchCount,
                MaxSwitchFrameMs = _maxSwitchFrameMs,
                DeepSeekDwellSeconds = deepSeekDwell,
                ClaudeDwellSeconds = claudeDwell,
                LilToonShaderActive = HasShaderInScene("lilToon"),
                UsingLocalOverride = _spawner != null && _spawner.IsUsingLocalOverride
            };

            string json = M0BenchmarkReportWriter.BuildAndWriteJson(_outputPath, report);
            Debug.Log("[ContextIsles Bench] Report written to: " + _outputPath + "\n" + json);

#if !UNITY_EDITOR
            Application.Quit(0);
#endif
        }

        private void ScanVisualForErrorShaders(string characterId, GameObject visual)
        {
            if (visual == null) return;
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].enabled) CheckRendererMaterials(characterId + "/" + renderers[i].name, renderers[i]);
            }
        }

        private void ScanSceneForErrorShaders()
        {
            Renderer[] renderers = FindObjectsByType<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].enabled) CheckRendererMaterials(renderers[i].name, renderers[i]);
            }
        }

        private void CheckRendererMaterials(string label, Renderer renderer)
        {
            Material[] mats = renderer.sharedMaterials;
            if (mats == null) return;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] == null) _accumulatedErrorShaders.Add($"{label}[{m}]:NULL_MATERIAL");
                else if (mats[m].shader == null) _accumulatedErrorShaders.Add($"{label}[{m}]:NULL_SHADER");
                else if (mats[m].shader.name == "Hidden/InternalErrorShader") _accumulatedErrorShaders.Add($"{label}[{m}]:Hidden/InternalErrorShader");
            }
        }

        private static bool HasShaderInScene(string shaderName)
        {
            Renderer[] renderers = FindObjectsByType<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats == null) continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].shader != null && mats[m].shader.name == shaderName) return true;
                }
            }

            return false;
        }

        private static void TryParseFloat(string text, ref float value)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) && parsed > 0f)
            {
                value = parsed;
            }
        }
    }
}
