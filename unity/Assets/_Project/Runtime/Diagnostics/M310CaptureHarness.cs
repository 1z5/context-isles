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
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using UnityEngine;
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

        private M310RgbaClipRecorder _activeRecorder;
        private bool _realtimePumpActive;
        private bool _captureAudioForRecorder;
        private int _realtimeFrameCounter;

        private int _frameDamageSum;
        private int _clipTotalDamage;
        private bool _clipEverPaused;
        private bool _clipEverModDraft;
        private readonly List<string> _frameAudioEvents = new List<string>(8);
        private readonly StringBuilder _csvBuilder = new StringBuilder(16384);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapIfRequested()
        {
            string[] args = Environment.GetCommandLineArgs();
            string outDir = null;
            string mode = "combat";
            string clip = "all";
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("--m310-capture-dir=", StringComparison.OrdinalIgnoreCase))
                    outDir = a.Substring("--m310-capture-dir=".Length);
                else if (a.StartsWith("--m310-mode=", StringComparison.OrdinalIgnoreCase))
                    mode = a.Substring("--m310-mode=".Length).ToLowerInvariant();
                else if (a.StartsWith("--m310-clip=", StringComparison.OrdinalIgnoreCase))
                    clip = a.Substring("--m310-clip=".Length).ToLowerInvariant();
            }

            if (string.IsNullOrEmpty(outDir)) return;

            var go = new GameObject("M310CaptureHarness");
            DontDestroyOnLoad(go);
            M310CaptureHarness harness = go.AddComponent<M310CaptureHarness>();
            harness._outputDir = outDir;
            harness._mode = mode;
            harness._clipSelection = clip;
        }

        private void Start()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            Directory.CreateDirectory(_outputDir);
            StartCoroutine(RunPipeline());
        }

        private void OnDestroy()
        {
            UnsubscribeSceneEvents();
            Time.captureDeltaTime = 0f;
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
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, -28f, 14f, 5.0f);
            yield return WaitReal(0.25f);

            yield return RecordRealtimeClip("m310b_expedition_realtime", RunM310bGenuineExpedition(), hudOn: true);
        }

        private IEnumerator RunM310bGenuineExpedition()
        {
            // Segment 1 (~2.2s): Walk from default Camp spawn to blue TideAnchor (-4.5, 8, -30) and trigger genuine [F].
            IslandWorldInteractable tideAnchor = FindInteractableByKind(WorldInteractableKind.TideAnchor);
            Vector3 anchorTarget = tideAnchor != null ? tideAnchor.transform.position : new Vector3(-4.5f, 8.0f, -30.0f);
            yield return WalkTowardWithOrbit(anchorTarget, 3.0f, 2.2f, -28f, -36f, 14f, 14f, 5.0f, 4.9f);
            _mover.SetExternalInputOverride(false);
            yield return WaitReal(0.30f);

            if (tideAnchor != null)
            {
                _expedition.TriggerInteractable(tideAnchor);
            }
            else
            {
                _expedition.StartComputeTide("exp_m310b_expedition");
            }
            _encounter.SetAutoReviveOnZeroHp(true);
            yield return WaitReal(0.35f);

            // Segment 2 (~3.4s): Walk east past Observation Desk & Telescope through Observatory Porch onto ramp top.
            yield return WalkTowardWithOrbit(new Vector3(2.2f, 8.08f, -28.0f), 2.2f, 0.9f, -36f, 74f, 14f, 13f, 4.9f, 4.8f);
            yield return WalkTowardWithOrbit(new Vector3(9.0f, 8.08f, -24.5f), 2.4f, 0.85f, 74f, -8f, 13f, 13f, 4.8f, 4.8f);

            // Segment 3 (~3.6s): Run downhill down Ramp_CampToMeadow with a genuine mid-ramp jump at z ≈ -18.5!
            yield return WalkDownRampWithMidJump(
                destination: new Vector3(9.0f, 0.08f, -6.8f),
                maxSeconds: 4.5f,
                arriveRadius: 0.95f,
                jumpTriggerZ: -18.5f,
                yaw0: -8f, yaw1: -18f, pitch0: 13f, pitch1: 14f, dist0: 4.8f, dist1: 5.0f);

            // Step cleanly onto ramp-foot earth trail toward Meadow clearing.
            yield return WalkTowardWithOrbit(new Vector3(6.8f, 0.08f, -5.0f), 1.4f, 0.8f, -18f, -46f, 14f, 16f, 5.0f, 5.2f);
            _mover.SetExternalInputOverride(false);

            // Segment 4 (~5.5s): Engage live Meadow Slime404s spawned from Camp: first strike -> Low E orb -> R Handoff -> Claude follow-up.
            yield return WaitReal(0.20f);
            _encounter.TriggerNormalAttack();
            yield return WaitReal(0.45f);
            _encounter.ExecuteSkillE(EffortTier.Low);
            yield return WaitUntilChargeOrbGoldenWindow(0.70f, 3.2f);
            yield return null;
            _encounter.ExecuteHandoffR();
            yield return WaitReal(0.42f);
            if (!_expedition.IsModDraftOpen)
            {
                _encounter.TriggerNormalAttack();
                yield return WaitReal(0.40f);
            }
            if (!_expedition.IsModDraftOpen)
            {
                _encounter.TriggerNormalAttack();
                yield return WaitReal(0.50f);
            }

            // Segment 5 (~2.5s): Smoothly pan camera back toward ramp foot & Observatory Porch to confirm way home.
            yield return PanOrbitSmooth(1.1f, -46f, 155f, 16f, 10f, 5.2f, 5.2f);
            yield return WaitReal(1.4f);
        }

        private IEnumerator WalkDownRampWithMidJump(
            Vector3 destination,
            float maxSeconds,
            float arriveRadius,
            float jumpTriggerZ,
            float yaw0, float yaw1, float pitch0, float pitch1, float dist0, float dist1)
        {
            float elapsed = 0f;
            float safeDur = Mathf.Max(0.1f, maxSeconds);
            bool jumpQueued = false;
            int jumpCount = 0;
            bool jumpedFrameGliding = false;
            float startJumpY = 0f;
            float maxJumpHeight = 0f;

            Action onJumped = () => jumpCount++;
            _mover.Jumped += onJumped;
            try
            {
                while (elapsed < maxSeconds)
                {
                    float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDur));
                    _cameraRig.SetExternalOrbit(true, Mathf.LerpAngle(yaw0, yaw1, u), Mathf.Lerp(pitch0, pitch1, u), Mathf.Lerp(dist0, dist1, u));

                    Vector3 to = destination - _mover.transform.position;
                    to.y = 0f;
                    if (to.magnitude <= arriveRadius && _mover.IsGrounded) break;

                    Vector3 dir = to.sqrMagnitude > 0.0001f ? to.normalized : Vector3.forward;
                    Transform camTr = _mainCam != null ? _mainCam.transform : _cameraRig.transform;
                    Vector3 f = camTr.forward; f.y = 0f; f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
                    Vector3 r = camTr.right; r.y = 0f; r = r.sqrMagnitude > 1e-4f ? r.normalized : Vector3.right;
                    Vector2 moveVec = new Vector2(Vector3.Dot(dir, r), Vector3.Dot(dir, f));

                    bool triggerJumpNow = !jumpQueued && _mover.transform.position.z >= jumpTriggerZ;
                    if (triggerJumpNow)
                    {
                        jumpQueued = true;
                        startJumpY = _mover.transform.position.y;
                    }

                    _mover.SetExternalInputOverride(true, moveVec, queueJump: triggerJumpNow, queueDodge: false);
                    yield return null;

                    if (triggerJumpNow) jumpedFrameGliding = _mover.IsGliding;
                    if (jumpQueued)
                    {
                        maxJumpHeight = Mathf.Max(maxJumpHeight, _mover.transform.position.y - startJumpY);
                    }

                    elapsed += Time.unscaledDeltaTime;
                }
            }
            finally
            {
                _mover.Jumped -= onJumped;
                _mover.SetExternalInputOverride(false);
            }

            Debug.Log($"[ContextIsles M310Capture] Mid-ramp downhill jump: triggered={jumpQueued}, jumpCount={jumpCount}, firstFrameGliding={jumpedFrameGliding}, apexAboveStart={maxJumpHeight:F3}m");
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

        private IEnumerator PanOrbitSmooth(float duration, float yaw0, float yaw1, float pitch0, float pitch1, float dist0, float dist1)
        {
            float t = 0f;
            float safeDur = Mathf.Max(0.05f, duration);
            while (t < safeDur)
            {
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / safeDur));
                _cameraRig.SetExternalOrbit(true, Mathf.LerpAngle(yaw0, yaw1, u), Mathf.Lerp(pitch0, pitch1, u), Mathf.Lerp(dist0, dist1, u));
                yield return null;
                t += Time.unscaledDeltaTime;
            }
            _cameraRig.SetExternalOrbit(true, yaw1, pitch1, dist1);
        }

        private IEnumerator WalkTowardWithOrbit(
            Vector3 destination, float maxSeconds, float arriveRadius,
            float yaw0, float yaw1, float pitch0, float pitch1, float dist0, float dist1)
        {
            float elapsed = 0f;
            float safeDur = Mathf.Max(0.1f, maxSeconds);
            while (elapsed < maxSeconds)
            {
                float u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / safeDur));
                _cameraRig.SetExternalOrbit(true, Mathf.LerpAngle(yaw0, yaw1, u), Mathf.Lerp(pitch0, pitch1, u), Mathf.Lerp(dist0, dist1, u));

                Vector3 to = destination - _mover.transform.position;
                to.y = 0f;
                if (to.magnitude <= arriveRadius) break;
                Vector3 dir = to.normalized;
                Transform camTr = _mainCam != null ? _mainCam.transform : _cameraRig.transform;
                Vector3 f = camTr.forward; f.y = 0f; f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
                Vector3 r = camTr.right; r.y = 0f; r = r.sqrMagnitude > 1e-4f ? r.normalized : Vector3.right;
                _mover.SetExternalInputOverride(true, new Vector2(Vector3.Dot(dir, r), Vector3.Dot(dir, f)), false, false);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            _mover.SetExternalInputOverride(false);
        }

        private void QueueDeferredStill(string fileName)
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

        private IEnumerator LoadFreshMainIslandAsync(string clipTag, bool startTide = true)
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

        private IEnumerator RecordRealtimeClip(string clipName, IEnumerator body, bool hudOn)
        {
            Time.captureDeltaTime = 0f;
            _clipTotalDamage = 0;
            _clipEverPaused = false;
            _clipEverModDraft = false;
            _realtimeFrameCounter = 0;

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
            if (_clipTotalDamage <= 0)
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
            var sb = new StringBuilder(256);
            sb.Append("{\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"clipName\": \"{0}\",\n", clipName);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"hudOn\": {0},\n", hudOn ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"frames\": {0},\n", recorder.RecordedFrames);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fps\": {0},\n", recorder.FinalFps);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"totalDamageDealt\": {0},\n", _clipTotalDamage);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"audioEventCount\": {0},\n", recorder.AudioEventCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"everPaused\": {0},\n", _clipEverPaused ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"everModDraftOpen\": {0}\n", _clipEverModDraft ? "true" : "false");
            sb.Append("}\n");
            File.WriteAllText(Path.Combine(_outputDir, clipName + ".verification.json"), sb.ToString(), new UTF8Encoding(false));
        }

        private void SubscribeSceneEvents()
        {
            if (_audioPlayer != null) _audioPlayer.CuePlayed += HandleAudioCuePlayed;
            if (_encounter != null) _encounter.DamageDealt += HandleDamageDealt;
        }

        private void UnsubscribeSceneEvents()
        {
            if (_audioPlayer != null) _audioPlayer.CuePlayed -= HandleAudioCuePlayed;
            if (_encounter != null) _encounter.DamageDealt -= HandleDamageDealt;
        }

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
            _cameraRig.enabled = true;
            _cameraRig.SetExternalOrbit(true, yaw, pitch, dist);
            yield return WaitReal(settle);
            yield return SaveStill(file);
        }

        private IEnumerator WalkToward(Vector3 destination, float maxSeconds, float arriveRadius)
        {
            float elapsed = 0f;
            while (elapsed < maxSeconds)
            {
                Vector3 to = destination - _mover.transform.position;
                to.y = 0f;
                if (to.magnitude <= arriveRadius) break;
                Vector3 dir = to.normalized;
                Transform camTr = _mainCam != null ? _mainCam.transform : _cameraRig.transform;
                Vector3 f = camTr.forward; f.y = 0f; f = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
                Vector3 r = camTr.right; r.y = 0f; r = r.sqrMagnitude > 1e-4f ? r.normalized : Vector3.right;
                _mover.SetExternalInputOverride(true, new Vector2(Vector3.Dot(dir, r), Vector3.Dot(dir, f)), false, false);
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }
            _mover.SetExternalInputOverride(false);
        }

        private IEnumerator SaveStill(string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) yield break;
            File.WriteAllBytes(Path.Combine(_outputDir, fileName), tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log($"[ContextIsles M310Capture] Saved still: {fileName}");
        }

        private void SetFixedCamera(Vector3 camPos, Vector3 lookAt)
        {
            _cameraRig.enabled = false;
            if (_mainCam != null)
            {
                _mainCam.transform.position = camPos;
                _mainCam.transform.LookAt(lookAt, Vector3.up);
            }
        }

        private void RestoreOrbitCamera()
        {
            if (_cameraRig != null) _cameraRig.enabled = true;
        }

        private void SetHudEnabled(bool enabled)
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

        private IEnumerator SetPixelResolution(int targetW, int targetH)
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

        private static IEnumerator WaitReal(float seconds)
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
