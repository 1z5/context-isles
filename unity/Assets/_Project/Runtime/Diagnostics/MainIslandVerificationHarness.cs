using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.World;
using UnityEngine;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// CLI-only (`--m2-verify`) 1080p Metal visual capture & 60s benchmark harness for MainIsland.
    /// Captures 5 key state screenshots (Camp overview, Meadow Tide combat + HUD, Summit Gold Charge + Golden Window,
    /// 3-Choice Prompt Mod modal, Settlement modal) and benchmarks 60s of dual-VRM movement inside Meadow Clearing
    /// with active Compute Tide enemies & HUD. Completely disabled during normal gameplay.
    /// </summary>
    public sealed class MainIslandVerificationHarness : MonoBehaviour
    {
        private const int TargetPhysicalWidth = 1920;
        private const int TargetPhysicalHeight = 1080;
        private static readonly Vector3 MeadowCenter = new Vector3(0f, 0.08f, -2f);

        private bool _active;
        private float _warmupSeconds = 5f;
        private float _measureSeconds = 60f;
        private string _outputPath;
        private string _shotsDir;

        private MainIslandExpeditionController _expedition;
        private CombatEncounterController _encounter;
        private ThirdPersonMover _mover;
        private PartyCharacterSwitcher _switcher;
        private CharacterAvatarSpawner _playerSpawner;
        private SimpleOrbitCameraRig _cameraRig;

        private readonly List<double> _frameTimesMs = new List<double>(8192);
        private readonly HashSet<string> _errorShaders = new HashSet<string>();
        private readonly Dictionary<string, double> _dwellSeconds = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly List<string> _capturedShots = new List<string>(5);
        private int _switchCount;
        private double _maxSwitchFrameMs;
        private int _fallResetCount;
        private Vector3 _lastPos;
        private bool _hasLastPos;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--m2-verify", StringComparison.OrdinalIgnoreCase)) _active = true;
                else if (a.StartsWith("--m2-out=", StringComparison.OrdinalIgnoreCase)) _outputPath = a.Substring("--m2-out=".Length);
                else if (a.StartsWith("--m2-shots-dir=", StringComparison.OrdinalIgnoreCase)) _shotsDir = a.Substring("--m2-shots-dir=".Length);
                else if (a.StartsWith("--m2-warmup=", StringComparison.OrdinalIgnoreCase)) TryParseFloat(a.Substring("--m2-warmup=".Length), ref _warmupSeconds);
                else if (a.StartsWith("--m2-duration=", StringComparison.OrdinalIgnoreCase)) TryParseFloat(a.Substring("--m2-duration=".Length), ref _measureSeconds);
            }

            if (!_active)
            {
                enabled = false;
                return;
            }

            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Screen.SetResolution(TargetPhysicalWidth, TargetPhysicalHeight, FullScreenMode.Windowed);
        }

        private void Start()
        {
            if (!_active) return;

            _expedition = FindAnyObjectByType<MainIslandExpeditionController>();
            _encounter = FindAnyObjectByType<CombatEncounterController>();
            _mover = _expedition != null ? _expedition.ActiveMover : FindAnyObjectByType<ThirdPersonMover>();
            _switcher = _expedition != null ? _expedition.CombatSwitcher : FindAnyObjectByType<PartyCharacterSwitcher>();
            _playerSpawner = _mover != null ? _mover.GetComponent<CharacterAvatarSpawner>() : null;
            _cameraRig = FindAnyObjectByType<SimpleOrbitCameraRig>();

            if (_playerSpawner != null) _playerSpawner.VisualSpawned += OnPlayerVisualSpawned;
            if (_expedition != null)
            {
                string tempSave = Path.Combine(Application.temporaryCachePath, "m2_verify_temp_save.json");
                if (File.Exists(tempSave)) File.Delete(tempSave);
                _expedition.OverrideSavePathForTest(tempSave);
            }

            StartCoroutine(RunVerificationPipeline());
        }

        private void OnDestroy()
        {
            if (_playerSpawner != null) _playerSpawner.VisualSpawned -= OnPlayerVisualSpawned;
        }

        private void OnPlayerVisualSpawned(GameObject visual, RuntimeAnimatorController _)
            => ScanObjectErrorShaders(visual);

        private IEnumerator RunVerificationPipeline()
        {
            // Wait ~0.6s then calibrate macOS Retina physical framebuffer to 1920x1080.
            yield return WaitUnscaled(0.6f);
            AdjustRetinaResolutionOnce();
            yield return WaitUnscaled(0.5f);
            ScanSceneErrorShaders();

            // 1. Camp Overview (Player DeepSeek + Camp Partner Claude + Tide Anchor + Camp HUD + Anime Sky/Trees).
            if (_mover != null && _cameraRig != null)
            {
                _mover.TeleportTo(new Vector3(-1.4f, 8.08f, -35.6f), new Vector3(1.6f, 0f, 1.4f));
                _cameraRig.SetExternalOrbit(true, 34f, 11f, 6.2f);
            }

            yield return WaitUnscaled(0.35f);
            yield return CaptureShot("01_camp_overview.png");

            // 1b. Front-facing portrait of DeepSeek & Claude together at Camp to verify lilToon faces/eyes/hair/outlines.
            if (_mover != null && _cameraRig != null)
            {
                _mover.TeleportTo(new Vector3(1.85f, 8.08f, -33.4f), Vector3.back);
                _cameraRig.SetExternalOrbit(true, 10f, 5f, 2.85f);
                yield return WaitUnscaled(0.55f);
                yield return CaptureShot("06_duo_liltoon_closeup.png");
            }

            // 2. Meadow Compute Tide Combat + HUD + Active ChargeOrb & Slimes.
            if (_expedition != null && _encounter != null && _mover != null)
            {
                _expedition.StartComputeTide("exp_m2_verify_shots");
                RebindCombatActors();
                _encounter.SetAutoReviveOnZeroHp(true);
                _mover.TeleportTo(new Vector3(0f, 0.08f, -7.2f), Vector3.forward);
                if (_cameraRig != null) _cameraRig.SetExternalOrbit(true, 16f, 22f, 6.2f);
                yield return WaitUnscaled(0.25f);
                _encounter.TokenPool.GainFromNormalSwing(3);
                _encounter.ExecuteSkillE(EffortTier.Medium);
                yield return WaitUnscaled(1.1f);
                ScanSceneErrorShaders();
                yield return CaptureShot("02_meadow_combat_hud.png");

                // 3. Summit Boss Gold Charge Telegraph + Golden Window Bar simultaneously visible.
                // Clear Shot 2's Meadow orb cleanly so it doesn't kill Slimes and pop Mod Draft during Shot 3!
                _encounter.SoftResetCombatState();
                Vector3 bossPos = _encounter.Boss.transform.position;
                _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -7.5f), Vector3.forward);
                if (_cameraRig != null) _cameraRig.SetExternalOrbit(true, 12f, 15f, 7.2f);
                yield return WaitUnscaled(0.2f);
                _encounter.TokenPool.ResetToBaseline();
                _encounter.Boss.SetSleeping(false);
                _encounter.Boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 3.2f);
                _encounter.Boss.PauseAiForTest(false);
                _encounter.ExecuteSkillE(EffortTier.Medium);
                yield return WaitUnscaled(2.15f); // ~72% Orb maturity -> inside Golden Window while Boss Gold Telegraph is peaking!
                _encounter.Boss.PauseAiForTest(true);
                yield return CaptureShot("03_gold_telegraph_window.png");

                // 3b. M3b DeepSeek Q Cinematic Ult (Cinemachine 3 + Timeline + Colossal Abyssal Whale + Letterbox).
                _encounter.SoftResetCombatState();
                _encounter.Boss.ResetEncounter();
                _encounter.Boss.SetSleeping(false);
                _encounter.Boss.PauseAiForTest(true);
                _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -6.5f), Vector3.forward);
                if (_switcher != null) _switcher.SwitchToIndex(0);
                yield return WaitUnscaled(0.15f);
                _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60
                _encounter.ExecuteBurstQ();
                yield return WaitUnscaled(0.36f); // Peak hero close-up + breaching Abyssal Whale!
                yield return CaptureShot("07_deepseek_ult_cinematic.png");
                yield return WaitUnscaled(0.75f); // Let burst finish & restore camera cleanly.

                // 3c. M3b Claude Q Cinematic Ult (Cinemachine 3 + Timeline + Golden Refactor Slash Storm).
                _encounter.SoftResetCombatState();
                _encounter.Boss.ResetEncounter();
                _encounter.Boss.SetSleeping(false);
                _encounter.Boss.PauseAiForTest(true);
                _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -5.0f), Vector3.forward);
                if (_switcher != null) _switcher.SwitchToIndex(1);
                yield return WaitUnscaled(0.15f);
                _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60
                _encounter.ExecuteBurstQ();
                yield return WaitUnscaled(0.36f); // Peak Claude close-up + golden slash storm!
                yield return CaptureShot("08_claude_ult_cinematic.png");
                yield return WaitUnscaled(0.75f);
                if (_switcher != null) _switcher.SwitchToIndex(0);
                if (_cameraRig != null) _cameraRig.SetExternalOrbit(true, 12f, 15f, 7.2f);
                yield return WaitUnscaled(0.15f);

                // 4. 3-Choice Prompt Mod Modal.
                for (int i = 0; i < _expedition.ActiveEnemies.Count; i++)
                {
                    IslandEnemyAgent e = _expedition.ActiveEnemies[i];
                    if (e != null && e.Kind == IslandEnemyKind.Slime404 && e.IsAlive) e.ApplyDamage(9999, 0f, false);
                }

                yield return WaitUnscaled(0.25f);
                yield return CaptureShot("04_mod_draft_modal.png");
                _expedition.SelectPromptMod(0);
                yield return WaitUnscaled(0.15f);

                // 5. Settlement Modal after Boss defeat.
                _encounter.Boss.ApplyDamage(99999, 0f, false);
                yield return WaitUnscaled(0.25f);
                yield return CaptureShot("05_settlement_modal.png");
                _expedition.ConfirmSettlementAndReturnToCamp();
                yield return WaitUnscaled(0.2f);
            }

            // 6. 1080p Metal Benchmark in Meadow Clearing with live Compute Tide enemies + Dual VRM switching.
            yield return RunMeadowMetalBenchmark();

            WriteReportJson();
            Debug.Log($"[ContextIsles M2Verify] Completed! Report='{_outputPath}' Shots={_capturedShots.Count} ErrorShaders={_errorShaders.Count}");
            Application.Quit(0);
        }

        private IEnumerator RunMeadowMetalBenchmark()
        {
            if (_expedition == null || _encounter == null || _mover == null) yield break;

            _expedition.StartComputeTide("exp_m2_verify_bench");
            RebindCombatActors();
            _encounter.SetAutoReviveOnZeroHp(true);
            _encounter.Boss.PauseAiForTest(true);
            _mover.SetSpawnPoint(MeadowCenter, Quaternion.identity);
            _mover.TeleportTo(MeadowCenter, Vector3.forward);
            if (_switcher != null) _switcher.SwitchToIndex(0);
            ScanSceneErrorShaders();

            float elapsed = 0f;
            float measureElapsed = 0f;
            bool measuring = false;
            float nextJump = 3.5f;
            float nextDodge = 5.5f;
            // Scale switch cadence so even quick 10s runs exercise BOTH DeepSeek & Claude (~50/50 split),
            // while 60s full runs keep the standard 15s dual-character cadence (~30s each).
            float switchInterval = Mathf.Clamp(_measureSeconds * 0.45f, 3.5f, 15.0f);
            float nextSwitch = _warmupSeconds + switchInterval;
            _hasLastPos = false;

            while (measureElapsed < _measureSeconds)
            {
                yield return null;
                float dt = Time.unscaledDeltaTime;
                if (dt <= 0f) continue;
                elapsed += dt;

                // Track any fall reset (must remain 0 inside flat 36m x 26m Meadow Clearing).
                Vector3 pos = _mover.transform.position;
                if (_hasLastPos && _lastPos.y < -2.0f && Vector3.Distance(_lastPos, pos) > 5.0f) _fallResetCount++;
                _lastPos = pos;
                _hasLastPos = true;

                // Smooth orbit camera + bounded Meadow loop (max radius <= 7.5m around MeadowCenter).
                if (_cameraRig != null)
                {
                    _cameraRig.SetExternalOrbit(true, (elapsed * 26f) % 360f, 17f + Mathf.Sin(elapsed * 0.4f) * 5f, 4.8f);
                }

                Vector3 offset = pos - MeadowCenter;
                offset.y = 0f;
                Vector3 worldDir = offset.magnitude > 7.5f
                    ? (-offset).normalized
                    : (new Vector3(Mathf.Cos(elapsed * 0.65f), 0f, Mathf.Sin(elapsed * 0.65f)) + (offset.magnitude > 4.5f ? -offset.normalized * 0.45f : Vector3.zero)).normalized;

                Vector2 moveInput = WorldToCameraInput(worldDir);
                bool jump = elapsed >= nextJump;
                if (jump) nextJump += 3.5f;
                bool dodge = elapsed >= nextDodge;
                if (dodge) nextDodge += 5.5f;
                _mover.SetExternalInputOverride(true, moveInput, jump, dodge);

                bool switched = false;
                if (elapsed >= nextSwitch && _switcher != null && _switcher.PartyCount > 1)
                {
                    nextSwitch += switchInterval;
                    _switcher.SwitchToIndex((_switcher.CurrentIndex + 1) % _switcher.PartyCount);
                    switched = true;
                }

                if (!measuring)
                {
                    if (elapsed >= _warmupSeconds)
                    {
                        measuring = true;
                        measureElapsed = 0f;
                        _frameTimesMs.Clear();
                        _dwellSeconds.Clear();
                        _switchCount = 0;
                        _maxSwitchFrameMs = 0d;
                        _fallResetCount = 0;
                    }

                    continue;
                }

                double frameMs = dt * 1000.0d;
                measureElapsed += dt;
                _frameTimesMs.Add(frameMs);
                if (switched)
                {
                    _switchCount++;
                    if (frameMs > _maxSwitchFrameMs) _maxSwitchFrameMs = frameMs;
                }

                string charId = _playerSpawner != null && _playerSpawner.CharacterData != null
                    ? _playerSpawner.CharacterData.CharacterId
                    : "unknown";
                _dwellSeconds.TryGetValue(charId, out double prev);
                _dwellSeconds[charId] = prev + dt;
            }

            _mover.SetExternalInputOverride(false);
            ScanSceneErrorShaders();
        }

        private Vector2 WorldToCameraInput(Vector3 worldDir)
        {
            Transform camTr = _cameraRig != null ? _cameraRig.transform : null;
            if (camTr == null) return new Vector2(worldDir.x, worldDir.z);
            Vector3 f = camTr.forward; f.y = 0f; f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            Vector3 r = camTr.right; r.y = 0f; r = r.sqrMagnitude > 1e-4f ? r.normalized : Vector3.right;
            return new Vector2(Vector3.Dot(worldDir, r), Vector3.Dot(worldDir, f));
        }

        private void AdjustRetinaResolutionOnce()
        {
            if (Application.isBatchMode) return;
            if (Screen.width > TargetPhysicalWidth + 16 && Screen.height > TargetPhysicalHeight + 16)
            {
                float sx = (float)Screen.width / TargetPhysicalWidth;
                float sy = (float)Screen.height / TargetPhysicalHeight;
                Screen.SetResolution(Mathf.RoundToInt(TargetPhysicalWidth / sx), Mathf.RoundToInt(TargetPhysicalHeight / sy), FullScreenMode.Windowed);
            }
        }

        private IEnumerator CaptureShot(string fileName)
        {
            if (string.IsNullOrEmpty(_shotsDir)) yield break;
            Directory.CreateDirectory(_shotsDir);
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                string fullPath = Path.Combine(_shotsDir, fileName);
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
                Destroy(tex);
                _capturedShots.Add(fileName);
                Debug.Log($"[ContextIsles M2Verify] Saved screenshot: {fullPath} ({Screen.width}x{Screen.height})");
            }
        }

        private void ScanSceneErrorShaders()
        {
            Renderer[] all = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++) ScanRenderer(all[i]);
        }

        private void ScanObjectErrorShaders(GameObject root)
        {
            if (root == null) return;
            Renderer[] all = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < all.Length; i++) ScanRenderer(all[i]);
        }

        private void ScanRenderer(Renderer r)
        {
            if (r == null) return;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null || m.shader == null || m.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _errorShaders.Add($"{r.name}:{(m != null && m.shader != null ? m.shader.name : "null")}");
                }
            }
        }

        private void WriteReportJson()
        {
            if (string.IsNullOrEmpty(_outputPath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(_outputPath));

            int n = _frameTimesMs.Count;
            double totalMs = 0d;
            int over167 = 0;
            for (int i = 0; i < n; i++)
            {
                totalMs += _frameTimesMs[i];
                if (_frameTimesMs[i] > 16.7d) over167++;
            }

            var sorted = new List<double>(_frameTimesMs);
            sorted.Sort();
            double avgMs = n > 0 ? totalMs / n : 0d;
            double avgFps = avgMs > 0d ? 1000.0d / avgMs : 0d;
            double p95Ms = n > 0 ? sorted[Mathf.Clamp((int)(n * 0.95d), 0, n - 1)] : 0d;
            double p99Ms = n > 0 ? sorted[Mathf.Clamp((int)(n * 0.99d), 0, n - 1)] : 0d;
            double onePctLow = p99Ms > 0d ? 1000.0d / p99Ms : 0d;
            double overPct = n > 0 ? (over167 * 100.0d) / n : 0d;

            var sb = new StringBuilder(512);
            sb.Append("{\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"scene\": \"MainIsland\",\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"gpu\": \"{0}\",\n", SystemInfo.graphicsDeviceName);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"screenWidth\": {0},\n", Screen.width);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"screenHeight\": {0},\n", Screen.height);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"frames\": {0},\n", n);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"measureSeconds\": {0:F2},\n", _measureSeconds);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"avgFps\": {0:F2},\n", avgFps);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"p95FrameMs\": {0:F3},\n", p95Ms);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"onePercentLowFps\": {0:F2},\n", onePctLow);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"over16_7msPercent\": {0:F3},\n", overPct);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"switchCount\": {0},\n", _switchCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"maxSwitchFrameMs\": {0:F3},\n", _maxSwitchFrameMs);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fallResetCount\": {0},\n", _fallResetCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"errorShaderCount\": {0},\n", _errorShaders.Count);
            sb.Append("  \"characterDwellSeconds\": {");
            int dIdx = 0;
            foreach (KeyValuePair<string, double> kv in _dwellSeconds)
            {
                if (dIdx++ > 0) sb.Append(", ");
                sb.AppendFormat(CultureInfo.InvariantCulture, "\"{0}\": {1:F2}", kv.Key, kv.Value);
            }
            sb.Append("},\n  \"screenshots\": [");
            for (int i = 0; i < _capturedShots.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(_capturedShots[i]).Append('"');
            }
            sb.Append("]\n}\n");
            File.WriteAllText(_outputPath, sb.ToString(), new UTF8Encoding(false));
        }

        private void RebindCombatActors()
        {
            if (_playerSpawner != null) _playerSpawner.VisualSpawned -= OnPlayerVisualSpawned;
            _mover = _expedition != null ? _expedition.CombatMover : _mover;
            _switcher = _expedition != null ? _expedition.CombatSwitcher : _switcher;
            _playerSpawner = _mover != null ? _mover.GetComponent<CharacterAvatarSpawner>() : null;
            if (_playerSpawner != null) _playerSpawner.VisualSpawned += OnPlayerVisualSpawned;
        }

        private static IEnumerator WaitUnscaled(float seconds)
        {
            float t = 0f;
            while (t < seconds) { yield return null; t += Time.unscaledDeltaTime; }
        }

        private static void TryParseFloat(string text, ref float target)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v > 0f) target = v;
        }
    }
}
