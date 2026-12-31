using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// CLI-only (`--m310-capture-dir=...`) capture harness for M3.10a verification:
    /// - Isolates every clip via fresh `SceneManager.LoadSceneAsync("MainIsland", Single)` (zero Mod Draft / UI pause leak).
    /// - Triggers Summit first-entry engagement before pausing Boss AI so exact distances (9.00/5.85/2.20/6.15m) hold.
    /// - Supports `--m310-clip=<all|realtime|hud|clean|60hz|hud1440|hud1920>` with true 60Hz `samples.csv`,
    ///   key frame PNG stills, HUD truncation checks (1440x810 & 1920x1080), and synchronized `.audio_events.json` + WAV export.
    /// Completely inert in normal play.
    /// </summary>
    public sealed class M310CaptureHarness : MonoBehaviour
    {
        private const int TargetWidth = 1280;
        private const int TargetHeight = 720;
        private const string MainIslandSceneName = "MainIsland";

        private string _outputDir;
        private string _mode = "combat";
        private string _clipSelection = "all";
        private int _cliScreenWidth;
        private int _cliScreenHeight;
        private float _backingScale = 1f;
        private bool _wavsExported;

        private MainIslandExpeditionController _expedition;
        private CombatEncounterController _encounter;
        private ThirdPersonMover _mover;
        private PartyCharacterSwitcher _switcher;
        private SimpleOrbitCameraRig _cameraRig;
        private Camera _mainCam;
        private CombatHudController _combatHud;
        private ExpeditionHudOverlay _expeditionHud;
        private CombatAudioCuePlayer _audioPlayer;
        private CombatEventBus _eventBus;
        private Keyboard _virtualKeyboard;
        private InputSettings.BackgroundBehavior _origBgBehavior;

        private readonly M310CaptureCameraHelper _cameraHelper = new M310CaptureCameraHelper();
        private M310dComparisonCapture _m310dRunner;

        private M310RgbaClipRecorder _activeRecorder;
        private bool _realtimePumpActive;
        private bool _captureAudioForRecorder;
        private int _realtimeFrameCounter;

        private int _frameDamageSum;
        private int _clipTotalDamage;
        private bool _clipEverPaused;
        private bool _clipEverModDraft;
        private bool? _clipCampNpcInteractActive;
        private bool? _clipCampChatViaVirtualF;
        private string _clipCampChatSpeakerId;
        private string _clipCampChatText;
        private bool? _clipTideAnchorInteractActive;
        private bool? _clipTideLaunchedViaVirtualF;
        private bool? _clipMeadowWaveCleared;
        private bool? _clipModDraftSelected;
        private bool? _clipEverHitDuringLookback;
        private bool? _clipBustVisibleDuringChat;
        private bool? _clipBustDismissedOnMoveOrTurn;
        private float? _clipBustAspectRatioDelta;
        private bool? _clipLiveCampChatAudioHeard;
        private bool? _clipSameFrameReleaseWFVisibleAfterHalfSec;
        private bool _anyM310cAssertionFailed;
        private DialogueLine _lastDialogueLine;
        private readonly List<string> _frameAudioEvents = new List<string>(8);
        private readonly StringBuilder _csvBuilder = new StringBuilder(16384);

        internal string OutputDir => _outputDir;
        internal M310CaptureCameraHelper CameraHelper => _cameraHelper;
        internal MainIslandExpeditionController Expedition => _expedition;
        internal CombatEncounterController Encounter => _encounter;
        internal CombatHudController CombatHud => _combatHud;
        internal ExpeditionHudOverlay ExpeditionHud => _expeditionHud;
        internal CombatEventBus EventBus => _eventBus;
        internal PartyCharacterSwitcher Switcher => _switcher;
        internal ThirdPersonMover Mover => _mover;
        internal int CurrentClipAudioEventCount => _activeRecorder != null ? _activeRecorder.AudioEventCount : 0;

        internal void RecordM310dBustMetrics(bool visible, float? aspectDelta)
        {
            _clipBustVisibleDuringChat = visible;
            _clipBustAspectRatioDelta = aspectDelta;
        }

        internal void RecordM310dBustDismissed(bool dismissed) => _clipBustDismissedOnMoveOrTurn = dismissed;
        internal void RecordM310dLiveCampAudio(bool heard) => _clipLiveCampChatAudioHeard = heard;
        internal void RecordM310dSameFrameWF(bool visibleAfterHalfSec) => _clipSameFrameReleaseWFVisibleAfterHalfSec = visibleAfterHalfSec;

        internal void FlagAssertionFailure(string message)
        {
            _anyM310cAssertionFailed = true;
            Debug.LogError("[ContextIsles M310Capture] " + message);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapIfRequested()
        {
            string[] args = Environment.GetCommandLineArgs();
            string outDir = null;
            string mode = "combat";
            string clip = "all";
            int cliW = 0, cliH = 0;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("--m310-capture-dir=", StringComparison.OrdinalIgnoreCase))
                    outDir = a.Substring("--m310-capture-dir=".Length);
                else if (a.StartsWith("--m310-mode=", StringComparison.OrdinalIgnoreCase))
                    mode = a.Substring("--m310-mode=".Length).ToLowerInvariant();
                else if (a.StartsWith("--m310-clip=", StringComparison.OrdinalIgnoreCase))
                    clip = a.Substring("--m310-clip=".Length).ToLowerInvariant();
                else if (string.Equals(a, "-screen-width", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cliW);
                else if (string.Equals(a, "-screen-height", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cliH);
            }

            if (string.IsNullOrEmpty(outDir)) return;

            var go = new GameObject("M310CaptureHarness");
            DontDestroyOnLoad(go);
            M310CaptureHarness harness = go.AddComponent<M310CaptureHarness>();
            harness._outputDir = outDir;
            harness._mode = mode;
            harness._clipSelection = clip;
            harness._cliScreenWidth = cliW;
            harness._cliScreenHeight = cliH;
        }

        private void Start()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            _origBgBehavior = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _m310dRunner = new M310dComparisonCapture(this);
            EnsureVirtualKeyboard();
            Directory.CreateDirectory(_outputDir);
            StartCoroutine(RunPipeline());
        }

        private void OnDestroy()
        {
            UnsubscribeSceneEvents();
            Time.captureDeltaTime = 0f;
            if (_virtualKeyboard != null && _virtualKeyboard.added)
            {
                InputSystem.QueueStateEvent(_virtualKeyboard, new KeyboardState());
                InputSystem.RemoveDevice(_virtualKeyboard);
                _virtualKeyboard = null;
            }
            InputSystem.settings.backgroundBehavior = _origBgBehavior;
            if (_activeRecorder != null)
            {
                _activeRecorder.Dispose();
                _activeRecorder = null;
            }
        }

        private IEnumerator RunPipeline()
        {
            yield return CalibrateBackingScale();
            StartCoroutine(RealtimeRecordPump());

            bool runAll = _clipSelection == "all";
            bool runM310b = _clipSelection == "m310b";
            bool runM310c = _clipSelection == "m310c";
            bool runM310d1 = _clipSelection == "m310d1";
            bool runM310d1Screens = _clipSelection == "m310d1-screens";
            bool runM310d1Returns = _clipSelection == "m310d1-returns";
            bool run60Hz = runAll || _clipSelection == "60hz";
            bool runHud = runAll || _clipSelection == "realtime" || _clipSelection == "hud";
            bool runClean = runAll || _clipSelection == "realtime" || _clipSelection == "clean";
            bool runHud1280 = runAll || _clipSelection == "60hz" || _clipSelection == "hud1280";
            bool runHud1440 = runAll || _clipSelection == "60hz" || _clipSelection == "hud1440";
            bool runHud1920 = runAll || _clipSelection == "60hz" || _clipSelection == "hud1920";

            if (runM310b)
            {
                yield return SetPixelResolution(TargetWidth, TargetHeight);
                yield return RunM310bVerificationCapture();
            }

            if (runM310c)
            {
                yield return SetPixelResolution(TargetWidth, TargetHeight);
                yield return RunM310cVerificationCapture();
            }

            if (runM310d1)
            {
                yield return SetPixelResolution(TargetWidth, TargetHeight);
                yield return _m310dRunner.RunAllM310d1Captures();
            }

            if (runM310d1Screens)
            {
                yield return _m310dRunner.RunMultiResAndUiStills(_cliScreenWidth, _cliScreenHeight);
            }

            if (runM310d1Returns)
            {
                yield return _m310dRunner.RunReturnPathStills(_cliScreenWidth, _cliScreenHeight);
            }

            if (_mode == "baseline" && runAll)
            {
                yield return SetPixelResolution(TargetWidth, TargetHeight);
                yield return LoadFreshMainIslandAsync("baseline_world", startTide: false);
                yield return CaptureWorldBaselineStills();
                yield return LoadFreshMainIslandAsync("baseline_walk", startTide: false);
                yield return RecordRealtimeClip("m39_camp_to_meadow_baseline", RunCampToMeadowWalk(), hudOn: true);
            }

            if (run60Hz)
            {
                yield return SetPixelResolution(TargetWidth, TargetHeight);
                yield return Run60HzDeterministicCapture();
            }

            if (runHud)
            {
                yield return SetPixelResolution(TargetWidth, TargetHeight);
                yield return LoadFreshMainIslandAsync("realtime_hud");
                yield return EngageSummitOnceAndPauseBoss();
                yield return RecordRealtimeClip(
                    "combat_showcase_realtime",
                    RunRealtimeCombatBeats(includeMeadowBeat: true, saveStills: true, hudOn: true),
                    hudOn: true);
            }

            if (runClean)
            {
                yield return SetPixelResolution(TargetWidth, TargetHeight);
                yield return LoadFreshMainIslandAsync("realtime_clean");
                yield return EngageSummitOnceAndPauseBoss();
                yield return RecordRealtimeClip(
                    "combat_clean_no_numbers_realtime",
                    RunRealtimeCombatBeats(includeMeadowBeat: false, saveStills: false, hudOn: false),
                    hudOn: false);
            }

            if (runHud1280)
            {
                yield return CaptureHudPromptStills1280();
            }

            if (runHud1440)
            {
                yield return CaptureHudBannerAtResolution(1440, 810, "hud_1440x810.png");
            }

            if (runHud1920)
            {
                yield return CaptureHudBannerAtResolution(1920, 1080, "hud_1920x1080.png");
            }

            Time.captureDeltaTime = 0f;
            SetHudEnabled(true);
            RestoreOrbitCamera();
            if (_anyM310cAssertionFailed)
            {
                Debug.LogError($"[ContextIsles M310Capture] FAILED one or more strict M3.10c real-input assertions! Mode='{_mode}' Clip='{_clipSelection}' Output='{_outputDir}'");
                Application.Quit(4);
                yield break;
            }
            Debug.Log($"[ContextIsles M310Capture] Done! Mode='{_mode}' Clip='{_clipSelection}' Output='{_outputDir}'");
            Application.Quit(0);
        }

        // ==================== True 60Hz Deterministic Capture ====================

        private IEnumerator Run60HzDeterministicCapture()
        {
            yield return LoadFreshMainIslandAsync("60hz");
            yield return EngageSummitOnceAndPauseBoss();

            _csvBuilder.Clear();
            _csvBuilder.Append("sample,frame_60Hz,elapsed_ms,character,action,center_distance_m,boss_hp,damage_in_frame,audio_events,is_paused,mod_draft_open\n");

            Time.captureDeltaTime = 1f / 60f;
            _realtimePumpActive = false;
            SetHudEnabled(true);
            _cameraRig.ScreenShakeEnabled = true;

            _clipTotalDamage = 0;
            _clipEverPaused = false;
            _clipEverModDraft = false;

            var recorder = new M310RgbaClipRecorder(_outputDir, "combat_60hz_deterministic", captureEveryNFrames: 1, explicitFps: 60);
            _activeRecorder = recorder;
            recorder.Start();

            Vector3 bossPos = _encounter.Boss.transform.position;

            // Beat 1: DeepSeek 9.00m ranged 3-hit combo (f07 pre-impact, f08 impact, f12 post-impact).
            yield return PrepareSummitBeat60Hz(characterIndex: 0, distanceMeters: 9.00f,
                bossPos + new Vector3(-6.2f, 3.6f, -2.5f), bossPos + new Vector3(0f, 1.55f, -4.5f));
            yield return Run60HzBeatFrames(
                "deepseek_9m",
                totalFrames: 96,
                distRefPos: bossPos,
                recordBossHp: true,
                attackFrames: new Dictionary<int, string> { { 0, "attack_hit1" }, { 30, "attack_hit2" }, { 60, "attack_hit3" } },
                stillFrames: new Dictionary<int, string>
                {
                    { 7, "deepseek_9m_f07.png" },
                    { 8, "deepseek_9m_f08.png" },
                    { 12, "deepseek_9m_f12.png" }
                });

            // Beat 2: Claude 5.85m lunge + Option C flying crescent 3-hit combo (f04..f08 stills).
            yield return PrepareSummitBeat60Hz(characterIndex: 1, distanceMeters: 5.85f,
                bossPos + new Vector3(-6.8f, 3.0f, -3.4f), bossPos + new Vector3(0f, 1.5f, -2.8f));
            yield return Run60HzBeatFrames(
                "claude_585m",
                totalFrames: 96,
                distRefPos: bossPos,
                recordBossHp: true,
                attackFrames: new Dictionary<int, string> { { 0, "attack_hit1" }, { 30, "attack_hit2" }, { 60, "attack_hit3" } },
                stillFrames: new Dictionary<int, string>
                {
                    { 4, "claude_585m_f04.png" },
                    { 5, "claude_585m_f05.png" },
                    { 6, "claude_585m_f06.png" },
                    { 7, "claude_585m_f07.png" },
                    { 8, "claude_585m_f08.png" }
                });

            // Beat 3: Claude 2.20m close 3-hit combo (impact frames 7, 31, 57).
            yield return PrepareSummitBeat60Hz(characterIndex: 1, distanceMeters: 2.20f,
                bossPos + new Vector3(-4.8f, 2.4f, -2.8f), bossPos + new Vector3(0f, 1.4f, -1.1f));
            yield return Run60HzBeatFrames(
                "claude_22m",
                totalFrames: 90,
                distRefPos: bossPos,
                recordBossHp: true,
                attackFrames: new Dictionary<int, string> { { 0, "attack_hit1" }, { 24, "attack_hit2" }, { 48, "attack_hit3" } },
                stillFrames: new Dictionary<int, string>
                {
                    { 7, "claude_22m_combo1.png" },
                    { 31, "claude_22m_combo2.png" },
                    { 57, "claude_22m_combo3.png" }
                });

            // Beat 4: Claude 6.15m out-of-range whiff (zero hit sparks, zero crescent, zero damage).
            yield return PrepareSummitBeat60Hz(characterIndex: 1, distanceMeters: 6.15f,
                bossPos + new Vector3(-6.8f, 3.0f, -3.4f), bossPos + new Vector3(0f, 1.5f, -2.8f));
            int bossHpBeforeWhiff = _encounter.Boss.CurrentHp;
            yield return Run60HzBeatFrames(
                "claude_615m_whiff",
                totalFrames: 36,
                distRefPos: bossPos,
                recordBossHp: true,
                attackFrames: new Dictionary<int, string> { { 0, "attack_whiff" } },
                stillFrames: new Dictionary<int, string> { { 7, "claude_615m_whiff.png" } });
            if (_encounter.Boss.CurrentHp != bossHpBeforeWhiff)
            {
                Debug.LogError($"[ContextIsles M310Capture] 6.15m whiff dealt unexpected damage! hp={_encounter.Boss.CurrentHp}");
            }

            // Beat 5: Meadow Slime404 stylized toon lighting + soft ground shadow + directional hit squash.
            IslandEnemyAgent slime = FindFirstAliveSlime();
            if (slime != null)
            {
                _encounter.SoftResetCombatState();
                if (_combatHud != null)
                {
                    _combatHud.ClearFloatingDamageNumbers();
                    _combatHud.ConfigureVisibility(bossBarVisible: false, showF8Badge: false, compactModeForIsland: true, combatClusterVisible: true);
                }
                _encounter.Boss.ResetEncounter();
                _encounter.Boss.SetSleeping(true);
                _encounter.Boss.PauseAiForTest(true);
                if (_switcher != null) _switcher.SwitchToIndex(1);
                Vector3 slimePos = slime.Position;
                _mover.TeleportTo(slimePos + new Vector3(0f, 0.08f, -2.10f), Vector3.forward);
                SetFixedCamera(slimePos + new Vector3(-2.5f, 1.45f, -2.2f), slimePos + new Vector3(0f, 0.55f, -0.35f));
                for (int s = 0; s < 4; s++) yield return null;
                // Re-anchor right before strike so live slime AI does not drift out of frame.
                slimePos = slime.Position;
                _mover.TeleportTo(slimePos + new Vector3(0f, 0.08f, -2.05f), Vector3.forward);
                SetFixedCamera(slimePos + new Vector3(-2.5f, 1.45f, -2.2f), slimePos + new Vector3(0f, 0.55f, -0.35f));
                yield return Run60HzBeatFrames(
                    "meadow_slime",
                    totalFrames: 30,
                    distRefPos: slime.Position,
                    recordBossHp: false,
                    attackFrames: new Dictionary<int, string> { { 0, "attack_slime_hit" } },
                    stillFrames: new Dictionary<int, string> { { 8, "meadow_slime_toon_hit.png" } });
            }

            recorder.StopAndFlush();
            WriteClipVerificationJson("combat_60hz_deterministic", hudOn: true, recorder);
            recorder.Dispose();
            _activeRecorder = null;
            Time.captureDeltaTime = 0f;

            string csvPath = Path.Combine(_outputDir, "samples.csv");
            File.WriteAllText(csvPath, _csvBuilder.ToString(), new UTF8Encoding(false));
            Debug.Log($"[ContextIsles M310Capture] Saved 60Hz CSV '{csvPath}' (totalDamage={_clipTotalDamage}, paused={_clipEverPaused}, modDraft={_clipEverModDraft})");
        }

        private IEnumerator PrepareSummitBeat60Hz(int characterIndex, float distanceMeters, Vector3 camPos, Vector3 lookAt)
        {
            ResetBossAtSummit();
            if (_switcher != null) _switcher.SwitchToIndex(characterIndex);
            Vector3 bossPos = _encounter.Boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -distanceMeters), Vector3.forward);
            SetFixedCamera(camPos, lookAt);
            for (int i = 0; i < 6; i++) yield return null;

            // Verify Boss remained paused & exact starting distance holds before frame 0.
            AssertCleanSummitStrikePreconditions(distanceMeters);
            _frameDamageSum = 0;
            _frameAudioEvents.Clear();
        }

        private IEnumerator Run60HzBeatFrames(
            string sampleName,
            int totalFrames,
            Vector3 distRefPos,
            bool recordBossHp,
            Dictionary<int, string> attackFrames,
            Dictionary<int, string> stillFrames)
        {
            _captureAudioForRecorder = true;
            try
            {
                for (int f = 0; f < totalFrames; f++)
                {
                    yield return null; // Frame f's Update() just finished.

                    string action = string.Empty;
                    if (attackFrames != null && attackFrames.TryGetValue(f, out string attackAction))
                    {
                        bool started = _encounter.TriggerNormalAttack();
                        action = started ? attackAction : (attackAction + "_rejected");
                    }

                    yield return new WaitForEndOfFrame(); // LateUpdate + Render completed for Frame f.

                    if (_encounter.IsInputPausedForUi) _clipEverPaused = true;
                    if (_expedition.IsModDraftOpen) _clipEverModDraft = true;
                    if (string.IsNullOrEmpty(action))
                    {
                        action = _frameDamageSum > 0 ? "impact" : (_encounter.HasPendingNormalStrike ? "pending" : "idle");
                    }

                    float elapsedMs = f * (1000f / 60f);
                    float centerDist = FlatDist(_mover.transform.position, distRefPos);
                    int bossHp = recordBossHp && _encounter.Boss != null ? _encounter.Boss.CurrentHp : -1;
                    string audioJoined = _frameAudioEvents.Count > 0 ? string.Join("|", _frameAudioEvents) : string.Empty;

                    _csvBuilder.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "{0},{1},{2:F2},{3},{4},{5:F4},{6},{7},{8},{9},{10}\n",
                        sampleName,
                        f,
                        elapsedMs,
                        _encounter.ActiveCharacterId,
                        action,
                        centerDist,
                        bossHp >= 0 ? bossHp.ToString(CultureInfo.InvariantCulture) : string.Empty,
                        _frameDamageSum > 0 ? _frameDamageSum.ToString(CultureInfo.InvariantCulture) : string.Empty,
                        audioJoined,
                        _encounter.IsInputPausedForUi,
                        _expedition.IsModDraftOpen);

                    string stillPath = null;
                    if (stillFrames != null && stillFrames.TryGetValue(f, out string stillName))
                    {
                        stillPath = Path.Combine(_outputDir, stillName);
                        Debug.Log($"[ContextIsles M310Capture] Saved 60Hz still: {stillName} (sample={sampleName}, f={f}, dmg={_frameDamageSum}, bossHp={bossHp})");
                    }

                    if (_activeRecorder != null && _activeRecorder.IsRecording)
                    {
                        _activeRecorder.CaptureEndOfFrame(stillPath);
                    }

                    _frameDamageSum = 0;
                    _frameAudioEvents.Clear();
                }
            }
            finally
            {
                _captureAudioForRecorder = false;
            }
        }

        // ==================== Real-Time 1.0x Continuous Video Mode ====================

        private IEnumerator RunRealtimeCombatBeats(bool includeMeadowBeat, bool saveStills, bool hudOn)
        {
            SetHudEnabled(hudOn);
            _cameraRig.ScreenShakeEnabled = hudOn;
            Vector3 bossPos = _encounter.Boss.transform.position;

            // Beat A: DeepSeek 9.00m ranged 3-hit (never call SaveStill inline during realtime recording — queue deferred still instead).
            ResetBossAtSummit();
            if (_switcher != null) _switcher.SwitchToIndex(0);
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -9.00f), Vector3.forward);
            SetFixedCamera(bossPos + new Vector3(-6.2f, 3.6f, -2.5f), bossPos + new Vector3(0f, 1.55f, -4.5f));
            yield return WaitReal(0.25f);
            AssertCleanSummitStrikePreconditions(9.00f);
            _encounter.TriggerNormalAttack();
            if (saveStills) { yield return WaitReal(0.135f); QueueDeferredStill("combat_deepseek_9m_side.png"); yield return WaitReal(0.35f); }
            else { yield return WaitReal(0.48f); }
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.48f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.75f);

            if (saveStills)
            {
                ResetBossAtSummit();
                _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -9.00f), Vector3.forward);
                _cameraRig.enabled = true;
                _cameraRig.SetExternalOrbit(true, 12f, 16f, 6.2f);
                yield return WaitReal(0.20f);
                AssertCleanSummitStrikePreconditions(9.00f);
                _encounter.TriggerNormalAttack();
                yield return WaitReal(0.135f);
                QueueDeferredStill("combat_deepseek_9m_normal.png");
                yield return WaitReal(0.35f);
            }

            // Beat B: Claude 5.85m lunge + flying crescent 3-hit.
            ResetBossAtSummit();
            if (_switcher != null) _switcher.SwitchToIndex(1);
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -5.85f), Vector3.forward);
            SetFixedCamera(bossPos + new Vector3(-6.8f, 3.0f, -3.4f), bossPos + new Vector3(0f, 1.5f, -2.8f));
            yield return WaitReal(0.25f);
            AssertCleanSummitStrikePreconditions(5.85f);
            _encounter.TriggerNormalAttack();
            if (saveStills) { yield return WaitReal(0.125f); QueueDeferredStill("combat_claude_585m_side.png"); yield return WaitReal(0.35f); }
            else { yield return WaitReal(0.48f); }
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.45f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.80f);

            // Beat C: Claude 2.20m close 3-hit combo.
            ResetBossAtSummit();
            if (_switcher != null) _switcher.SwitchToIndex(1);
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -2.20f), Vector3.forward);
            SetFixedCamera(bossPos + new Vector3(-4.8f, 2.4f, -2.8f), bossPos + new Vector3(0f, 1.4f, -1.1f));
            yield return WaitReal(0.25f);
            AssertCleanSummitStrikePreconditions(2.20f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.38f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.38f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.80f);

            // Beat D: Claude 6.15m out-of-range whiff.
            ResetBossAtSummit();
            if (_switcher != null) _switcher.SwitchToIndex(1);
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -6.15f), Vector3.forward);
            SetFixedCamera(bossPos + new Vector3(-6.8f, 3.0f, -3.4f), bossPos + new Vector3(0f, 1.5f, -2.8f));
            yield return WaitReal(0.25f);
            AssertCleanSummitStrikePreconditions(6.15f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.90f);

            if (!includeMeadowBeat) yield break;

            // Beat E: Regular gameplay orbit-camera Golden Handoff at Summit Boss (showcases swirling ChargeOrb,
            // Golden Window transition, hollow timing ring, Cue_GoldenHandoff, and hollow golden shockwaves).
            ResetBossAtSummit();
            if (_switcher != null) _switcher.SwitchToIndex(0);
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -7.2f), Vector3.forward);
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, 12f, 16f, 6.2f);
            _encounter.Boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 4.0f);
            yield return WaitReal(0.25f);
            _encounter.ExecuteSkillE(EffortTier.Medium);
            yield return WaitUntilChargeOrbGoldenWindow(0.74f, 3.8f);
            if (saveStills)
            {
                // Queue deferred still from this frame's RGBA buffer (zero WaitForEndOfFrame / PNG hitch),
                // then advance exactly 1 Update frame so ExecuteHandoffR() fires during next frame's Update phase
                // and shares the exact frame timestamp with the rendered swap & HP drop!
                QueueDeferredStill("combat_golden_orb_ready.png");
                yield return null;
            }
            _encounter.ExecuteHandoffR();
            yield return WaitReal(0.35f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.38f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.65f);

            // Beat F: Clean Data Ruins Elite beat (Boss sleeping & Boss HUD bar hidden — no Summit 5400 HP bar in Ruins).
            _encounter.SoftResetCombatState();
            _encounter.Boss.ResetEncounter();
            _encounter.Boss.SetSleeping(true);
            _encounter.Boss.PauseAiForTest(true);
            if (_combatHud != null)
            {
                _combatHud.ClearFloatingDamageNumbers();
                _combatHud.ConfigureVisibility(bossBarVisible: false, showF8Badge: false, compactModeForIsland: true, combatClusterVisible: true);
            }
            if (_switcher != null) _switcher.SwitchToIndex(0);
            IslandEnemyAgent liveTarget = FindFirstAliveEnemy(IslandEnemyKind.RuinElite);
            Vector3 liveStartPos = liveTarget != null
                ? liveTarget.Position + new Vector3(0f, 0.08f, -6.5f)
                : new Vector3(0f, 0.08f, -7.2f);
            _mover.TeleportTo(liveStartPos, Vector3.forward);
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, 14f, 18f, 5.8f);
            yield return WaitReal(0.30f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.42f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.42f);
            _encounter.ExecuteSkillE(EffortTier.Medium);
            yield return WaitUntilChargeOrbGoldenWindow(0.74f, 3.8f);
            _encounter.ExecuteHandoffR();
            yield return WaitReal(0.40f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.38f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.38f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.75f);
        }

        // ==================== HUD Verification Stills (1280x720, 1440x810, 1920x1080) ====================

        private IEnumerator CaptureHudPromptStills1280()
        {
            yield return SetPixelResolution(TargetWidth, TargetHeight);

            // 1. Claude active, no orb, Boss Gold Charge -> top & bottom must both show [1] 切蓝鲸娘.
            yield return LoadFreshMainIslandAsync("hud1280_claude_gold");
            yield return EngageSummitOnceAndPauseBoss();
            SetHudEnabled(true);
            if (_switcher != null) _switcher.SwitchToIndex(1);
            Vector3 bossPos = _encounter.Boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -7.0f), Vector3.forward);
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, 12f, 16f, 6.2f);
            _encounter.Boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 2.8f);
            for (int i = 0; i < 4; i++) yield return null;
            yield return SaveStill("hud_claude_gold_prompt_1280x720.png");
            if (_combatHud != null)
            {
                CombatPromptOutput p = _combatHud.ResolveCurrentCombatPrompt();
                Debug.Log($"[ContextIsles M310Capture] hud_claude_gold_prompt_1280x720: top='{p.TopActionText}' bottom='{p.BottomActionText}'");
            }

            // 2. Boss OverloadBreak @ 55 Token -> top bar must NOT recommend [Q].
            ResetBossAtSummit();
            if (_switcher != null) _switcher.SwitchToIndex(1);
            _encounter.TokenPool.ResetToBaseline();
            _encounter.TokenPool.GainFromNormalSwing(1); // 50 -> 55 Token (< 60)
            _encounter.Boss.ForceTelegraphForTest(BossCombatState.Broken, 4.8f);
            for (int i = 0; i < 4; i++) yield return null;
            yield return SaveStill("hud_broken_55token_1280x720.png");
            if (_combatHud != null)
            {
                CombatPromptOutput p = _combatHud.ResolveCurrentCombatPrompt();
                Debug.Log($"[ContextIsles M310Capture] hud_broken_55token_1280x720: token={_encounter.TokenPool.Current} top='{p.TopActionText}'");
            }

            // 3. Data Ruins Elite Gold Charge (fresh scene, Boss NOT engaged -> no Summit 5400 bar, unclipped overhead tag).
            yield return LoadFreshMainIslandAsync("hud1280_elite");
            SetHudEnabled(true);
            IslandEnemyAgent elite = FindFirstAliveEnemy(IslandEnemyKind.RuinElite);
            if (elite != null)
            {
                if (_switcher != null) _switcher.SwitchToIndex(0);
                _mover.TeleportTo(elite.Position + new Vector3(0f, 0.08f, -6.5f), Vector3.forward);
                _cameraRig.enabled = true;
                _cameraRig.SetExternalOrbit(true, 14f, 18f, 5.8f);
                float waitStart = Time.realtimeSinceStartup;
                while (elite.IsAlive && !elite.IsInGoldTelegraph && Time.realtimeSinceStartup - waitStart < 4.5f)
                {
                    yield return null;
                }

                // Switch to Claude during Elite gold charge to verify truthful top prompt & unclipped overhead label.
                if (_switcher != null) _switcher.SwitchToIndex(1);
                for (int i = 0; i < 4; i++) yield return null;
                yield return SaveStill("hud_elite_1280x720.png");
                if (_combatHud != null)
                {
                    CombatPromptOutput p = _combatHud.ResolveEliteGoldPrompt(2.0f);
                    Debug.Log($"[ContextIsles M310Capture] hud_elite_1280x720: eliteGold={elite.IsInGoldTelegraph} top='{p.TopActionText}' bottom='{p.BottomActionText}'");
                }
            }
        }

        private IEnumerator WaitUntilChargeOrbGoldenWindow(float targetMaturity, float timeoutSeconds)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < timeoutSeconds)
            {
                ContextPayload orb = _encounter.ContextManager.GetEligiblePayload();
                if (orb != null && orb.IsActive && orb.Type == PayloadType.ChargeOrb && orb.Maturity >= targetMaturity)
                {
                    yield break;
                }
                yield return null;
            }
        }

        private IEnumerator CaptureHudBannerAtResolution(int width, int height, string fileName)
        {
            yield return SetPixelResolution(width, height);
            yield return LoadFreshMainIslandAsync($"hud_{width}x{height}");
            yield return EngageSummitOnceAndPauseBoss();

            SetHudEnabled(true);
            if (_switcher != null) _switcher.SwitchToIndex(0);
            Vector3 bossPos = _encounter.Boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -9.00f), Vector3.forward);
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, 12f, 16f, 6.2f);
            yield return WaitReal(0.20f);

            // Strike Boss Hardened Shell to trigger the exact multi-line Boss banner on screen.
            _encounter.TriggerNormalAttack();
            float waitStart = Time.realtimeSinceStartup;
            while (_encounter.HasPendingNormalStrike && Time.realtimeSinceStartup - waitStart < 1.5f) yield return null;
            for (int i = 0; i < 4; i++) yield return null;
            yield return SaveStill(fileName);

            float measuredH = _combatHud != null ? _combatHud.LastMeasuredBannerHeight : 0f;
            string bannerTxt = _combatHud != null ? _combatHud.ActiveBannerText : string.Empty;
            Debug.Log($"[ContextIsles M310Capture] HUD still '{fileName}' actual={Screen.width}x{Screen.height}, bannerHeight={measuredH:F1}, banner='{bannerTxt}'");
        }

        // ==================== M3.10b Observatory Verification Suite (--m310-clip=m310b) ====================

        private IEnumerator RunM310bVerificationCapture()
        {
            // 1. 4 locked HUD-off daytime comparison stills + close-up ramp-foot earth transition still.
            yield return LoadFreshMainIslandAsync("m310b_stills", startTide: false);
            SetHudEnabled(false);
            if (_switcher != null) _switcher.SwitchToIndex(0);

            yield return MoveAndCapture("world_01_camp_observatory.png", new Vector3(-1.4f, 8.08f, -35.6f), new Vector3(1.6f, 0f, 1.4f), 34f, 11f, 6.2f, 0.45f);
            yield return MoveAndCapture("world_02_camp_gate_out.png", new Vector3(9.0f, 8.08f, -25.8f), Vector3.forward, -14f, 11f, 3.8f, 0.35f);
            yield return MoveAndCapture("world_03_ramp_mid.png", new Vector3(9.0f, 4.08f, -15.0f), new Vector3(-0.35f, 0f, 1f), -18f, 14f, 5.0f, 0.35f);
            yield return MoveAndCapture("world_04_meadow_lookback.png", new Vector3(2.0f, 0.08f, -1.5f), new Vector3(0.35f, 0f, -1f), 158f, 8f, 5.6f, 0.35f);

            // Close-up of Ramp_CampToMeadow foot -> feathered earth/gravel trail -> Meadow grass & flanking rock concealment.
            _mover.TeleportTo(new Vector3(8.2f, 0.08f, -5.8f), new Vector3(-0.45f, 0f, 0.85f));
            SetFixedCamera(new Vector3(3.8f, 2.75f, -2.2f), new Vector3(8.7f, 0.45f, -7.2f));
            yield return WaitReal(0.35f);
            yield return SaveStill("world_05_ramp_foot_closeup.png");
            RestoreOrbitCamera();

            // 2. Genuine Camp-Anchor [F] continuous real-time expedition (NO teleports!):
            //    Default Camp spawn -> walk to blue TideAnchor -> genuine [F] trigger -> walk past desk/telescope
            //    through Observatory Porch -> downhill ramp run WITH mid-ramp jump (z≈-18.5) -> landing -> Meadow combat
            //    (DeepSeek hit -> E orb -> R handoff -> Claude follow-up) -> smooth lookback to Observatory Porch!
            yield return LoadFreshMainIslandAsync("m310b_expedition", startTide: false);
            SetHudEnabled(true);
            if (_switcher != null) _switcher.SwitchToIndex(0);
            _mover.TeleportTo(new Vector3(0f, 8.08f, -37.0f), new Vector3(-0.6f, 0f, 0.8f));
            _cameraHelper.SnapOrbit(-28f, 14f, 5.0f);
            yield return WaitReal(0.25f);

            yield return RecordRealtimeClip("m310b_expedition_realtime", RunM310bGenuineExpedition(), hudOn: true);
        }

        // ==================== M3.10c Character Performance & 30s Vertical Slice (--m310-clip=m310c) ====================

        private IEnumerator RunM310cVerificationCapture()
        {
            // ---- Part 1: Clean HUD-Off Multi-Angle Portrait & Duo Showcase Stills ----
            yield return LoadFreshMainIslandAsync("m310c_claude_day", startTide: false);
            SetHudEnabled(false);
            if (_switcher != null) _switcher.SwitchToIndex(0);
            _mover.TeleportTo(new Vector3(0f, 8.08f, -37.0f), Vector3.forward);
            yield return WaitReal(0.70f);

            CampPartnerNpc campNpc = FindAnyObjectByType<CampPartnerNpc>();
            CampPartnerPerformanceDirector director = campNpc != null ? campNpc.GetComponentInChildren<CampPartnerPerformanceDirector>(true) : null;
            CharacterExpressionController npcExpr = campNpc != null ? campNpc.GetComponentInChildren<CharacterExpressionController>(true) : null;

            if (campNpc != null)
            {
                _cameraHelper.FrameCharacterPortrait(campNpc.transform, dist: 1.66f, rightOffset: 0.34f, camHeightOffset: -0.14f, lookHeightOffset: -0.18f);
                yield return WaitReal(0.25f);
                yield return SaveStill("portrait_claude_day_reading.png");
                Debug.Log($"[ContextIsles M310Capture] portrait_claude_day_reading: state={director?.CurrentState} hasBook={director?.HasBookProp} lookUp={director?.LookUpProgress:F2} bookLower={director?.BookLowerProgress:F2}");

                Vector3 approachPos = M310CaptureCameraHelper.ComputeCampApproachPoint(campNpc.transform.position, 3.0f);
                _mover.TeleportTo(approachPos, (campNpc.transform.position - approachPos).normalized);
                float approachStart = Time.realtimeSinceStartup;
                while (director != null && Time.realtimeSinceStartup - approachStart < 1.0f)
                {
                    if (director.LookUpProgress >= 0.88f) break;
                    yield return null;
                }
                _cameraHelper.FrameCharacterPortrait(campNpc.transform, dist: 1.60f, rightOffset: 0.32f, camHeightOffset: -0.10f, lookHeightOffset: -0.14f);
                yield return WaitReal(0.05f);
                yield return SaveStill("portrait_claude_day_lookup.png");
                Debug.Log($"[ContextIsles M310Capture] portrait_claude_day_lookup: state={director?.CurrentState} lookUp={director?.LookUpProgress:F2} bookLower={director?.BookLowerProgress:F2}");

                yield return WaitReal(0.85f);
                yield return TriggerCampChatViaVirtualF("m310c_stills_chat", campNpc, director);
                yield return WaitReal(0.24f);
                if (npcExpr != null && npcExpr.HasExpressionRig)
                {
                    float speechWait = Time.realtimeSinceStartup;
                    while (npcExpr.CurrentMouthWeight < 0.14f && Time.realtimeSinceStartup - speechWait < 0.65f) yield return null;
                }

                _cameraHelper.FrameCharacterPortrait(campNpc.transform, dist: 1.38f, rightOffset: 0.22f, camHeightOffset: -0.04f, lookHeightOffset: -0.07f);
                yield return WaitReal(0.08f);
                yield return SaveStill("portrait_claude_day_chat.png");
                Debug.Log($"[ContextIsles M310Capture] portrait_claude_day_chat: state={director?.CurrentState} smile={npcExpr?.CurrentSmileWeight:F2} mouth={npcExpr?.CurrentMouthWeight:F2}");

                _cameraHelper.FrameCharacterPortraitAngle(campNpc.transform, dist: 1.38f, angleDeg: -45f, camHeightOffset: -0.22f, lookHeightOffset: -0.28f);
                yield return WaitReal(0.10f);
                yield return SaveStill("portrait_claude_book_left45.png");

                _cameraHelper.FrameCharacterPortraitAngle(campNpc.transform, dist: 1.38f, angleDeg: 45f, camHeightOffset: -0.22f, lookHeightOffset: -0.28f);
                yield return WaitReal(0.10f);
                yield return SaveStill("portrait_claude_book_right45.png");
            }

            yield return LoadFreshMainIslandAsync("m310c_claude_night", startTide: true);
            SetHudEnabled(false);
            if (_switcher != null) _switcher.SwitchToIndex(1);
            _mover.TeleportTo(new Vector3(2.4f, 8.08f, -29.2f), new Vector3(-0.72f, 0f, -0.69f).normalized);
            yield return WaitReal(0.55f);
            _cameraHelper.FrameCharacterPortrait(_mover.transform, dist: 1.14f, rightOffset: 0.18f, camHeightOffset: 0.08f, lookHeightOffset: 0.00f);
            yield return WaitReal(0.20f);
            yield return SaveStill("portrait_claude_tide_night.png");

            yield return LoadFreshMainIslandAsync("m310c_deepseek_day", startTide: false);
            SetHudEnabled(false);
            if (_switcher != null) _switcher.SwitchToIndex(1);
            yield return WaitReal(0.25f);
            campNpc = FindAnyObjectByType<CampPartnerNpc>();
            director = campNpc != null ? campNpc.GetComponentInChildren<CampPartnerPerformanceDirector>(true) : null;
            npcExpr = campNpc != null ? campNpc.GetComponentInChildren<CharacterExpressionController>(true) : null;

            if (campNpc != null)
            {
                Vector3 approachPos = M310CaptureCameraHelper.ComputeCampApproachPoint(campNpc.transform.position, 3.3f);
                _mover.TeleportTo(approachPos, (campNpc.transform.position - approachPos).normalized);
                yield return WaitReal(0.65f);

                _cameraHelper.FrameCharacterPortrait(campNpc.transform, dist: 2.18f, rightOffset: -0.78f, camHeightOffset: -0.30f, lookHeightOffset: -0.42f);
                yield return WaitReal(0.15f);
                yield return SaveStill("portrait_deepseek_day_greeting.png");
                Debug.Log($"[ContextIsles M310Capture] portrait_deepseek_day_greeting: state={director?.CurrentState} wave={director?.IsWaveActive} tailFlared={npcExpr?.IsWhaleTailFlared}");

                _cameraHelper.FrameCharacterPortrait(campNpc.transform, dist: 1.05f, rightOffset: 0.12f, camHeightOffset: -0.02f, lookHeightOffset: -0.03f);
                yield return WaitReal(0.15f);
                yield return SaveStill("portrait_deepseek_day_closeup.png");
            }

            // Spawn-to-desk free-camera approach + unified offset Camp duo vantage (2.64, 8.08, -28.52).
            yield return LoadFreshMainIslandAsync("m310c_normal_cam", startTide: false);
            SetHudEnabled(false);
            if (_switcher != null) _switcher.SwitchToIndex(0);
            campNpc = FindAnyObjectByType<CampPartnerNpc>();
            Vector3 normalStart = new Vector3(2.90f, 8.08f, -33.20f);
            Vector3 lookDir = campNpc != null ? (campNpc.transform.position - normalStart) : new Vector3(0.11f, 0f, 0.99f);
            lookDir.y = 0f;
            float orbitYaw = Mathf.Atan2(lookDir.x, lookDir.z) * Mathf.Rad2Deg;
            yield return MoveAndCapture("camp_approach_normal_cam.png", normalStart, lookDir.normalized, orbitYaw, 9f, 4.6f, 0.65f);

            Vector3 duoSpot = new Vector3(2.64f, 8.08f, -28.52f);
            Vector3 duoLook = campNpc != null ? (campNpc.transform.position - duoSpot) : new Vector3(0.58f, 0f, 0.81f);
            duoLook.y = 0f;
            yield return MoveAndCapture("camp_duo_showcase.png", duoSpot, duoLook.normalized, 18f, 7.5f, 2.75f, 0.85f);

            // ---- Part 2: Dual Continuous Vertical Slice Videos (HUD-on + Clean HUD-off, 100% Real Input + Zero Camera Jumps) ----
            yield return LoadFreshMainIslandAsync("m310c_slice_hud", startTide: false);
            yield return PrepareM310cVerticalSliceStart(hudOn: true);
            yield return RecordRealtimeClip("m310c_30s_vertical_slice_realtime", RunM310cVerticalSliceBody(hudOn: true), hudOn: true);

            yield return LoadFreshMainIslandAsync("m310c_slice_clean", startTide: false);
            yield return PrepareM310cVerticalSliceStart(hudOn: false);
            yield return RecordRealtimeClip("m310c_30s_vertical_slice_clean", RunM310cVerticalSliceBody(hudOn: false), hudOn: false);
        }

        private IEnumerator PrepareM310cVerticalSliceStart(bool hudOn)
        {
            SetHudEnabled(hudOn);
            _cameraRig.ScreenShakeEnabled = hudOn;
            if (_switcher != null) _switcher.SwitchToIndex(0);

            CampPartnerNpc campNpc = FindAnyObjectByType<CampPartnerNpc>();
            Vector3 startPos = new Vector3(0f, 8.08f, -37.0f);
            Vector3 toNpc = campNpc != null ? (campNpc.transform.position - startPos) : new Vector3(0.35f, 0f, 0.94f);
            toNpc.y = 0f;
            float startYaw = Mathf.Atan2(toNpc.x, toNpc.z) * Mathf.Rad2Deg;

            _mover.TeleportTo(startPos, toNpc.normalized);
            _cameraHelper.SnapOrbit(startYaw, 11f, 4.9f);
            yield return WaitReal(0.45f);
            _cameraHelper.ResetMotionMetrics();
        }

        private IEnumerator RunM310cVerticalSliceBody(bool hudOn)
        {
            SetHudEnabled(hudOn);
            CampPartnerNpc campNpc = FindAnyObjectByType<CampPartnerNpc>();
            CampPartnerPerformanceDirector director = campNpc != null ? campNpc.GetComponentInChildren<CampPartnerPerformanceDirector>(true) : null;

            // 0.0-6.5s: Sunlit Camp -> smooth east approach around CampfireTerminal to unified duo vantage (2.64, 8.08, -28.52).
            yield return WaitReal(0.65f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(2.75f, 8.08f, -32.8f), 1.4f, 0.65f, 14f, 9.5f, 3.8f, 1.15f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(2.64f, 8.08f, -28.52f), 1.8f, 0.35f, 18f, 7.5f, 2.75f, 1.25f);
            _mover.SetExternalInputOverride(false);
            yield return WaitReal(1.20f);

            int audioBeforeChat = CurrentClipAudioEventCount;
            yield return TriggerCampChatViaVirtualF(hudOn ? "slice_hud_chat" : "slice_clean_chat", campNpc, director);
            _clipLiveCampChatAudioHeard = CurrentClipAudioEventCount > audioBeforeChat;
            yield return WaitReal(2.05f);

            // 6.5-14.5s: Smooth curved path around TideAnchor obelisk (zero hard pivot/camera jump!) -> real virtual Key.F launch -> Porch -> mid-ramp jump -> Meadow.
            IslandWorldInteractable tideAnchor = FindInteractableByKind(WorldInteractableKind.TideAnchor);
            Vector3 anchorPos = tideAnchor != null ? tideAnchor.transform.position : new Vector3(-4.5f, 8.0f, -30.0f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(-1.3f, 8.08f, -29.2f), 1.6f, 0.85f, -22f, 12f, 4.1f, 1.35f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(anchorPos + new Vector3(1.5f, 0f, -0.9f), 1.8f, 0.65f, -44f, 14f, 4.9f, 1.25f);
            _mover.SetExternalInputOverride(false);
            yield return WaitReal(0.25f);

            yield return TriggerTideLaunchViaVirtualF(hudOn ? "slice_hud_tide" : "slice_clean_tide");
            _encounter.SetAutoReviveOnZeroHp(true);
            yield return WaitReal(0.40f);

            // Smooth curved departure east around pillar -> Desk/Telescope -> Observatory Porch -> downhill ramp jump.
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(-1.0f, 8.08f, -28.6f), 1.6f, 0.85f, 34f, 13.5f, 4.85f, 1.35f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(3.2f, 8.08f, -28.0f), 1.6f, 0.90f, 68f, 13f, 4.8f, 1.25f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(9.0f, 8.08f, -24.5f), 2.2f, 0.85f, -8f, 13f, 4.8f, 1.65f);

            yield return _cameraHelper.WalkDownRampWithMidJump(
                destination: new Vector3(9.0f, 0.08f, -6.8f),
                maxSeconds: 4.5f,
                arriveRadius: 0.95f,
                jumpTriggerZ: -18.5f,
                targetYaw: -18f, targetPitch: 14f, targetDist: 5.0f);

            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(6.4f, 0.08f, -5.2f), 1.4f, 0.8f, -56f, 16f, 5.3f, 1.15f);
            _mover.SetExternalInputOverride(false);

            // 14.5-23.5s: Full Meadow 4-Slime wave clear (DeepSeek hydro -> Low ChargeOrb [E] -> Golden Handoff [R] -> Claude rapier finisher).
            yield return WaitReal(0.18f);
            if (!_expedition.IsModDraftOpen && CountAliveMeadowSlimes() > 0) { _encounter.TriggerNormalAttack(); yield return WaitReal(0.44f); }
            if (!_expedition.IsModDraftOpen && CountAliveMeadowSlimes() > 0) { _encounter.TriggerNormalAttack(); yield return WaitReal(0.44f); }
            if (!_expedition.IsModDraftOpen && CountAliveMeadowSlimes() > 0)
            {
                _encounter.ExecuteSkillE(EffortTier.Low);
                yield return WaitUntilChargeOrbGoldenWindow(0.70f, 3.2f);
                yield return null;
                if (!_expedition.IsModDraftOpen && CountAliveMeadowSlimes() > 0) _encounter.ExecuteHandoffR();
                yield return WaitReal(0.46f);
            }

            float combatDeadline = Time.realtimeSinceStartup + 14.0f;
            while (CountAliveMeadowSlimes() > 0 && !_expedition.IsModDraftOpen && Time.realtimeSinceStartup < combatDeadline)
            {
                IslandEnemyAgent nearest = FindNearestAliveSlime();
                if (nearest == null) break;
                Vector3 toTarget = nearest.Position - _mover.transform.position;
                toTarget.y = 0f;
                if (toTarget.magnitude > 4.4f)
                {
                    float nextYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
                    Vector3 standPos = nearest.Position - toTarget.normalized * 2.6f;
                    standPos.y = 0.08f;
                    yield return _cameraHelper.WalkTowardSmoothOrbit(standPos, 0.85f, 0.8f, nextYaw, 15f, 5.3f, 0.75f);
                    _mover.SetExternalInputOverride(false);
                }
                else
                {
                    _encounter.TriggerNormalAttack();
                    yield return WaitReal(0.42f);
                }
            }

            float settleDeadline = Time.realtimeSinceStartup + 0.6f;
            while (!_expedition.IsModDraftOpen && Time.realtimeSinceStartup < settleDeadline) yield return null;

            _clipMeadowWaveCleared = CountAliveMeadowSlimes() == 0;
            if (_clipMeadowWaveCleared != true) FlagAssertionFailure($"Meadow wave failed to clear cleanly! remainingSlimes={CountAliveMeadowSlimes()}");

            // 23.5-29.5s: Resolve Mod Draft via real virtual Key.Digit1 (live audio passively captured!) -> quiet enemy-free 180° Observatory lookback.
            if (_expedition.IsModDraftOpen)
            {
                if (hudOn) yield return WaitReal(1.05f);
                yield return PressVirtualKey(Key.Digit1);
                yield return null;
                _clipModDraftSelected = !_expedition.IsModDraftOpen && _expedition.RunState.Mods.ActiveMods.Count > 0;
                if (_clipModDraftSelected != true) FlagAssertionFailure($"Virtual Key.Digit1 failed to select Prompt Mod! isOpen={_expedition.IsModDraftOpen}");
            }
            else FlagAssertionFailure("Expected real Mod Draft modal after clearing all 4 Meadow Slimes, but IsModDraftOpen was false!");

            yield return WaitReal(hudOn ? 1.05f : 0.35f);

            int hpAtLookbackStart = _encounter.PlayerHp;
            _clipEverHitDuringLookback = false;
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(1.8f, 0.08f, 0.5f), 1.6f, 0.85f, 20f, 10f, 5.8f, 1.45f);
            _mover.SetExternalInputOverride(false);
            if (_encounter.PlayerHp < hpAtLookbackStart) _clipEverHitDuringLookback = true;
            yield return WaitReal(0.55f);
            if (_encounter.PlayerHp < hpAtLookbackStart) _clipEverHitDuringLookback = true;
            yield return _cameraHelper.PanOrbitFromCurrent(2.3f, 162f, -2.5f, 6.0f);
            if (_encounter.PlayerHp < hpAtLookbackStart) _clipEverHitDuringLookback = true;
            yield return WaitReal(1.85f);
            if (_encounter.PlayerHp < hpAtLookbackStart) _clipEverHitDuringLookback = true;

            if (_clipEverHitDuringLookback == true) FlagAssertionFailure($"Player took unexpected damage during peaceful Observatory lookback! startHp={hpAtLookbackStart}, endHp={_encounter.PlayerHp}");
        }

        internal IEnumerator TriggerCampChatViaVirtualF(
            string label,
            CampPartnerNpc campNpc,
            CampPartnerPerformanceDirector director)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_expedition.NearbyInteractable != null && _expedition.NearbyInteractable.Kind == WorldInteractableKind.CampPartnerNpc) break;
                yield return null;
            }

            bool active = _expedition.NearbyInteractable != null && _expedition.NearbyInteractable.Kind == WorldInteractableKind.CampPartnerNpc;
            _clipCampNpcInteractActive = active;
            if (!active)
            {
                FlagAssertionFailure($"[{label}] CampPartnerNpc interactable NOT active before virtual Key.F! nearby={_expedition.NearbyInteractable?.Kind}");
                yield break;
            }

            _lastDialogueLine = null;
            yield return PressVirtualKey(Key.F);
            for (int i = 0; i < 3 && _lastDialogueLine == null; i++) yield return null;

            bool firedClaude = _lastDialogueLine != null
                && string.Equals(_lastDialogueLine.SpeakerId, CharacterIds.Claude, StringComparison.Ordinal);
            _clipCampChatViaVirtualF = firedClaude;
            _clipCampChatSpeakerId = _lastDialogueLine != null ? _lastDialogueLine.SpeakerId : string.Empty;
            _clipCampChatText = _lastDialogueLine != null ? _lastDialogueLine.Text : string.Empty;

            if (!firedClaude || (director != null && director.CurrentState != CampPerformanceState.Chatting))
            {
                FlagAssertionFailure($"[{label}] Virtual Key.F failed to trigger real Claude Camp dialogue! fired={firedClaude}, speaker='{_clipCampChatSpeakerId}', text='{_clipCampChatText}', state={director?.CurrentState}");
                yield break;
            }

            Debug.Log($"[ContextIsles M310Capture] [{label}] Real virtual Key.F Camp chat verified: speaker='{_clipCampChatSpeakerId}', text='{_clipCampChatText}', state={director?.CurrentState}");
        }

        private IEnumerator TriggerTideLaunchViaVirtualF(string label)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_expedition.NearbyInteractable != null && _expedition.NearbyInteractable.Kind == WorldInteractableKind.TideAnchor) break;
                yield return null;
            }

            bool active = _expedition.NearbyInteractable != null && _expedition.NearbyInteractable.Kind == WorldInteractableKind.TideAnchor;
            _clipTideAnchorInteractActive = active;
            if (!active)
            {
                FlagAssertionFailure($"[{label}] TideAnchor interactable NOT active before virtual Key.F! nearby={_expedition.NearbyInteractable?.Kind}");
                yield break;
            }

            yield return PressVirtualKey(Key.F);
            for (int i = 0; i < 4 && _expedition.RunState.Phase != ExpeditionPhase.TideActive; i++) yield return null;

            _clipTideLaunchedViaVirtualF = _expedition.RunState.Phase == ExpeditionPhase.TideActive;
            if (_clipTideLaunchedViaVirtualF != true)
            {
                FlagAssertionFailure($"[{label}] Virtual Key.F failed to transition DailyCamp -> TideActive! phase={_expedition.RunState.Phase}");
                yield break;
            }

            Debug.Log($"[ContextIsles M310Capture] [{label}] Real virtual Key.F TideAnchor launch verified: phase={_expedition.RunState.Phase}");
        }

        private void EnsureVirtualKeyboard()
        {
            if (_virtualKeyboard == null || !_virtualKeyboard.added)
            {
                _virtualKeyboard = InputSystem.AddDevice<Keyboard>("M310CaptureVirtualKeyboard");
            }
        }

        internal void SetVirtualKeys(params Key[] keys)
        {
            EnsureVirtualKeyboard();
            _virtualKeyboard.MakeCurrent();
            InputSystem.QueueStateEvent(_virtualKeyboard, new KeyboardState(keys));
        }

        internal IEnumerator PressVirtualKey(Key key)
        {
            SetVirtualKeys(key);
            yield return null;
            SetVirtualKeys();
            yield return null;
        }

        internal IslandWorldInteractable FindInteractable(WorldInteractableKind kind) => FindInteractableByKind(kind);

        private int CountAliveMeadowSlimes()
        {
            if (_expedition == null) return 0;
            int alive = 0;
            IReadOnlyList<IslandEnemyAgent> list = _expedition.ActiveEnemies;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].IsAlive && list[i].Kind == IslandEnemyKind.Slime404) alive++;
            }

            return alive;
        }

        private IslandEnemyAgent FindNearestAliveSlime()
        {
            if (_expedition == null || _mover == null) return null;
            IslandEnemyAgent nearest = null;
            float bestDist = float.MaxValue;
            Vector3 p = _mover.transform.position;
            IReadOnlyList<IslandEnemyAgent> list = _expedition.ActiveEnemies;
            for (int i = 0; i < list.Count; i++)
            {
                IslandEnemyAgent e = list[i];
                if (e == null || !e.IsAlive || e.Kind != IslandEnemyKind.Slime404) continue;
                float d = FlatDist(p, e.Position);
                if (d < bestDist) { bestDist = d; nearest = e; }
            }

            return nearest;
        }

        private IEnumerator RunM310bGenuineExpedition()
        {
            IslandWorldInteractable tideAnchor = FindInteractableByKind(WorldInteractableKind.TideAnchor);
            Vector3 anchorTarget = tideAnchor != null ? tideAnchor.transform.position : new Vector3(-4.5f, 8.0f, -30.0f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(anchorTarget, 3.0f, 2.2f, -36f, 14f, 4.9f, 2.2f);
            _mover.SetExternalInputOverride(false);
            yield return WaitReal(0.30f);

            if (tideAnchor != null) _expedition.TriggerInteractable(tideAnchor);
            else _expedition.StartComputeTide("exp_m310b_expedition");
            _encounter.SetAutoReviveOnZeroHp(true);
            yield return WaitReal(0.35f);

            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(2.2f, 8.08f, -28.0f), 2.2f, 0.9f, 74f, 13f, 4.8f, 1.8f);
            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(9.0f, 8.08f, -24.5f), 2.4f, 0.85f, -8f, 13f, 4.8f, 1.8f);

            yield return _cameraHelper.WalkDownRampWithMidJump(
                destination: new Vector3(9.0f, 0.08f, -6.8f),
                maxSeconds: 4.5f,
                arriveRadius: 0.95f,
                jumpTriggerZ: -18.5f,
                targetYaw: -18f, targetPitch: 14f, targetDist: 5.0f);

            yield return _cameraHelper.WalkTowardSmoothOrbit(new Vector3(6.8f, 0.08f, -5.0f), 1.4f, 0.8f, -46f, 16f, 5.2f, 1.2f);
            _mover.SetExternalInputOverride(false);

            yield return WaitReal(0.20f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.45f);
            _encounter.ExecuteSkillE(EffortTier.Low);
            yield return WaitUntilChargeOrbGoldenWindow(0.70f, 3.2f);
            yield return null;
            _encounter.ExecuteHandoffR();
            yield return WaitReal(0.42f);
            if (!_expedition.IsModDraftOpen) { _encounter.TriggerNormalAttack(); yield return WaitReal(0.40f); }
            if (!_expedition.IsModDraftOpen) { _encounter.TriggerNormalAttack(); yield return WaitReal(0.50f); }

            yield return _cameraHelper.PanOrbitFromCurrent(1.1f, 155f, 10f, 5.2f);
            yield return WaitReal(1.4f);
        }

        private static IslandWorldInteractable FindInteractableByKind(WorldInteractableKind kind)
        {
            IslandWorldInteractable[] all = FindObjectsByType<IslandWorldInteractable>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].Kind == kind) return all[i];
            }

            return null;
        }

        internal void QueueDeferredStill(string fileName)
        {
            if (_activeRecorder != null && _activeRecorder.IsRecording)
            {
                _activeRecorder.QueueStillForNextFrame(Path.Combine(_outputDir, fileName));
            }
        }

        // ==================== Baseline World Stills & Walk ====================

        private IEnumerator CaptureWorldBaselineStills()
        {
            SetHudEnabled(false);
            if (_switcher != null) _switcher.SwitchToIndex(0);

            yield return MoveAndCapture("world_01_camp_partner.png", new Vector3(-1.4f, 8.08f, -35.6f), new Vector3(1.6f, 0f, 1.4f), 34f, 11f, 6.2f, 0.45f);
            yield return MoveAndCapture("world_02_camp_gate_out.png", new Vector3(9.0f, 8.08f, -25.8f), Vector3.forward, -14f, 11f, 3.8f, 0.35f);
            yield return MoveAndCapture("world_03_ramp_mid.png", new Vector3(9.0f, 4.08f, -15.0f), new Vector3(-0.35f, 0f, 1f), -18f, 14f, 5.0f, 0.35f);
            yield return MoveAndCapture("world_04_meadow_lookback.png", new Vector3(2.0f, 0.08f, -1.5f), new Vector3(0.35f, 0f, -1f), 158f, 8f, 5.6f, 0.35f);

            SetHudEnabled(true);
        }

        private IEnumerator RunCampToMeadowWalk()
        {
            SetHudEnabled(true);
            if (_switcher != null) _switcher.SwitchToIndex(0);
            _mover.TeleportTo(new Vector3(-1.4f, 8.08f, -35.6f), new Vector3(1.6f, 0f, 1.4f));
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, 34f, 11f, 6.2f);
            yield return WaitReal(1.5f);

            _cameraRig.SetExternalOrbit(true, 88f, 14f, 5.2f);
            yield return WalkToward(new Vector3(9.0f, 8.08f, -25.0f), 2.8f, 0.9f);
            _cameraRig.SetExternalOrbit(true, -8f, 14f, 5.0f);
            yield return WalkToward(new Vector3(9.0f, 0.08f, -6.5f), 4.0f, 1.2f);

            _mover.SetExternalInputOverride(false);
            _mover.TeleportTo(new Vector3(0f, 0.08f, -7.2f), Vector3.forward);
            _cameraRig.SetExternalOrbit(true, 16f, 20f, 6.0f);
            yield return WaitReal(0.9f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.6f);
            _encounter.ExecuteSkillE(EffortTier.Medium);
            yield return WaitReal(1.0f);
        }

        // ==================== Scene Isolation & Precondition Helpers ====================

        internal IEnumerator LoadFreshMainIslandAsync(string clipTag, bool startTide = true)
        {
            UnsubscribeSceneEvents();
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;

            AsyncOperation load = SceneManager.LoadSceneAsync(MainIslandSceneName, LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 4; i++) yield return null;

            BindSceneReferences();
            if (_expedition == null || _encounter == null || _mover == null || _cameraRig == null || _encounter.Boss == null)
            {
                Debug.LogError($"[ContextIsles M310Capture] Missing required MainIsland components after reload ({clipTag}).");
                Application.Quit(2);
                yield break;
            }

            string tempSave = Path.Combine(Application.temporaryCachePath, $"m310_capture_{clipTag}_{Guid.NewGuid():N}.json");
            if (File.Exists(tempSave)) File.Delete(tempSave);
            _expedition.OverrideSavePathForTest(tempSave);
            if (startTide) _expedition.StartComputeTide($"exp_m310_{clipTag}");
            _encounter.SetAutoReviveOnZeroHp(true);
            _encounter.SetInputPausedForUi(false);

            SubscribeSceneEvents();
            ExportWavsOnce();
            yield return null;

            if (_expedition.IsModDraftOpen || _expedition.IsSettlementOpen || _encounter.IsInputPausedForUi)
            {
                Debug.LogError($"[ContextIsles M310Capture] Unclean initial state for '{clipTag}': modDraft={_expedition.IsModDraftOpen}, settlement={_expedition.IsSettlementOpen}, uiPaused={_encounter.IsInputPausedForUi}");
                Application.Quit(3);
                yield break;
            }
        }

        private IEnumerator EngageSummitOnceAndPauseBoss()
        {
            Vector3 bossPos = _encounter.Boss.transform.position;
            _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -9.00f), Vector3.forward);
            yield return null;
            yield return null;
            if (!_expedition.BossEngaged)
            {
                Debug.LogWarning("[ContextIsles M310Capture] BossEngaged did not trigger on first summit entry; retrying.");
                yield return null;
            }

            ResetBossAtSummit();
            yield return null;
        }

        private void ResetBossAtSummit()
        {
            _encounter.SoftResetCombatState();
            _encounter.SetInputPausedForUi(false);
            if (_combatHud != null) _combatHud.ClearFloatingDamageNumbers();
            _encounter.Boss.ResetEncounter();
            _encounter.Boss.SetSleeping(false);
            _encounter.Boss.SetUiPaused(false);
            _encounter.Boss.PauseAiForTest(true);
            _encounter.TokenPool.ResetToBaseline();
        }

        private void AssertCleanSummitStrikePreconditions(float expectedDistanceMeters)
        {
            if (_expedition.IsModDraftOpen || _encounter.IsInputPausedForUi)
            {
                Debug.LogError($"[ContextIsles M310Capture] Pre-strike state violation! modDraft={_expedition.IsModDraftOpen}, uiPaused={_encounter.IsInputPausedForUi}");
            }

            Vector3 bossPos = _encounter.Boss.transform.position;
            float dist = FlatDist(_mover.transform.position, bossPos);
            if (Mathf.Abs(dist - expectedDistanceMeters) > 0.05f)
            {
                Debug.LogWarning($"[ContextIsles M310Capture] Distance drift detected ({dist:F3}m vs expected {expectedDistanceMeters:F2}m); re-pausing Boss & restoring position.");
                _encounter.Boss.PauseAiForTest(true);
                _mover.TeleportTo(bossPos + new Vector3(0f, 0.08f, -expectedDistanceMeters), Vector3.forward);
            }
        }

        private void ExportWavsOnce()
        {
            if (_wavsExported || _audioPlayer == null) return;
            string wavDir = Path.Combine(_outputDir, "wavs");
            _audioPlayer.ExportAllClipsAsWav(wavDir);
            _wavsExported = true;
            Debug.Log($"[ContextIsles M310Capture] Exported combat audio WAV clips to '{wavDir}'");
        }

        internal IEnumerator RecordRealtimeClip(string clipName, IEnumerator body, bool hudOn, bool expectCombatDamage = true)
        {
            Time.captureDeltaTime = 0f;
            _clipTotalDamage = 0;
            _clipEverPaused = false;
            _clipEverModDraft = false;
            _clipCampNpcInteractActive = null;
            _clipCampChatViaVirtualF = null;
            _clipCampChatSpeakerId = null;
            _clipCampChatText = null;
            _clipTideAnchorInteractActive = null;
            _clipTideLaunchedViaVirtualF = null;
            _clipMeadowWaveCleared = null;
            _clipModDraftSelected = null;
            _clipEverHitDuringLookback = null;
            _clipBustVisibleDuringChat = null;
            _clipBustDismissedOnMoveOrTurn = null;
            _clipBustAspectRatioDelta = null;
            _clipLiveCampChatAudioHeard = null;
            _clipSameFrameReleaseWFVisibleAfterHalfSec = null;
            _realtimeFrameCounter = 0;
            _cameraHelper.ResetMotionMetrics();

            var recorder = new M310RgbaClipRecorder(_outputDir, clipName, captureEveryNFrames: 1, explicitFps: 0);
            _activeRecorder = recorder;
            recorder.Start();
            _realtimePumpActive = true;
            _captureAudioForRecorder = true;

            yield return body;

            _captureAudioForRecorder = false;
            _realtimePumpActive = false;
            recorder.StopAndFlush();
            WriteClipVerificationJson(clipName, hudOn, recorder);
            if (expectCombatDamage && _clipTotalDamage <= 0)
            {
                Debug.LogError($"[ContextIsles M310Capture] Clip '{clipName}' dealt 0 verified damage!");
            }

            recorder.Dispose();
            _activeRecorder = null;
        }

        private IEnumerator RealtimeRecordPump()
        {
            while (true)
            {
                yield return new WaitForEndOfFrame();
                if (!_realtimePumpActive || _activeRecorder == null || !_activeRecorder.IsRecording) continue;
                _realtimeFrameCounter++;
                _cameraHelper.SampleLiveCameraYawStep();
                if (_encounter != null && _encounter.IsInputPausedForUi) _clipEverPaused = true;
                if (_expedition != null && _expedition.IsModDraftOpen) _clipEverModDraft = true;
                if (_realtimeFrameCounter % _activeRecorder.CaptureEveryNFrames == 0)
                {
                    _activeRecorder.CaptureEndOfFrame();
                }
            }
        }

        private void WriteClipVerificationJson(string clipName, bool hudOn, M310RgbaClipRecorder recorder)
        {
            var sb = new StringBuilder(768);
            sb.Append("{\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"clipName\": \"{0}\",\n", EscapeJson(clipName));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"hudOn\": {0},\n", hudOn ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"frames\": {0},\n", recorder.RecordedFrames);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fps\": {0},\n", recorder.FinalFps);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"totalDamageDealt\": {0},\n", _clipTotalDamage);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"audioEventCount\": {0},\n", recorder.AudioEventCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"everPaused\": {0},\n", _clipEverPaused ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"everModDraftOpen\": {0},\n", _clipEverModDraft ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"campNpcInteractableActive\": {0},\n", FormatNullableBool(_clipCampNpcInteractActive));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"campChatFiredViaVirtualF\": {0},\n", FormatNullableBool(_clipCampChatViaVirtualF));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"campChatSpeakerId\": {0},\n", FormatNullableString(_clipCampChatSpeakerId));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"campChatText\": {0},\n", FormatNullableString(_clipCampChatText));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"tideAnchorInteractableActive\": {0},\n", FormatNullableBool(_clipTideAnchorInteractActive));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"tideLaunchedViaVirtualF\": {0},\n", FormatNullableBool(_clipTideLaunchedViaVirtualF));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"meadowWaveCleared\": {0},\n", FormatNullableBool(_clipMeadowWaveCleared));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"modDraftSelected\": {0},\n", FormatNullableBool(_clipModDraftSelected));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"everHitDuringLookback\": {0},\n", FormatNullableBool(_clipEverHitDuringLookback));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"bustVisibleDuringChat\": {0},\n", FormatNullableBool(_clipBustVisibleDuringChat));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"bustDismissedOnMoveOrTurn\": {0},\n", FormatNullableBool(_clipBustDismissedOnMoveOrTurn));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"bustAspectRatioDelta\": {0},\n", FormatNullableFloat(_clipBustAspectRatioDelta, "F5"));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"maxCameraYawStepDeg\": {0},\n", _cameraHelper.MaxCameraYawStepDeg.ToString("F3", CultureInfo.InvariantCulture));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"liveCampChatAudioHeard\": {0},\n", FormatNullableBool(_clipLiveCampChatAudioHeard));
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"sameFrameReleaseWFVisibleAfterHalfSec\": {0}\n", FormatNullableBool(_clipSameFrameReleaseWFVisibleAfterHalfSec));
            sb.Append("}\n");
            File.WriteAllText(Path.Combine(_outputDir, clipName + ".verification.json"), sb.ToString(), new UTF8Encoding(false));
        }

        private static string FormatNullableBool(bool? value) => value.HasValue ? (value.Value ? "true" : "false") : "null";
        private static string FormatNullableFloat(float? value, string fmt) => value.HasValue ? value.Value.ToString(fmt, CultureInfo.InvariantCulture) : "null";
        private static string FormatNullableString(string value) => value != null ? ("\"" + EscapeJson(value) + "\"") : "null";

        private static string EscapeJson(string s)
            => string.IsNullOrEmpty(s) ? string.Empty : s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", string.Empty);

        private void SubscribeSceneEvents()
        {
            if (_audioPlayer != null) _audioPlayer.CuePlayed += HandleAudioCuePlayed;
            if (_encounter != null) _encounter.DamageDealt += HandleDamageDealt;
            if (_eventBus != null) _eventBus.DialogueLineRequested += HandleDialogueLineRecorded;
        }

        private void UnsubscribeSceneEvents()
        {
            if (_audioPlayer != null) _audioPlayer.CuePlayed -= HandleAudioCuePlayed;
            if (_encounter != null) _encounter.DamageDealt -= HandleDamageDealt;
            if (_eventBus != null) _eventBus.DialogueLineRequested -= HandleDialogueLineRecorded;
        }

        private void HandleDialogueLineRecorded(DialogueLine line) => _lastDialogueLine = line;

        private void HandleAudioCuePlayed(string clipName, float volume)
        {
            if (string.IsNullOrEmpty(clipName)) return;
            _frameAudioEvents.Add(clipName);
            if (_captureAudioForRecorder && _activeRecorder != null && _activeRecorder.IsRecording)
            {
                _activeRecorder.RecordAudioEvent(clipName, volume);
            }
        }

        private void HandleDamageDealt(int amount)
        {
            if (amount <= 0) return;
            _frameDamageSum += amount;
            _clipTotalDamage += amount;
        }

        private IslandEnemyAgent FindFirstAliveSlime() => FindFirstAliveEnemy(IslandEnemyKind.Slime404);

        private IslandEnemyAgent FindFirstAliveEnemy(IslandEnemyKind kind)
        {
            if (_expedition == null) return null;
            IReadOnlyList<IslandEnemyAgent> list = _expedition.ActiveEnemies;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].IsAlive && list[i].Kind == kind)
                {
                    return list[i];
                }
            }

            return null;
        }

        private IEnumerator MoveAndCapture(string file, Vector3 pos, Vector3 face, float yaw, float pitch, float dist, float settle)
        {
            _mover.TeleportTo(pos, face);
            _cameraHelper.SnapOrbit(yaw, pitch, dist);
            yield return WaitReal(settle);
            yield return SaveStill(file);
        }

        private IEnumerator WalkToward(Vector3 destination, float maxSeconds, float arriveRadius)
            => _cameraHelper.WalkToward(destination, maxSeconds, arriveRadius);

        internal IEnumerator SaveStill(string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) yield break;
            File.WriteAllBytes(Path.Combine(_outputDir, fileName), tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log($"[ContextIsles M310Capture] Saved still: {fileName}");
        }

        private void SetFixedCamera(Vector3 camPos, Vector3 lookAt) => _cameraHelper.SetFixedCamera(camPos, lookAt);

        private void RestoreOrbitCamera() => _cameraHelper.RestoreOrbitCamera();

        internal void SetHudEnabled(bool enabled)
        {
            if (_combatHud != null) _combatHud.enabled = enabled;
            if (_expeditionHud != null) _expeditionHud.enabled = enabled;
        }

        private void BindSceneReferences()
        {
            _expedition = FindAnyObjectByType<MainIslandExpeditionController>();
            _encounter = FindAnyObjectByType<CombatEncounterController>();
            _mover = FindAnyObjectByType<ThirdPersonMover>();
            _switcher = FindAnyObjectByType<PartyCharacterSwitcher>();
            _cameraRig = FindAnyObjectByType<SimpleOrbitCameraRig>();
            _mainCam = _cameraRig != null ? _cameraRig.GetComponent<Camera>() : Camera.main;
            _combatHud = FindAnyObjectByType<CombatHudController>();
            _expeditionHud = FindAnyObjectByType<ExpeditionHudOverlay>();
            _audioPlayer = FindAnyObjectByType<CombatAudioCuePlayer>();
            _eventBus = FindAnyObjectByType<CombatEventBus>();
            _cameraHelper.Bind(_mover, _cameraRig, _mainCam);
        }

        private IEnumerator CalibrateBackingScale()
        {
            if (Application.isBatchMode) { _backingScale = 1f; yield break; }
            Time.captureDeltaTime = 0f;
            Screen.SetResolution(640, 360, FullScreenMode.Windowed);
            yield return WaitWallSeconds(0.55f);
            _backingScale = Screen.width > 900 ? Mathf.Clamp(Screen.width / 640f, 1f, 3f) : 1f;
            Debug.Log($"[ContextIsles M310Capture] Calibrated backingScale={_backingScale:F2} (probe 640x360 -> {Screen.width}x{Screen.height})");
        }

        internal IEnumerator SetPixelResolution(int targetW, int targetH)
        {
            if (Application.isBatchMode) yield break;
            Time.captureDeltaTime = 0f;
            int reqW = Mathf.Max(320, Mathf.RoundToInt(targetW / _backingScale));
            int reqH = Mathf.Max(180, Mathf.RoundToInt(targetH / _backingScale));
            Screen.SetResolution(reqW, reqH, FullScreenMode.Windowed);
            yield return WaitWallSeconds(0.55f);

            if (Mathf.Abs(Screen.width - targetW) > 6 || Mathf.Abs(Screen.height - targetH) > 6)
            {
                float sx = (float)Screen.width / reqW;
                float sy = (float)Screen.height / reqH;
                int fixW = Mathf.Max(320, Mathf.RoundToInt(targetW / Mathf.Max(0.5f, sx)));
                int fixH = Mathf.Max(180, Mathf.RoundToInt(targetH / Mathf.Max(0.5f, sy)));
                Screen.SetResolution(fixW, fixH, FullScreenMode.Windowed);
                yield return WaitWallSeconds(0.45f);
            }

            Debug.Log($"[ContextIsles M310Capture] Resolution target={targetW}x{targetH} -> actual={Screen.width}x{Screen.height}");
        }

        private static float FlatDist(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        internal static IEnumerator WaitReal(float seconds)
        {
            float t = 0f;
            while (t < seconds) { yield return null; t += Time.unscaledDeltaTime; }
        }

        private static IEnumerator WaitWallSeconds(float seconds)
        {
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds) yield return null;
        }
    }
}
