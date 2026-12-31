using System.Collections;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Diagnostics
{
    /// <summary>
    /// M3.10d.1 A/B Claude Camp half-body 2D portrait comparison (`--m310-clip=m310d1`) plus fast
    /// multi-resolution & UI verification stills (`--m310-clip=m310d1-screens`).
    /// Measures true screen-pixel aspect ratios via LastCampBustScreenPixelRect and verifies standalone
    /// same-frame W-release + virtual Key.F coast-safe persistence.
    /// </summary>
    internal sealed class M310dComparisonCapture
    {
        private static readonly Vector3 CampSpawnPos = new Vector3(0f, 8.08f, -37.0f);
        private static readonly Vector3 AroundTerminalWaypoint = new Vector3(2.75f, 8.08f, -32.8f);
        private static readonly Vector3 DuoVantagePos = new Vector3(2.64f, 8.08f, -28.52f);
        private static readonly Vector3 RunStartPos = new Vector3(2.64f, 8.08f, -30.22f);

        private readonly M310CaptureHarness _harness;

        public M310dComparisonCapture(M310CaptureHarness harness)
        {
            _harness = harness;
        }

        public IEnumerator RunAllM310d1Captures()
        {
            // Standalone Bug #1 verification probes (same-frame W-release + virtual Key.F) on isolated fresh loads.
            bool wfControlAOk = false;
            yield return RunStandaloneSameFrameWFProbe(bustExperimentEnabled: false, result => wfControlAOk = result);

            yield return _harness.LoadFreshMainIslandAsync("m310d1_compare_a", startTide: false);
            yield return PrepareCampCompareStart(bustExperimentEnabled: false);
            yield return _harness.RecordRealtimeClip(
                "m310d1_compare_A_ui_only",
                RunCampCompareSequence(bustExperimentEnabled: false, stillFileName: "m310d1_compare_A_chat.png", sameFrameWFResult: wfControlAOk),
                hudOn: true,
                expectCombatDamage: false);

            bool wfControlBOk = false;
            yield return RunStandaloneSameFrameWFProbe(bustExperimentEnabled: true, result => wfControlBOk = result);

            yield return _harness.LoadFreshMainIslandAsync("m310d1_compare_b", startTide: false);
            yield return PrepareCampCompareStart(bustExperimentEnabled: true);
            yield return _harness.RecordRealtimeClip(
                "m310d1_compare_B_bust_portrait",
                RunCampCompareSequence(bustExperimentEnabled: true, stillFileName: "m310d1_compare_B_chat.png", sameFrameWFResult: wfControlBOk),
                hudOn: true,
                expectCombatDamage: false);

            yield return _harness.LoadFreshMainIslandAsync("m310d1_claude_back", startTide: false);
            yield return PrepareClaudeBackRunStart();
            yield return _harness.RecordRealtimeClip(
                "m310d1_claude_back_run_stop",
                RunClaudeBackRunStopSequence(),
                hudOn: false,
                expectCombatDamage: false);
        }

        public IEnumerator RunMultiResAndUiStills(int explicitWidth, int explicitHeight)
        {
            int[] targetWidths = explicitWidth > 0 && explicitHeight > 0 ? new[] { explicitWidth } : new[] { 1440, 1600, 2160 };
            int[] targetHeights = explicitWidth > 0 && explicitHeight > 0 ? new[] { explicitHeight } : new[] { 900, 900, 900 };

            for (int i = 0; i < targetWidths.Length; i++)
            {
                int w = targetWidths[i], h = targetHeights[i];
                yield return _harness.SetPixelResolution(w, h);
                yield return _harness.LoadFreshMainIslandAsync($"m310d1_screen_{w}x{h}", startTide: false);
                _harness.SetHudEnabled(true);
                if (_harness.CombatHud != null) _harness.CombatHud.EnableCampBustPortraitExperiment = true;
                if (_harness.Switcher != null) _harness.Switcher.SwitchToIndex(0);

                // Save welcome banner still at standard 16:9 (1600x900) or if not yet created.
                string welcomePath = System.IO.Path.Combine(_harness.OutputDir, "m310d1_welcome_banner.png");
                if ((w == 1600 && h == 900) || !System.IO.File.Exists(welcomePath))
                {
                    _harness.CameraHelper.SnapOrbit(22f, 11f, 4.9f);
                    yield return M310CaptureHarness.WaitReal(0.25f);
                    yield return _harness.SaveStill("m310d1_welcome_banner.png");
                }

                // Move cleanly to duo vantage, trigger real virtual Key.F, verify true screen-pixel aspect & save screen still.
                CampPartnerNpc campNpc = Object.FindAnyObjectByType<CampPartnerNpc>();
                CampPartnerPerformanceDirector director = campNpc != null ? campNpc.GetComponentInChildren<CampPartnerPerformanceDirector>(true) : null;
                Vector3 toNpc = campNpc != null ? (campNpc.transform.position - DuoVantagePos) : new Vector3(0.58f, 0f, 0.81f);
                toNpc.y = 0f;
                _harness.Mover.TeleportTo(DuoVantagePos, toNpc.normalized);
                _harness.CameraHelper.SnapOrbit(18f, 7.5f, 2.75f);
                yield return M310CaptureHarness.WaitReal(0.70f);

                yield return _harness.TriggerCampChatViaVirtualF($"screen_{w}x{h}", campNpc, director);
                yield return M310CaptureHarness.WaitReal(0.25f);
                VerifyBustStateDuringChat(bustExperimentEnabled: true, $"screen_{w}x{h}");
                yield return _harness.SaveStill($"m310d1_screen_{w}x{h}.png");
            }

            // Capture Bug #2 still at standard 16:9 (1600x900) via genuine natural Key.Digit2 switch banter (zero synthetic injection!).
            string swapPath = System.IO.Path.Combine(_harness.OutputDir, "m310d1_swap_near_anchor.png");
            if (explicitWidth == 0 || explicitWidth == 1600 || !System.IO.File.Exists(swapPath))
            {
                if (explicitWidth == 0) yield return _harness.SetPixelResolution(1600, 900);
                bool naturalSwitchFired = false;
                for (int attempt = 0; attempt < 6 && !naturalSwitchFired; attempt++)
                {
                    yield return _harness.LoadFreshMainIslandAsync($"m310d1_swap_near_anchor_{attempt}", startTide: false);
                    _harness.SetHudEnabled(true);
                    if (_harness.CombatHud != null) _harness.CombatHud.EnableCampBustPortraitExperiment = true;
                    if (_harness.Switcher != null) _harness.Switcher.SwitchToIndex(0);

                    IslandWorldInteractable tideAnchor = _harness.FindInteractable(WorldInteractableKind.TideAnchor);
                    Vector3 anchorPos = tideAnchor != null ? tideAnchor.transform.position : new Vector3(-4.5f, 8.0f, -30.0f);
                    Vector3 standPos = anchorPos + new Vector3(1.5f, 0.08f, -1.0f);
                    _harness.Mover.TeleportTo(standPos, (anchorPos - standPos).normalized);
                    _harness.CameraHelper.SnapOrbit(-42f, 13f, 4.4f);
                    yield return M310CaptureHarness.WaitReal(0.30f);

                    yield return _harness.PressVirtualKey(Key.Digit2);
                    yield return M310CaptureHarness.WaitReal(0.12f);
                    naturalSwitchFired = _harness.CombatHud != null && _harness.CombatHud.HasActiveDialogueBubble;
                }

                if (!naturalSwitchFired)
                {
                    Debug.LogWarning("[ContextIsles M310d] Natural 55% switch banter did not roll after 6 attempts; saving real swap still without synthetic dialogue.");
                }
                if (_harness.CombatHud != null && (_harness.CombatHud.IsCampBustPortraitVisible || _harness.CombatHud.IsCampDialogueActive))
                {
                    _harness.FlagAssertionFailure("[m310d1-screens] Key.Digit2 near TideAnchor unexpectedly showed Camp bust or IsCampDialogueActive!");
                }
                if (_harness.ExpeditionHud != null && !_harness.ExpeditionHud.IsInteractPromptVisible)
                {
                    _harness.FlagAssertionFailure("[m310d1-screens] TideAnchor [F] prompt was hidden during switch subtitle!");
                }

                yield return _harness.SaveStill("m310d1_swap_near_anchor.png");
            }
        }

        public IEnumerator RunReturnPathStills(int explicitWidth, int explicitHeight)
        {
            int w = explicitWidth > 0 && explicitHeight > 0 ? explicitWidth : 1600;
            int h = explicitWidth > 0 && explicitHeight > 0 ? explicitHeight : 900;
            bool isPrimaryRes = (w == 1600 && h == 900) || explicitWidth <= 0;
            yield return _harness.SetPixelResolution(w, h);

            string abandonedPath = System.IO.Path.Combine(_harness.OutputDir, "m310d1_return_abandoned.png");
            if (isPrimaryRes || !System.IO.File.Exists(abandonedPath))
            {
                yield return CaptureAbandonedReturnStill();
            }

            string defeatPath = System.IO.Path.Combine(_harness.OutputDir, "m310d1_return_defeat.png");
            if (isPrimaryRes || !System.IO.File.Exists(defeatPath))
            {
                yield return CaptureDefeatReturnStill();
            }

            yield return CaptureVictoryReturnAndManualChatStills(w, h, isPrimaryRes);
        }

        private IEnumerator EnterTideViaVirtualF(string tag)
        {
            yield return _harness.LoadFreshMainIslandAsync(tag, startTide: false);
            _harness.SetHudEnabled(true);
            if (_harness.CombatHud != null) _harness.CombatHud.EnableCampBustPortraitExperiment = true;
            if (_harness.Switcher != null) _harness.Switcher.SwitchToIndex(0);

            IslandWorldInteractable anchor = _harness.FindInteractable(WorldInteractableKind.TideAnchor);
            Vector3 anchorPos = anchor != null ? anchor.transform.position : new Vector3(-4.5f, 8.0f, -30.0f);
            _harness.Mover.TeleportTo(anchorPos + new Vector3(1.4f, 0.08f, -1.2f), Vector3.forward);
            _harness.CameraHelper.SnapOrbit(-42f, 13f, 4.4f);
            yield return M310CaptureHarness.WaitReal(0.25f);
            yield return _harness.PressVirtualKey(Key.F);
            yield return M310CaptureHarness.WaitReal(0.15f);
            if (_harness.Expedition.RunState.Phase != ExpeditionPhase.TideActive)
            {
                _harness.FlagAssertionFailure($"[{tag}] Virtual Key.F failed to launch ComputeTide.");
            }
        }

        private IEnumerator CaptureAbandonedReturnStill()
        {
            yield return EnterTideViaVirtualF("m310d1_ret_abandon");
            yield return _harness.PressVirtualKey(Key.F);
            yield return M310CaptureHarness.WaitReal(0.15f);
            if (!_harness.Expedition.IsSettlementOpen) _harness.FlagAssertionFailure("[ret_abandon] Second virtual Key.F failed to open Abandon settlement.");
            yield return _harness.PressVirtualKey(Key.Enter);
            yield return M310CaptureHarness.WaitReal(0.35f);

            if (_harness.CombatHud.IsCampBustPortraitVisible || (_harness.CombatHud.ActiveDialogue?.IsExplicitCampChat ?? false))
            {
                _harness.FlagAssertionFailure($"[ret_abandon] Abandoned return illegally showed bust/explicit chat! bust={_harness.CombatHud.IsCampBustPortraitVisible}");
            }
            yield return _harness.SaveStill("m310d1_return_abandoned.png");
        }

        private IEnumerator CaptureDefeatReturnStill()
        {
            yield return EnterTideViaVirtualF("m310d1_ret_defeat");
            _harness.Encounter.SetAutoReviveOnZeroHp(false);
            _harness.Encounter.ResolveEnemyHazard(9971, _harness.Mover.transform.position, 12f, false, 99999);
            yield return M310CaptureHarness.WaitReal(0.20f);
            if (!_harness.Expedition.IsSettlementOpen) _harness.FlagAssertionFailure("[ret_defeat] Defeat failed to open settlement.");
            yield return _harness.PressVirtualKey(Key.Enter);
            yield return M310CaptureHarness.WaitReal(0.35f);

            if (_harness.CombatHud.IsCampBustPortraitVisible || (_harness.CombatHud.ActiveDialogue?.IsExplicitCampChat ?? false))
            {
                _harness.FlagAssertionFailure("[ret_defeat] Defeat auto-return illegally showed big bust!");
            }
            if (!_harness.CombatHud.HasActiveDialogueBubble) _harness.FlagAssertionFailure("[ret_defeat] Expected compact defeat subtitle on return.");
            yield return _harness.SaveStill("m310d1_return_defeat.png");
        }

        private IEnumerator CaptureVictoryReturnAndManualChatStills(int w, int h, bool isPrimaryRes)
        {
            yield return EnterTideViaVirtualF($"m310d1_ret_victory_{w}x{h}");
            var boss = _harness.Encounter.Boss;
            _harness.Mover.TeleportTo(boss.transform.position - Vector3.forward * 3.2f + Vector3.up * 0.08f, Vector3.forward);
            _harness.CameraHelper.SnapOrbit(0f, 15f, 5.2f);
            yield return M310CaptureHarness.WaitReal(0.25f);

            boss.PauseAiForTest(true);
            for (int i = 0; i < 5; i++) _harness.Encounter.TokenPool.GainFromNormalSwing(3);
            boss.ApplyDamage(boss.CurrentHp - 1, 0, false);
            bool castOk = _harness.Encounter.ExecuteBurstQ();
            if (!castOk) _harness.FlagAssertionFailure("[ret_victory] DeepSeek ExecuteBurstQ failed.");

            float deadline = Time.realtimeSinceStartup + 8.0f;
            while ((!_harness.Expedition.IsSettlementOpen || _harness.Expedition.IsBurstCinematicPlaying)
                   && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            if (!_harness.Expedition.IsSettlementOpen || _harness.Expedition.IsBurstCinematicPlaying)
            {
                _harness.FlagAssertionFailure($"[ret_victory] Boss Q finisher did not finish cutscene & open Victory settlement (settlement={_harness.Expedition.IsSettlementOpen}, burstPlaying={_harness.Expedition.IsBurstCinematicPlaying}).");
            }
            if (_harness.Expedition.SaveData.LastRunSkillCastCount != 1)
            {
                _harness.FlagAssertionFailure($"[ret_victory] Expected persisted LastRunSkillCastCount==1 after DeepSeek Q finisher, got {_harness.Expedition.SaveData.LastRunSkillCastCount}.");
            }

            yield return M310CaptureHarness.WaitReal(0.20f);
            yield return _harness.PressVirtualKey(Key.Enter);
            yield return M310CaptureHarness.WaitReal(0.40f);

            if (_harness.Expedition.RunState.Phase != ExpeditionPhase.CampCasual || _harness.Expedition.IsSettlementOpen)
            {
                _harness.FlagAssertionFailure($"[ret_victory] Virtual Key.Enter failed to confirm settlement & return to CampCasual (phase={_harness.Expedition.RunState.Phase}, settlement={_harness.Expedition.IsSettlementOpen}).");
            }

            string returnText = _harness.CombatHud.ActiveDialogue?.Text ?? string.Empty;
            if (_harness.CombatHud.IsCampBustPortraitVisible || (_harness.CombatHud.ActiveDialogue?.IsExplicitCampChat ?? false))
            {
                _harness.FlagAssertionFailure("[ret_victory] Victory auto-return illegally showed big bust!");
            }
            if (!_harness.CombatHud.HasActiveDialogueBubble || returnText.Contains("平 A") || !returnText.Contains("结晶"))
            {
                _harness.FlagAssertionFailure($"[ret_victory] Unexpected victory return subtitle: '{returnText}'");
            }

            Debug.Log($"[ContextIsles M310d] Victory return ({w}x{h}): skillCount={_harness.Expedition.SaveData.LastRunSkillCastCount}, text='{returnText}'");
            yield return _harness.SaveStill($"m310d1_return_victory_{w}x{h}.png");
            if (isPrimaryRes) yield return _harness.SaveStill("m310d1_return_victory_long.png");

            string manualPath = System.IO.Path.Combine(_harness.OutputDir, "m310d1_manual_chat_after_return.png");
            if (isPrimaryRes || !System.IO.File.Exists(manualPath))
            {
                float waitClear = Time.realtimeSinceStartup + 5.5f;
                while (_harness.CombatHud.HasActiveDialogueBubble && Time.realtimeSinceStartup < waitClear) yield return null;

                CampPartnerNpc campNpc = Object.FindAnyObjectByType<CampPartnerNpc>();
                CampPartnerPerformanceDirector director = campNpc != null ? campNpc.GetComponentInChildren<CampPartnerPerformanceDirector>(true) : null;
                Vector3 toNpc = campNpc != null ? (campNpc.transform.position - DuoVantagePos) : new Vector3(0.58f, 0f, 0.81f);
                toNpc.y = 0f;
                _harness.Mover.TeleportTo(DuoVantagePos, toNpc.normalized);
                _harness.CameraHelper.SnapOrbit(18f, 7.5f, 2.75f);
                yield return M310CaptureHarness.WaitReal(0.65f);

                yield return _harness.TriggerCampChatViaVirtualF("manual_chat_after_return", campNpc, director);
                yield return M310CaptureHarness.WaitReal(0.25f);
                if (!_harness.CombatHud.IsCampBustPortraitVisible || !(_harness.CombatHud.ActiveDialogue?.IsExplicitCampChat ?? false))
                {
                    _harness.FlagAssertionFailure("[manual_chat_after_return] Manual virtual Key.F after victory return failed to display Option B Claude bust!");
                }
                yield return _harness.SaveStill("m310d1_manual_chat_after_return.png");
            }
        }

        private IEnumerator RunStandaloneSameFrameWFProbe(bool bustExperimentEnabled, System.Action<bool> onResult)
        {
            yield return _harness.LoadFreshMainIslandAsync(bustExperimentEnabled ? "m310d1_wf_b" : "m310d1_wf_a", startTide: false);
            _harness.SetHudEnabled(true);
            if (_harness.CombatHud != null) _harness.CombatHud.EnableCampBustPortraitExperiment = bustExperimentEnabled;
            if (_harness.Switcher != null) _harness.Switcher.SwitchToIndex(0);

            _harness.Mover.SetExternalInputOverride(false);
            _harness.Mover.TeleportTo(RunStartPos, Vector3.forward);
            _harness.CameraHelper.SnapOrbit(0f, 16f, 5.0f);
            yield return M310CaptureHarness.WaitReal(0.25f);

            _harness.SetVirtualKeys(Key.W);
            float runDeadline = Time.realtimeSinceStartup + 1.8f;
            while (_harness.Mover.transform.position.z < -28.52f && Time.realtimeSinceStartup < runDeadline) yield return null;

            // Exact same-frame release of W + virtual Key.F press (0-frame gap), then zero further input for 0.55s.
            _harness.SetVirtualKeys(Key.F);
            yield return null;
            _harness.SetVirtualKeys();

            bool stayedVisible = true;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < 0.55f)
            {
                yield return null;
                bool dialogOk = _harness.CombatHud != null && _harness.CombatHud.HasActiveDialogueBubble && _harness.CombatHud.IsCampDialogueActive;
                bool bustOk = _harness.CombatHud != null && _harness.CombatHud.IsCampBustPortraitVisible == bustExperimentEnabled;
                if (!dialogOk || !bustOk) { stayedVisible = false; break; }
            }

            if (!stayedVisible)
            {
                _harness.FlagAssertionFailure($"[m310d1] Standalone same-frame W-release + Key.F vanished before 0.5s (bust={bustExperimentEnabled})!");
            }

            Debug.Log($"[ContextIsles M310d] Standalone same-frame W+F probe (bust={bustExperimentEnabled}): visibleAfterHalfSec={stayedVisible}");
            onResult(stayedVisible);
        }

        private IEnumerator PrepareCampCompareStart(bool bustExperimentEnabled)
        {
            _harness.SetHudEnabled(true);
            if (_harness.CombatHud != null) _harness.CombatHud.EnableCampBustPortraitExperiment = bustExperimentEnabled;
            if (_harness.Switcher != null) _harness.Switcher.SwitchToIndex(0);

            CampPartnerNpc campNpc = Object.FindAnyObjectByType<CampPartnerNpc>();
            Vector3 toNpc = campNpc != null ? (campNpc.transform.position - CampSpawnPos) : new Vector3(0.35f, 0f, 0.94f);
            toNpc.y = 0f;
            float startYaw = Mathf.Atan2(toNpc.x, toNpc.z) * Mathf.Rad2Deg;

            _harness.Mover.TeleportTo(CampSpawnPos, toNpc.normalized);
            _harness.CameraHelper.SnapOrbit(startYaw, 11f, 4.9f);
            yield return M310CaptureHarness.WaitReal(0.45f);
            _harness.CameraHelper.ResetMotionMetrics();
        }

        private IEnumerator RunCampCompareSequence(bool bustExperimentEnabled, string stillFileName, bool sameFrameWFResult)
        {
            _harness.SetHudEnabled(true);
            _harness.RecordM310dSameFrameWF(sameFrameWFResult);
            if (_harness.CombatHud != null) _harness.CombatHud.EnableCampBustPortraitExperiment = bustExperimentEnabled;

            CampPartnerNpc campNpc = Object.FindAnyObjectByType<CampPartnerNpc>();
            CampPartnerPerformanceDirector director = campNpc != null ? campNpc.GetComponentInChildren<CampPartnerPerformanceDirector>(true) : null;

            yield return M310CaptureHarness.WaitReal(0.45f);
            yield return _harness.CameraHelper.WalkTowardSmoothOrbit(AroundTerminalWaypoint, 1.35f, 0.65f, 14f, 9.5f, 3.8f, 1.15f);
            yield return _harness.CameraHelper.WalkTowardSmoothOrbit(DuoVantagePos, 1.65f, 0.35f, 18f, 7.5f, 2.75f, 1.25f);
            _harness.Mover.SetExternalInputOverride(false);
            yield return M310CaptureHarness.WaitReal(0.95f);

            int audioBeforeChat = _harness.CurrentClipAudioEventCount;
            yield return _harness.TriggerCampChatViaVirtualF(bustExperimentEnabled ? "m310d1_compare_B" : "m310d1_compare_A", campNpc, director);
            yield return M310CaptureHarness.WaitReal(0.35f);

            bool liveAudioHeard = _harness.CurrentClipAudioEventCount > audioBeforeChat;
            _harness.RecordM310dLiveCampAudio(liveAudioHeard);
            if (!liveAudioHeard) _harness.FlagAssertionFailure($"[m310d1] Expected live Cue_CampChat after virtual Key.F (bust={bustExperimentEnabled}).");

            _harness.QueueDeferredStill(stillFileName);
            yield return null;
            yield return null;

            VerifyBustStateDuringChat(bustExperimentEnabled, bustExperimentEnabled ? "compare_B" : "compare_A");
            yield return M310CaptureHarness.WaitReal(1.85f);

            yield return _harness.CameraHelper.PanOrbitFromCurrent(0.55f, 46f, 9.5f, 3.65f);
            yield return null;
            yield return null;

            bool dismissedCleanly = _harness.CombatHud != null && !_harness.CombatHud.IsCampBustPortraitVisible && !_harness.CombatHud.HasActiveDialogueBubble;
            _harness.RecordM310dBustDismissed(dismissedCleanly);
            if (!dismissedCleanly) _harness.FlagAssertionFailure("[m310d1] Camp dialogue/bust did NOT dismiss cleanly on camera turn!");

            Vector3 posBeforeWalkAway = _harness.Mover.transform.position;
            yield return _harness.CameraHelper.WalkTowardSmoothOrbit(new Vector3(0.4f, 8.08f, -31.8f), 1.45f, 0.55f, 64f, 11f, 4.5f, 1.35f);
            _harness.Mover.SetExternalInputOverride(false);
            if (Vector3.Distance(posBeforeWalkAway, _harness.Mover.transform.position) < 0.6f) _harness.FlagAssertionFailure("[m310d1] Walk away after dismiss blocked.");
            yield return M310CaptureHarness.WaitReal(0.35f);
        }

        private void VerifyBustStateDuringChat(bool bustExperimentEnabled, string tag)
        {
            CombatHudController hud = _harness.CombatHud;
            bool bustVisible = hud != null && hud.IsCampBustPortraitVisible;
            float? aspectDelta = null;

            if (bustVisible && hud != null)
            {
                Rect screenRect = hud.LastCampBustScreenPixelRect;
                float drawAspect = screenRect.height > 0.01f ? screenRect.width / screenRect.height : 0f;
                if (hud.PortraitProvider != null
                    && hud.PortraitProvider.TryResolvePortrait(CharacterIds.Claude, CharacterEmotion.Happy, out Sprite sp, out _)
                    && sp != null && sp.textureRect.height > 0.01f)
                {
                    float srcAspect = sp.textureRect.width / sp.textureRect.height;
                    aspectDelta = Mathf.Abs(drawAspect - srcAspect);
                }

                float sw = Screen.width > 0 ? Screen.width : 1280f;
                if (screenRect.x < sw * 0.45f) _harness.FlagAssertionFailure($"[{tag}] Claude bust must stay right-anchored (screenX={screenRect.x:F1}, sw={sw:F0}).");
                if (aspectDelta.HasValue && aspectDelta.Value >= 0.002f) _harness.FlagAssertionFailure($"[{tag}] Screen-pixel bust aspect distorted (delta={aspectDelta.Value:F5}).");
            }

            _harness.RecordM310dBustMetrics(bustVisible, aspectDelta);
            if (bustExperimentEnabled && !bustVisible) _harness.FlagAssertionFailure($"[{tag}] Expected IsCampBustPortraitVisible == true!");
            else if (!bustExperimentEnabled && bustVisible) _harness.FlagAssertionFailure($"[{tag}] Expected IsCampBustPortraitVisible == false!");
            Debug.Log($"[ContextIsles M310d] [{tag}] screen={Screen.width}x{Screen.height}, visible={bustVisible}, screenRect={hud?.LastCampBustScreenPixelRect}, aspectDelta={aspectDelta?.ToString("F5") ?? "null"}");
        }

        private IEnumerator PrepareClaudeBackRunStart()
        {
            _harness.SetHudEnabled(false);
            if (_harness.Switcher != null) _harness.Switcher.SwitchToIndex(1);
            yield return null;
            _harness.Mover.TeleportTo(new Vector3(0.5f, 0.08f, -10.5f), Vector3.forward);
            _harness.CameraHelper.SnapOrbit(0f, 11f, 3.8f);
            yield return M310CaptureHarness.WaitReal(0.40f);
            _harness.CameraHelper.ResetMotionMetrics();
        }

        private IEnumerator RunClaudeBackRunStopSequence()
        {
            _harness.SetHudEnabled(false);
            yield return _harness.CameraHelper.WalkTowardSmoothOrbit(new Vector3(0.5f, 0.08f, -4.8f), 0.90f, 0.5f, 0f, 11f, 3.7f, 0.90f);
            _harness.QueueDeferredStill("m310d1_claude_back_run.png");
            yield return _harness.CameraHelper.WalkTowardSmoothOrbit(new Vector3(0.5f, 0.08f, -1.6f), 0.55f, 0.5f, 6f, 11f, 3.7f, 0.55f);
            yield return _harness.CameraHelper.WalkTowardSmoothOrbit(new Vector3(4.8f, 0.08f, 1.8f), 1.10f, 0.6f, 36f, 11f, 3.7f, 1.10f);
            yield return _harness.CameraHelper.WalkTowardSmoothOrbit(new Vector3(0.8f, 0.08f, 6.2f), 1.30f, 0.6f, -22f, 11f, 3.7f, 1.30f);
            _harness.Mover.SetExternalInputOverride(false);
            yield return M310CaptureHarness.WaitReal(1.25f);
        }
    }
}
