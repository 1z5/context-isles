using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using UnityEngine;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// Deterministic 1080p standalone performance benchmark harness for M0 sign-off.
    /// Activates ONLY when launched with `--m0-benchmark`, drives a fixed camera-relative
    /// circular movement/jump/dodge/party-switch route after warmup, continuously tracks shader
    /// errors, per-character dwell time, switch frame spike, fall resets, P95 frame time,
    /// and 1% low FPS, writes a JSON report, and exits cleanly.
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
            if (!_active)
            {
                return;
            }

            _mover = FindFirstObjectByType<ThirdPersonMover>();
            _switcher = FindFirstObjectByType<PartyCharacterSwitcher>();
            _spawner = FindFirstObjectByType<CharacterAvatarSpawner>();
            _cameraRig = FindFirstObjectByType<SimpleOrbitCameraRig>();

            if (_spawner != null)
            {
                _spawner.VisualSpawned += HandleVisualSpawned;
                if (_spawner.SpawnedInstance != null)
                {
                    ScanVisualForErrorShaders(_spawner.CharacterData != null ? _spawner.CharacterData.CharacterId : "unknown", _spawner.SpawnedInstance);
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
            if (!_active)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
            {
                return;
            }

            _elapsed += dt;

            // On macOS Retina 2x displays, requesting 1920x1080 logical points may allocate a 3840x2160 framebuffer.
            // Detect once during warmup and scale down so the actual framebuffer renders at 1920x1080 physical pixels.
            if (!_resolutionAdjustedForRetina && _elapsed > 0.5f && !Application.isBatchMode)
            {
                _resolutionAdjustedForRetina = true;
                if (Screen.width > TargetPhysicalWidth + 16 && Screen.height > TargetPhysicalHeight + 16)
                {
                    float scaleX = (float)Screen.width / TargetPhysicalWidth;
                    float scaleY = (float)Screen.height / TargetPhysicalHeight;
                    int reqW = Mathf.Max(640, Mathf.RoundToInt(TargetPhysicalWidth / scaleX));
                    int reqH = Mathf.Max(360, Mathf.RoundToInt(TargetPhysicalHeight / scaleY));
                    Debug.Log($"[ContextIsles Bench] Retina framebuffer detected ({Screen.width}x{Screen.height}); requesting {reqW}x{reqH} points for 1920x1080 physical pixels.");
                    Screen.SetResolution(reqW, reqH, FullScreenMode.Windowed);
                }
            }

            TrackTrajectory();
            _switchedThisFrame = false;
            DriveDeterministicRoute(_elapsed);

            if (!_measuring)
            {
                if (_elapsed >= _warmupSeconds)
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

                return;
            }

            double frameMs = dt * 1000.0d;
            _measureElapsed += dt;
            _frameTimesMs.Add(frameMs);

            if (_switchedThisFrame)
            {
                _switchCount++;
                if (frameMs > _maxSwitchFrameMs)
                {
                    _maxSwitchFrameMs = frameMs;
                }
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

        private void TrackTrajectory()
        {
            if (_mover == null)
            {
                return;
            }

            Vector3 now = _mover.transform.position;
            float radius = new Vector2(now.x, now.z).magnitude;
            if (radius > _maxRadiusMeters)
            {
                _maxRadiusMeters = radius;
            }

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
                // Compute desired horizontal world direction first, keeping the avatar comfortably
                // inside the 60x60 playground (radius <= ~10m), then project into the camera's
                // horizontal basis so ThirdPersonMover does not double-rotate it.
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

                Vector2 moveInput = new Vector2(
                    Vector3.Dot(worldDir, camRight),
                    Vector3.Dot(worldDir, camForward));

                bool doJump = false;
                if (t >= _nextJumpTime)
                {
                    doJump = true;
                    _nextJumpTime = t + 4.0f;
                }

                bool doDodge = false;
                if (t >= _nextDodgeTime)
                {
                    doDodge = true;
                    _nextDodgeTime = t + 5.0f;
                }

                _mover.SetExternalInputOverride(true, moveInput, doJump, doDodge);
            }

            if (_switcher != null && _switcher.PartyCount >= 2 && t >= _nextSwitchTime)
            {
                int nextIdx = (_switcher.CurrentIndex + 1) % _switcher.PartyCount;
                if (_switcher.SwitchToIndex(nextIdx))
                {
                    _switchedThisFrame = true;
                }

                _nextSwitchTime = t + 15f;
            }
        }

        private void FinishAndQuit()
        {
            _active = false;
            if (_mover != null) _mover.SetExternalInputOverride(false);
            if (_cameraRig != null) _cameraRig.SetExternalOrbit(false);

            ScanSceneForErrorShaders();

            int count = _frameTimesMs.Count;
            double sumMs = 0d;
            int over16_7 = 0;
            for (int i = 0; i < count; i++)
            {
                double ms = _frameTimesMs[i];
                sumMs += ms;
                if (ms > 16.7d) over16_7++;
            }

            double[] sorted = _frameTimesMs.ToArray();
            Array.Sort(sorted);

            double avgMs = count > 0 ? sumMs / count : 0d;
            double avgFps = avgMs > 0.0001d ? 1000.0d / avgMs : 0d;
            double p50Ms = Percentile(sorted, 0.50d);
            double p95Ms = Percentile(sorted, 0.95d);
            double p99Ms = Percentile(sorted, 0.99d);

            int worstCount = Math.Max(1, (int)Math.Ceiling(count * 0.01d));
            double worstSum = 0d;
            for (int i = Math.Max(0, count - worstCount); i < count; i++)
            {
                worstSum += sorted[i];
            }

            double worst1PctMeanMs = worstSum / worstCount;
            double onePctLowFps = worst1PctMeanMs > 0.0001d ? 1000.0d / worst1PctMeanMs : 0d;
            double droppedPct = count > 0 ? (100.0d * over16_7 / count) : 0d;

            bool hasLilToon = HasShaderInScene("lilToon");
            Camera cam = Camera.main;
            int camW = cam != null ? cam.pixelWidth : Screen.width;
            int camH = cam != null ? cam.pixelHeight : Screen.height;

            bool passP95 = p95Ms <= 16.7d;
            bool passOnePctLow = onePctLowFps >= 50.0d;
            _characterDwellSeconds.TryGetValue("deepseek", out double deepSeekDwell);
            _characterDwellSeconds.TryGetValue("claude", out double claudeDwell);

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"gpu\": \"{EscapeJson(SystemInfo.graphicsDeviceName)}\",");
            sb.AppendLine($"  \"screenPhysicalPixels\": \"{Screen.width}x{Screen.height}\",");
            sb.AppendLine($"  \"cameraPixelSize\": \"{camW}x{camH}\",");
            sb.AppendLine($"  \"dpi\": {Screen.dpi.ToString("F1", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"vSyncCount\": {QualitySettings.vSyncCount},");
            sb.AppendLine($"  \"targetFrameRate\": {Application.targetFrameRate},");
            sb.AppendLine($"  \"warmupSeconds\": {_warmupSeconds.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"measuredSeconds\": {_measureElapsed.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"sampleCount\": {count},");
            sb.AppendLine($"  \"avgFps\": {avgFps.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"avgFrameMs\": {avgMs.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"p50FrameMs\": {p50Ms.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"p95FrameMs\": {p95Ms.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"p99FrameMs\": {p99Ms.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"onePercentLowFps\": {onePctLowFps.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"framesOver16_7msPct\": {droppedPct.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"passP95Leq16_7ms\": {(passP95 ? "true" : "false")},");
            sb.AppendLine($"  \"passOnePercentLowGeq50fps\": {(passOnePctLow ? "true" : "false")},");
            sb.AppendLine($"  \"lilToonShaderActive\": {(hasLilToon ? "true" : "false")},");
            sb.AppendLine($"  \"errorShaderCount\": {_accumulatedErrorShaders.Count},");
            sb.AppendLine($"  \"fallResetCount\": {_fallResetCount},");
            sb.AppendLine($"  \"maxRadiusMeters\": {_maxRadiusMeters.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"switchCount\": {_switchCount},");
            sb.AppendLine($"  \"maxSwitchFrameMs\": {_maxSwitchFrameMs.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"deepseekDwellSeconds\": {deepSeekDwell.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"claudeDwellSeconds\": {claudeDwell.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"usingLocalOverride\": {(_spawner != null && _spawner.IsUsingLocalOverride ? "true" : "false")}");
            sb.AppendLine("}");

            string json = sb.ToString();
            Directory.CreateDirectory(Path.GetDirectoryName(_outputPath));
            File.WriteAllText(_outputPath, json);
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
                if (!renderers[i].enabled) continue;
                CheckRendererMaterials(characterId + "/" + renderers[i].name, renderers[i]);
            }
        }

        private void ScanSceneForErrorShaders()
        {
            Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].enabled) continue;
                CheckRendererMaterials(renderers[i].name, renderers[i]);
            }
        }

        private void CheckRendererMaterials(string label, Renderer renderer)
        {
            Material[] mats = renderer.sharedMaterials;
            if (mats == null) return;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] == null)
                {
                    _accumulatedErrorShaders.Add($"{label}[{m}]:NULL_MATERIAL");
                }
                else if (mats[m].shader == null)
                {
                    _accumulatedErrorShaders.Add($"{label}[{m}]:NULL_SHADER");
                }
                else if (mats[m].shader.name == "Hidden/InternalErrorShader")
                {
                    _accumulatedErrorShaders.Add($"{label}[{m}]:Hidden/InternalErrorShader");
                }
            }
        }

        private static double Percentile(double[] sorted, double p)
        {
            if (sorted.Length == 0) return 0d;
            int idx = Math.Min(sorted.Length - 1, Math.Max(0, (int)Math.Ceiling(p * sorted.Length) - 1));
            return sorted[idx];
        }

        private static bool HasShaderInScene(string shaderName)
        {
            Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats == null) continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null && mats[m].shader != null && mats[m].shader.name == shaderName)
                    {
                        return true;
                    }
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

        private static string EscapeJson(string s)
        {
            return string.IsNullOrEmpty(s) ? string.Empty : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
