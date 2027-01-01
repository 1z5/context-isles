using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// Lightweight CLI-gated Metal self-check probe for Phase C1a (--c1a-selfcheck on MainIsland).
    /// </summary>
    public sealed class C1aSelfCheckProbe : MonoBehaviour
    {
        private const float TimeoutSeconds = 240f;
        private const float InviteChipWindowSeconds = 3.0f;

        private string _outDir, _telemetryPath, _tempSavePath;
        private Keyboard _kb;
        private Mouse _mouse;
        private MainIslandExpeditionController _expedition;
        private SimpleOrbitCameraRig _cam;
        private DailyPossessionController _pc;
        private DailyCompanionHudOverlay _dailyHud;
        private CombatHudController _hud;
        private IslandCharacterActor _ds, _cl;
        private CompanionActorBrain _dsBrain, _clBrain;
        private Camera _mainCam;

        private bool _sampling, _wasStrolling, _summaryWritten, _skipFrameTiming = true, _hasPrevYaw;
        private bool _firstSpaceGrounded, _firstSpaceBook, _afterAirGrounded;
        private int _shots, _strollSamples, _inViewSamples, _lagSamples, _sideFlips, _lastSide, _prevRescues;
        private int _movingAfterChip, _promptWhileMoving, _dodgeBefore, _dodgeAfter;
        private float _strollSec, _sinceInvite, _distSum, _minDist = float.PositiveInfinity, _maxDist, _lagSum;
        private float _maxYawDelta, _prevYaw, _startTime, _afterAirY, _afterAirGap = -1f;
        private readonly List<float> _frameMs = new List<float>(4096);
        private readonly Stopwatch _watch = new Stopwatch();
        private readonly StringBuilder _telemetry = new StringBuilder(8192);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--c1a-selfcheck") < 0) return;
            if (!string.Equals(SceneManager.GetActiveScene().name, "MainIsland", StringComparison.Ordinal)) return;
            GameObject go = new GameObject("C1aSelfCheckProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<C1aSelfCheckProbe>();
        }

        private void Awake()
        {
            _outDir = ParseOutDir(Environment.GetCommandLineArgs());
            Directory.CreateDirectory(_outDir);
            _telemetryPath = Path.Combine(_outDir, "telemetry.txt");
            _tempSavePath = Path.Combine(Application.temporaryCachePath, "c1a_selfcheck_save.json");
            if (File.Exists(_tempSavePath)) File.Delete(_tempSavePath);
            _expedition = FindAnyObjectByType<MainIslandExpeditionController>();
            if (_expedition != null) _expedition.OverrideSavePathForTest(_tempSavePath);
            _startTime = Time.realtimeSinceStartup;
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup - _startTime > TimeoutSeconds)
            {
                Debug.LogWarning("[C1aSelfCheck] Timeout; writing partial summary.");
                WriteSummary(); Application.Quit(0); return;
            }
            if (_watch.IsRunning && !_skipFrameTiming) _frameMs.Add((float)_watch.Elapsed.TotalMilliseconds);
            _skipFrameTiming = false;
            _watch.Restart();
            SampleStroll();
        }

        private IEnumerator Start()
        {
            Time.captureDeltaTime = 1f / 60f; Application.runInBackground = true;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _kb = InputSystem.AddDevice<Keyboard>("C1aSelfCheckKeyboard");
            _mouse = InputSystem.AddDevice<Mouse>("C1aSelfCheckMouse");
            _kb.MakeCurrent(); _mouse.MakeCurrent();

            yield return Hold(120);
            ResolveRefs();
            _telemetry.AppendLine("id\tt\tdsPos\tclPos\tflatDist\tlong\tlat\tdsGnd\tdsVy\tclGnd\tclVy\tactive\tstroll\tclRead\tclBook\tprompt\tdialogue\tdsResc\tclResc\tdodgeId");

            yield return Shot("01-spawn");
            yield return Tap(Key.Digit2, 36); yield return Shot("02-takeover");
            _cam.SetExternalOrbit(true, 22f, 7f, 2.7f); yield return Hold(22); yield return Shot("03-reading");
            yield return Tap(Key.Space, 10);
            _firstSpaceGrounded = _cl.Mover.IsGrounded; _firstSpaceBook = _cl.IsHoldingReadingPose;
            yield return Shot("04-first-space");

            yield return Tap(Key.Digit1, 30);
            _cam.SetExternalOrbit(true, 0f, 17f, 5f); yield return Hold(22);
            yield return Hold(53, Key.W, Key.D); yield return Hold(52, Key.W); yield return Hold(24); yield return Shot("05-approach");
            yield return Tap(Key.F, 32); yield return Shot("06-desk-chat");
            yield return Tap(Key.G, 18); _sampling = true; yield return Shot("07-invited");
            yield return Tap(Key.Digit2, 35); yield return Shot("08-switch");
            yield return HoldUntil(Key.D, () => _cl.transform.position.x > 8.45f, 230); yield return Hold(12);
            yield return HoldUntil(Key.W, () => _cl.transform.position.z >= -22f, 230); yield return Shot("09-porch");
            yield return HoldUntil(Key.W, () => _cl.transform.position.z >= -14.7f, 260); yield return Shot("10-downhill");
            yield return Hold(30); yield return Shot("11-stop-eyecontact");
            yield return Hold(240); _cam.SetExternalOrbit(true, 159f, 12f, 5.2f); yield return Hold(16); yield return Shot("12-stop-scenery");
            yield return Tap(Key.F, 22); yield return Shot("13-stroll-chat");

            yield return Tap(Key.Digit1, 32); _cam.SetExternalOrbit(true, 0f, 17f, 5f); yield return Hold(12);
            yield return HoldUntil(Key.W, () => _ds.transform.position.z >= -4f, 300); yield return Hold(25); yield return Shot("14-meadow");
            yield return Hold(40, Key.W); yield return Hold(20, Key.S); yield return Shot("15-reversal"); yield return Hold(20, Key.S);

            _dodgeBefore = _pc.PossessedActor.Mover.CurrentDodgeId;
            yield return Hold(55, Key.LeftShift);
            _mouse.MakeCurrent();
            InputSystem.QueueStateEvent(_mouse, new MouseState { buttons = 2 }); yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { buttons = 0 }); yield return Hold(4, Key.LeftShift);
            yield return Hold(40, Key.LeftShift, Key.W);
            _dodgeAfter = _pc.PossessedActor.Mover.CurrentDodgeId;
            yield return Shot("16-jog");
            yield return Tap(Key.G, 25); yield return Shot("17-dismiss");

            _sampling = false;
            _ds.Mover.TeleportTo(new Vector3(2f, 0.1f, 0f), Vector3.forward);
            _cl.TeleportQuietly(new Vector3(3.9f, 0.025f, 0f), Quaternion.identity);
            _cam.SetExternalOrbit(true, 177f, 10f, 5.5f); yield return Hold(35); yield return Shot("18-ground");
            yield return Tap(Key.Space, 13); yield return Tap(Key.Digit2, 120);
            _afterAirY = _ds.transform.position.y; _afterAirGrounded = _ds.Mover.IsGrounded;
            _afterAirGap = MeasureGroundGap(_ds.transform.position, _ds.transform);
            yield return Shot("19-after-air-switch");

            yield return Tap(Key.Digit1, 90);
            _ds.Mover.TeleportTo(new Vector3(9f, 4.1f, -15f), Vector3.forward);
            _cl.TeleportQuietly(new Vector3(9f, 2.32f, -11.45f), Quaternion.identity);
            _cam.SetExternalOrbit(true, 2f, 22f, 5.2f); yield return Hold(45); yield return Shot("20-slope-hint");
            yield return Tap(Key.F, 20); yield return Shot("21-slope-f");
            yield return Tap(Key.G, 25); yield return Shot("22-slope-g");

            _ds.Mover.TeleportTo(new Vector3(17.6f, 0.06f, -9f), Vector3.forward);
            _cl.TeleportQuietly(new Vector3(16.8f, 0.06f, -11f), Quaternion.identity);
            if (!_pc.IsCompanionStrollActive) _pc.InvitePartner(CharacterIds.Claude);
            _cam.SetExternalOrbit(true, 0f, 17f, 5f); yield return Hold(15);
            _hasPrevYaw = false; _sampling = true;
            yield return Hold(128, Key.W); yield return Shot("23-edge-walk");
            yield return Hold(120); yield return Shot("24-edge-stop");

            WriteSummary();
            Debug.Log($"[C1aSelfCheck] Done: shots={_shots} out={_outDir}");
            Application.Quit(0);
        }

        private void ResolveRefs()
        {
            if (_expedition == null) _expedition = FindAnyObjectByType<MainIslandExpeditionController>();
            if (_expedition != null) _expedition.OverrideSavePathForTest(_tempSavePath);
            _cam = FindAnyObjectByType<SimpleOrbitCameraRig>();
            _pc = FindAnyObjectByType<DailyPossessionController>();
            _dailyHud = FindAnyObjectByType<DailyCompanionHudOverlay>();
            _hud = FindAnyObjectByType<CombatHudController>();
            _ds = _pc.Registry.FindById(CharacterIds.DeepSeek); _cl = _pc.Registry.FindById(CharacterIds.Claude);
            _dsBrain = _ds.GetComponent<CompanionActorBrain>(); _clBrain = _cl.GetComponent<CompanionActorBrain>();
            _mainCam = Camera.main; _prevRescues = _dsBrain.RescueCount + _clBrain.RescueCount;
        }

        private void SampleStroll()
        {
            if (!_sampling || _pc == null || _ds == null || _cl == null) return;
            if (!_pc.IsCompanionStrollActive) { _wasStrolling = false; _hasPrevYaw = false; _lastSide = 0; return; }
            if (!_wasStrolling) { _wasStrolling = true; _sinceInvite = 0f; _hasPrevYaw = false; _lastSide = 0; }
            _strollSec += Time.deltaTime; _sinceInvite += Time.deltaTime;
            IslandCharacterActor leader = _pc.PossessedActor, partner = _pc.StrollingPartnerActor;
            if (leader == null || partner == null) return;

            ComputeOffsets(leader.transform, partner.transform.position, out float dist, out float longOff, out float latOff);
            _strollSamples++; _distSum += dist; if (dist < _minDist) _minDist = dist; if (dist > _maxDist) _maxDist = dist;
            if (_mainCam != null)
            {
                Vector3 vp = _mainCam.WorldToViewportPoint(partner.transform.position + Vector3.up * 0.9f);
                if (vp.z > 0f && vp.x >= 0.05f && vp.x <= 0.95f && vp.y >= 0.05f && vp.y <= 0.95f) _inViewSamples++;
            }
            float spd = leader.Mover != null ? leader.Mover.NormalizedSpeed : 0f;
            if (spd > 0.2f) { _lagSamples++; _lagSum += -longOff; }

            int totalRescues = _dsBrain.RescueCount + _clBrain.RescueCount;
            bool rescued = totalRescues != _prevRescues; _prevRescues = totalRescues;
            float yaw = partner.transform.eulerAngles.y;
            if (!rescued && _hasPrevYaw) _maxYawDelta = Mathf.Max(_maxYawDelta, Mathf.Abs(Mathf.DeltaAngle(_prevYaw, yaw)));
            _prevYaw = yaw; _hasPrevYaw = true;

            int side = latOff > 0.06f ? 1 : (latOff < -0.06f ? -1 : 0);
            if (side != 0 && _lastSide != 0 && side != _lastSide) _sideFlips++;
            if (side != 0) _lastSide = side;

            if (_sinceInvite >= InviteChipWindowSeconds && spd > 0.2f
                && (_hud == null || !_hud.IsCampDialogueActive) && (_dailyHud == null || !_dailyHud.IsShowingTidePrompt))
            {
                _movingAfterChip++;
                if (_dailyHud != null && !string.IsNullOrEmpty(_dailyHud.LastPromptText)) _promptWhileMoving++;
            }
        }

        private IEnumerator Shot(string id)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_outDir, id + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            _skipFrameTiming = true; _shots++;

            IslandCharacterActor leader = _pc.PossessedActor, partner = ReferenceEquals(leader, _ds) ? _cl : _ds;
            ComputeOffsets(leader.transform, partner.transform.position, out float dist, out float longOff, out float latOff);
            string prompt = (_dailyHud != null ? _dailyHud.LastPromptText : string.Empty).Replace('\n', ' ');
            string dlg = (_hud != null && _hud.ActiveDialogue != null ? _hud.ActiveDialogue.Text : string.Empty).Replace('\n', ' ');
            _telemetry.AppendFormat(CultureInfo.InvariantCulture,
                "{0}\t{1:F2}\t{2}\t{3}\t{4:F2}\t{5:F2}\t{6:F2}\t{7}\t{8:F2}\t{9}\t{10:F2}\t{11}\t{12}\t{13}\t{14}\t{15}\t{16}\t{17}\t{18}\t{19}\n",
                id, Time.time, _ds.transform.position, _cl.transform.position, dist, longOff, latOff,
                _ds.Mover.IsGrounded, _ds.Mover.VerticalVelocity, _cl.Mover.IsGrounded, _cl.Mover.VerticalVelocity,
                _pc.PossessedCharacterId, _pc.IsCompanionStrollActive, _cl.IsHoldingReadingPose,
                _cl.PerformanceDirector != null && _cl.PerformanceDirector.HasBookProp, prompt, dlg,
                _dsBrain.RescueCount, _clBrain.RescueCount, leader.Mover.CurrentDodgeId);
        }

        private void WriteSummary()
        {
            if (_summaryWritten) return; _summaryWritten = true;
            File.WriteAllText(_telemetryPath, _telemetry.ToString(), Encoding.UTF8);
            _frameMs.Sort();
            float avg = 0f; for (int i = 0; i < _frameMs.Count; i++) avg += _frameMs[i];
            if (_frameMs.Count > 0) avg /= _frameMs.Count;
            float p95 = _frameMs.Count > 0 ? _frameMs[Mathf.Clamp((int)(_frameMs.Count * 0.95f), 0, _frameMs.Count - 1)] : 0f;
            int rescues = (_dsBrain != null ? _dsBrain.RescueCount : 0) + (_clBrain != null ? _clBrain.RescueCount : 0);
            string json = string.Format(CultureInfo.InvariantCulture,
                "{{\n  \"shots\": {0}, \"strollSamples\": {1}, \"inViewportRatio\": {2:F4},\n" +
                "  \"meanDist\": {3:F3}, \"minDist\": {4:F3}, \"maxDist\": {5:F3},\n" +
                "  \"meanLag\": {6:F3}, \"maxYawDeltaDeg\": {7:F2}, \"sideFlipsPer10s\": {8:F2},\n" +
                "  \"promptWhileMovingRatio\": {9:F4}, \"movingAfterChipFrames\": {10}, \"totalRescues\": {11},\n" +
                "  \"avgFrameMs\": {12:F2}, \"p95FrameMs\": {13:F2},\n" +
                "  \"firstSpaceGrounded\": {14}, \"firstSpaceHoldingBook\": {15},\n" +
                "  \"afterAirSwitchY\": {16:F3}, \"afterAirSwitchGrounded\": {17}, \"afterAirSwitchGroundGap\": {18:F3},\n" +
                "  \"dodgeIdDelta\": {19}\n}}\n",
                _shots, _strollSamples, _strollSamples > 0 ? (float)_inViewSamples / _strollSamples : 0f,
                _strollSamples > 0 ? _distSum / _strollSamples : 0f, float.IsInfinity(_minDist) ? 0f : _minDist, _maxDist,
                _lagSamples > 0 ? _lagSum / _lagSamples : 0f, _maxYawDelta,
                _strollSec > 0.1f ? _sideFlips / (_strollSec / 10f) : 0f,
                _movingAfterChip > 0 ? (float)_promptWhileMoving / _movingAfterChip : 0f,
                _movingAfterChip, rescues, avg, p95,
                _firstSpaceGrounded ? "true" : "false", _firstSpaceBook ? "true" : "false",
                _afterAirY, _afterAirGrounded ? "true" : "false", _afterAirGap, _dodgeAfter - _dodgeBefore);
            File.WriteAllText(Path.Combine(_outDir, "summary.json"), json, Encoding.UTF8);
        }

        private void OnApplicationQuit() => WriteSummary();
        private void SetKeys(params Key[] keys) { _kb.MakeCurrent(); InputSystem.QueueStateEvent(_kb, new KeyboardState(keys)); }
        private IEnumerator Hold(int frames, params Key[] keys) { SetKeys(keys); for (int i = 0; i < frames; i++) yield return null; }
        private IEnumerator Tap(Key key, int waitAfter = 3) { yield return Hold(1, key); yield return Hold(waitAfter); }
        private IEnumerator HoldUntil(Key key, Func<bool> stop, int maxFrames)
        { SetKeys(key); for (int i = 0; i < maxFrames && !stop(); i++) yield return null; SetKeys(); }

        private static void ComputeOffsets(Transform leader, Vector3 pos, out float dist, out float longOff, out float latOff)
        {
            Vector3 d = pos - leader.position; d.y = 0f; dist = d.magnitude;
            Vector3 fwd = leader.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            longOff = Vector3.Dot(d, fwd); latOff = Vector3.Dot(d, Vector3.Cross(Vector3.up, fwd).normalized);
        }

        private static float MeasureGroundGap(Vector3 pos, Transform self)
        {
            RaycastHit[] hits = Physics.RaycastAll(pos + Vector3.up * 0.5f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            for (int i = 0; i < hits.Length; i++)
                if (hits[i].collider != null && !hits[i].collider.transform.IsChildOf(self) && hits[i].distance < best) best = hits[i].distance;
            return float.IsInfinity(best) ? -1f : (pos.y - (pos.y + 0.5f - best));
        }

        private static string ParseOutDir(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
                if (args[i].StartsWith("--selfcheck-out=", StringComparison.Ordinal)) return args[i].Substring("--selfcheck-out=".Length);
            return Path.Combine(Application.temporaryCachePath, "selfcheck");
        }
    }
}
