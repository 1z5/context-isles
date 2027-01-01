using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Domain.Progression;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// M3.10d.1 PlayMode regressions covering:
    /// - Control A / Control B dialogue & aspect-preserving bust behavior
    /// - Bug #1: 30/60/120 Hz same-frame W-release + virtual Key.F coast-safe persistence (both A & B) + fresh-input/turn dismiss
    /// - Bug #2: Key.Digit2 character switch near TideAnchor never shows big bust, keeps Tide [F] prompt visible & launches Tide
    /// - Bug #3: Uniform screen-pixel bust aspect & crown/dialogue clearance across 1440x900, 1600x900, 2160x900
    /// - Live runtime audio cues (Cue_CampChat, Cue_TideLaunch, Cue_ModSelect)
    /// </summary>
    public sealed class M310dPortraitAndAudioPlayModeTests
    {
        private string _tempDir;
        private float _origCaptureDelta;
        private InputSettings.BackgroundBehavior _origBg;
        private InputSettings.EditorInputBehaviorInPlayMode _origEditorInput;
        private Keyboard _kb;

        private MainIslandExpeditionController _expedition;
        private CombatEncounterController _encounter;
        private CombatEventBus _eventBus;
        private CombatHudController _combatHud;
        private ExpeditionHudOverlay _expeditionHud;
        private CombatAudioCuePlayer _audioPlayer;
        private ThirdPersonMover _mover;
        private SimpleOrbitCameraRig _cameraRig;
        private IslandResidentRegistry _registry;
        private DailyPossessionController _possession;
        private IslandCharacterActor _dsActor;
        private IslandCharacterActor _clActor;
        private TimeScaleManager _timeScale;

        private Texture2D _testTex;
        private Sprite _testSprite;
        private CharacterPortraitSetSO _testPortraitSet;

        private static T FindSingle<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _origCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _origBg = InputSystem.settings.backgroundBehavior;
            _origEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _kb = InputSystem.AddDevice<Keyboard>("M310dTestKeyboard");
            _kb.MakeCurrent();

            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_m310d_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 8; i++) yield return null;

            _expedition = FindSingle<MainIslandExpeditionController>();
            _encounter = FindSingle<CombatEncounterController>();
            _eventBus = FindSingle<CombatEventBus>();
            _combatHud = FindSingle<CombatHudController>();
            _expeditionHud = FindSingle<ExpeditionHudOverlay>();
            _audioPlayer = FindSingle<CombatAudioCuePlayer>();
            _registry = FindSingle<IslandResidentRegistry>();
            _possession = FindSingle<DailyPossessionController>();
            _dsActor = _registry.FindById(CharacterIds.DeepSeek);
            _clActor = _registry.FindById(CharacterIds.Claude);
            _mover = _expedition.ActiveMover;
            _cameraRig = FindSingle<SimpleOrbitCameraRig>();
            _timeScale = FindSingle<TimeScaleManager>();

            _expedition.OverrideSavePathForTest(Path.Combine(_tempDir, "save.json"));
            _mover.SetExternalInputOverride(false);

            _testTex = new Texture2D(627, 1120, TextureFormat.RGBA32, false);
            _testSprite = Sprite.Create(_testTex, new Rect(0f, 0f, 627f, 1120f), Vector2.one * 0.5f);
            _testPortraitSet = ScriptableObject.CreateInstance<CharacterPortraitSetSO>();
            _testPortraitSet.ConfigureRuntime(CharacterIds.Claude, new Color(0.96f, 0.78f, 0.36f, 1f), _testSprite);
            _testPortraitSet.SetEmotionPortrait(CharacterEmotion.Happy, _testSprite);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_combatHud != null)
            {
                _combatHud.SetPortraitProvider(null);
                _combatHud.EnableCampBustPortraitExperiment = true;
            }
            if (_kb != null && _kb.added)
            {
                SetKeys();
                InputSystem.Update();
                InputSystem.RemoveDevice(_kb);
                _kb = null;
            }
            if (_mover != null) _mover.SetExternalInputOverride(false);
            if (_timeScale != null) _timeScale.ResetAll();
            InputSystem.settings.backgroundBehavior = _origBg;
            InputSystem.settings.editorInputBehaviorInPlayMode = _origEditorInput;
            Time.captureDeltaTime = _origCaptureDelta;
            if (_testPortraitSet != null) UnityEngine.Object.Destroy(_testPortraitSet);
            if (_testSprite != null) UnityEngine.Object.Destroy(_testSprite);
            if (_testTex != null) UnityEngine.Object.Destroy(_testTex);
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator Bug1_SameFrameReleaseWAndPressF_PersistsHalfSecond_Across30_60_120Hz_ControlAAndB()
        {
            var provider = new DefaultCharacterPortraitProvider(new[] { _testPortraitSet }, allowLocalOverrideProbe: false);
            _combatHud.SetPortraitProvider(provider);

            bool[] controls = { false, true };
            int[] frequencies = { 30, 60, 120 };
            for (int c = 0; c < controls.Length; c++)
            {
                bool bustEnabled = controls[c];
                _combatHud.EnableCampBustPortraitExperiment = bustEnabled;
                for (int h = 0; h < frequencies.Length; h++)
                {
                    int hz = frequencies[h];
                    Time.captureDeltaTime = 1f / hz;
                    SetKeys();
                    _mover.SetExternalInputOverride(false);
                    _mover.TeleportTo(new Vector3(2.64f, 8.08f, -30.22f), Vector3.forward);
                    _cameraRig.enabled = true;
                    _cameraRig.SetExternalOrbit(true, 0f, 16f, 5.0f);
                    for (int s = 0; s < 8; s++) yield return null;

                    // Run straight toward Claude with W held until reaching z = -28.52.
                    SetKeys(Key.W);
                    bool reached = false;
                    int maxRun = hz * 2;
                    for (int r = 0; r < maxRun; r++)
                    {
                        yield return null;
                        if (_mover.transform.position.z >= -28.52f) { reached = true; break; }
                    }
                    Assert.That(reached, Is.True, $"Failed to reach z=-28.52 at {hz}Hz (bust={bustEnabled}).");
                    Assert.That(_expedition.NearbyInteractable?.Kind, Is.EqualTo(WorldInteractableKind.CampPartnerNpc));

                    // Exact same frame (0-frame gap): release W and press virtual Key.F, then send no further input for 0.60s.
                    SetKeys(Key.F);
                    yield return null;
                    SetKeys();

                    int halfSecFrames = Mathf.CeilToInt(hz * 0.50f);
                    int observeFrames = Mathf.CeilToInt(hz * 0.60f);
                    for (int f = 0; f < observeFrames; f++)
                    {
                        yield return null;
                        if (f < halfSecFrames)
                        {
                            Assert.That(_combatHud.HasActiveDialogueBubble && _combatHud.IsCampDialogueActive, Is.True,
                                $"Camp dialogue vanished prematurely at f={f}/{halfSecFrames} ({hz}Hz, bust={bustEnabled}).");
                            Assert.That(_combatHud.IsCampBustPortraitVisible, Is.EqualTo(bustEnabled),
                                $"Bust visibility mismatch at f={f}/{halfSecFrames} ({hz}Hz, bust={bustEnabled}).");
                        }
                    }

                    // Fresh intentional input OR camera turn must immediately dismiss.
                    if (h % 2 == 0)
                    {
                        SetKeys(Key.W);
                        for (int d = 0; d < 4; d++) yield return null;
                        SetKeys();
                    }
                    else
                    {
                        _cameraRig.SetExternalOrbit(true, 18f, 16f, 5.0f);
                        for (int d = 0; d < 4; d++) yield return null;
                    }

                    Assert.That(_combatHud.IsCampBustPortraitVisible, Is.False, $"Bust failed to dismiss ({hz}Hz, bust={bustEnabled}).");
                    Assert.That(_combatHud.HasActiveDialogueBubble, Is.False, $"Dialogue failed to dismiss ({hz}Hz, bust={bustEnabled}).");
                }
            }
        }

        [UnityTest]
        public IEnumerator Bug2_SwitchToClaudeNearTideAnchor_HidesBust_KeepsTidePromptAndLaunchesTide()
        {
            var provider = new DefaultCharacterPortraitProvider(new[] { _testPortraitSet }, allowLocalOverrideProbe: false);
            _combatHud.SetPortraitProvider(provider);
            _combatHud.EnableCampBustPortraitExperiment = true;

            IslandWorldInteractable tideAnchor = FindInteractable(WorldInteractableKind.TideAnchor);
            Assert.That(tideAnchor, Is.Not.Null);
            Vector3 anchorStand = tideAnchor.transform.position + new Vector3(1.5f, 0.08f, -1.0f);
            _mover.TeleportTo(anchorStand, (tideAnchor.transform.position - anchorStand).normalized);
            for (int i = 0; i < 6; i++) yield return null;
            Assert.That(_expedition.NearbyInteractable?.Kind, Is.EqualTo(WorldInteractableKind.TideAnchor));
            Assert.That(_expeditionHud.IsInteractPromptVisible, Is.True);

            // Press virtual Key.Digit2 near TideAnchor: transfers control smoothly to Claude at desk (no teleport), zero big bust!
            yield return PressKey(Key.Digit2);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_possession.PossessedCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_combatHud.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude));

            // Deterministically publish a non-explicit Claude switch subtitle if RNG skipped banter.
            if (!_combatHud.HasActiveDialogueBubble)
            {
                _eventBus.PublishDialogueLine(new DialogueLine(
                    CharacterIds.Claude, "Claude 大小姐", "前线交给我，你在后排安心推演。", 2.4f, CharacterEmotion.Focused, isExplicitCampChat: false));
                yield return null;
            }

            Assert.That(_combatHud.HasActiveDialogueBubble, Is.True, "Compact switch subtitle should be active.");
            Assert.That(_combatHud.IsCampBustPortraitVisible, Is.False, "Character switch must NEVER pop the big Camp bust.");
            Assert.That(_combatHud.IsCampDialogueActive, Is.False, "Character switch subtitle must NOT set IsCampDialogueActive.");

            // Switch back to DeepSeek (still standing at TideAnchor, zero teleport) -> Tide [F] prompt active and [F] launches Tide!
            yield return PressKey(Key.Digit1);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(_expedition.NearbyInteractable?.Kind, Is.EqualTo(WorldInteractableKind.TideAnchor));
            Assert.That(_expeditionHud.IsInteractPromptVisible, Is.True, "TideAnchor [F] prompt must remain visible at TideAnchor.");

            // Pressing virtual Key.F launches ComputeTide cleanly.
            yield return PressKey(Key.F);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive), "Virtual [F] at TideAnchor must launch Compute Tide.");
        }

        [UnityTest]
        public IEnumerator Bug3_HalfBodyBustScreenRect_Preserves627x1120AspectAndClearance_Across1440_1600_2160x900()
        {
            const float screenH = 900f;
            float scale = screenH / 1080f;
            float nativeAspect = 627f / 1120f;
            float[] widths = { 1440f, 1600f, 2160f };
            float refHeight = -1f;

            for (int i = 0; i < widths.Length; i++)
            {
                float w = widths[i];
                Rect r = CharacterPortraitDrawer.ComputeHalfBodyBustScreenRect(w, screenH, _testSprite);
                Assert.That(r.width, Is.GreaterThan(200f));
                Assert.That(r.height, Is.GreaterThan(400f));
                float aspect = r.width / r.height;
                Assert.That(Mathf.Abs(aspect - nativeAspect), Is.LessThan(0.002f), $"Distorted pixel aspect at {w}x900: {aspect:F5} vs {nativeAspect:F5}");
                Assert.That(r.y, Is.InRange(20f, 60f), $"Crown headroom out of range at {w}x900 (y={r.y:F1}).");
                Assert.That(r.x, Is.GreaterThan(w * 0.45f), $"Bust must stay right-anchored at {w}x900.");
                if (refHeight < 0f) refHeight = r.height;
                else Assert.That(Mathf.Abs(r.height - refHeight), Is.LessThan(0.01f), "Uniform scale must keep bust pixel height identical at 900p.");

                float boxW = Mathf.Clamp(r.x / scale + 34f, 760f, 1240f);
                float boxRightPx = boxW * scale;
                Assert.That(boxRightPx, Is.LessThan(r.x + r.width * 0.45f), $"Dialogue box overlaps Claude face center at {w}x900.");
            }

            Rect squareUv = CharacterPortraitDrawer.ComputeAspectPreservingTopAlignedUv(_testSprite, new Rect(0f, 0f, 88f, 94f));
            float croppedAspect = (squareUv.width * 627f) / (squareUv.height * 1120f);
            Assert.That(Mathf.Abs(croppedAspect - (88f / 94f)), Is.LessThan(0.02f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeepSeekExplicitCampChat_DisplaysHalfBodyBust_WhileNonExplicitStaysCompact()
        {
            var dsTex = new Texture2D(631, 1120, TextureFormat.RGBA32, false);
            Sprite dsSprite = Sprite.Create(dsTex, new Rect(0f, 0f, 631f, 1120f), Vector2.one * 0.5f);
            CharacterPortraitSetSO dsSet = ScriptableObject.CreateInstance<CharacterPortraitSetSO>();
            dsSet.ConfigureRuntime(CharacterIds.DeepSeek, new Color(0.32f, 0.78f, 1.0f, 1f), dsSprite);
            dsSet.SetEmotionPortrait(CharacterEmotion.Happy, dsSprite);
            try
            {
                _combatHud.SetPortraitProvider(new DefaultCharacterPortraitProvider(new[] { dsSet }, allowLocalOverrideProbe: false));
                _combatHud.EnableCampBustPortraitExperiment = true;

                // Switch to Claude and chat with DeepSeek explicitly via [F].
                yield return PressKey(Key.Digit2);
                for (int i = 0; i < 4; i++) yield return null;
                _clActor.Mover.TeleportTo(_dsActor.transform.position + new Vector3(1.5f, 0.04f, -0.8f), Vector3.forward);
                for (int i = 0; i < 6; i++) yield return null;

                _eventBus.PublishDialogueLine(new DialogueLine(
                    CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "你看天上的云，像不像一条正在思考的鲸鱼~", 3.6f, CharacterEmotion.Happy, isExplicitCampChat: true));
                yield return null;
                Assert.That(_combatHud.IsCampDialogueActive, Is.True);
                Assert.That(_combatHud.IsCampBustPortraitVisible, Is.True, "Explicit [F] chat with DeepSeek must show her 2D half-body bust.");
                Assert.That(_combatHud.LastCampBustScreenPixelRect.width, Is.GreaterThan(100f));

                _combatHud.DismissCampDialogue();
                _eventBus.PublishDialogueLine(new DialogueLine(
                    CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "走吧，一起去看云！", 2.4f, CharacterEmotion.Happy, isExplicitCampChat: false));
                yield return null;
                Assert.That(_combatHud.IsCampDialogueActive, Is.False);
                Assert.That(_combatHud.IsCampBustPortraitVisible, Is.False, "Non-explicit stroll response must stay compact.");
            }
            finally
            {
                _combatHud.SetPortraitProvider(null);
                UnityEngine.Object.Destroy(dsSet);
                UnityEngine.Object.Destroy(dsSprite);
                UnityEngine.Object.Destroy(dsTex);
            }
        }

        [UnityTest]
        public IEnumerator LiveRuntimeAudioCues_FireFromCampChat_TideLaunch_AndModSelect()
        {
            Assert.That(_audioPlayer, Is.Not.Null);
            var heardCues = new List<string>();
            Action<string, float> onCue = (name, vol) => { if (!string.IsNullOrEmpty(name)) heardCues.Add(name); };
            _audioPlayer.CuePlayed += onCue;
            try
            {
                Vector3 duo = new Vector3(2.64f, 8.08f, -28.52f);
                Vector3 dir = _clActor != null ? (_clActor.transform.position - duo) : new Vector3(0.58f, 0f, 0.81f);
                dir.y = 0f;
                _dsActor.Mover.TeleportTo(duo, dir.normalized);
                _cameraRig.SetExternalOrbit(true, 18f, 7.5f, 2.75f);
                for (int i = 0; i < 6; i++) yield return null;

                heardCues.Clear();
                yield return PressKey(Key.F);
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(heardCues, Does.Contain("Cue_CampChat"));

                IslandWorldInteractable tideAnchor = FindInteractable(WorldInteractableKind.TideAnchor);
                Vector3 anchorStand = tideAnchor.transform.position + new Vector3(1.4f, 0.08f, -1.2f);
                _dsActor.Mover.TeleportTo(anchorStand, (tideAnchor.transform.position - anchorStand).normalized);
                for (int i = 0; i < 4; i++) yield return null;

                heardCues.Clear();
                yield return PressKey(Key.F);
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
                Assert.That(heardCues, Does.Contain("Cue_TideLaunch"));

                _expedition.CombatMover.TeleportTo(new Vector3(0f, 0.08f, -4f), Vector3.forward);
                yield return null;
                var slimes = _expedition.ActiveEnemies.Where(e => e != null && e.IsAlive && e.Kind == IslandEnemyKind.Slime404).ToList();
                for (int i = 0; i < slimes.Count; i++) _encounter.ApplyDamageToTarget(slimes[i], 9999, 0f, false, DamagePopKind.Normal);
                for (int i = 0; i < 3; i++) yield return null;
                Assert.That(_expedition.IsModDraftOpen, Is.True);

                heardCues.Clear();
                yield return PressKey(Key.Digit1);
                for (int i = 0; i < 4; i++) yield return null;
                Assert.That(_expedition.IsModDraftOpen, Is.False);
                Assert.That(heardCues, Does.Contain("Cue_ModSelect"));
            }
            finally { _audioPlayer.CuePlayed -= onCue; }
        }

        private void SetKeys(params Key[] keys)
        {
            _kb.MakeCurrent();
            InputSystem.QueueStateEvent(_kb, new KeyboardState(keys));
        }

        private IEnumerator PressKey(Key key) { SetKeys(key); yield return null; SetKeys(); yield return null; }

        // ==================== Codex 8-Case Return-Path & Finisher Skill-Count Regressions ====================

        private IEnumerator AuditEnterTide()
        {
            _combatHud.SetPortraitProvider(new DefaultCharacterPortraitProvider(
                new[] { _testPortraitSet }, allowLocalOverrideProbe: false));
            _combatHud.EnableCampBustPortraitExperiment = true;
            var anchor = FindInteractable(WorldInteractableKind.TideAnchor);
            _mover.TeleportTo(anchor.transform.position + new Vector3(1.4f, .08f, -1.2f), Vector3.forward);
            for (int i = 0; i < 12; i++) yield return null;
            yield return PressKey(Key.F);
            Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.TideActive));
        }

        [UnityTest]
        public IEnumerator AuditAbandonedReturnIsNotManualChat()
        {
            yield return AuditEnterTide();
            yield return PressKey(Key.F);
            Assert.That(_expedition.IsSettlementOpen, Is.True);
            Assert.That(_expedition.SaveData.LastOutcome, Is.EqualTo("Abandoned"));

            var returnCues = new List<string>();
            Action<string, float> onCue = (name, _) => { if (!string.IsNullOrEmpty(name)) returnCues.Add(name); };
            _audioPlayer.CuePlayed += onCue;
            try
            {
                yield return PressKey(Key.Enter);
                for (int i = 0; i < 5; i++) yield return null;
                Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
                Assert.That(_combatHud.IsCampBustPortraitVisible, Is.False, "No NPC interaction happened.");
                Assert.That(_combatHud.ActiveDialogue?.IsExplicitCampChat ?? false, Is.False);
                Assert.That(returnCues, Does.Not.Contain("Cue_CampChat"), "Auto-return on Abandon must never play Cue_CampChat.");
            }
            finally { _audioPlayer.CuePlayed -= onCue; }
        }

        [UnityTest] public IEnumerator AuditManualChatAfterDefeat() => AuditManualAfter(false);
        [UnityTest] public IEnumerator AuditManualChatAfterVictory() => AuditManualAfter(true);

        private IEnumerator AuditManualAfter(bool victory)
        {
            yield return AuditEnterTide();
            if (victory)
            {
                var boss = _encounter.Boss;
                _expedition.CombatMover.TeleportTo(boss.transform.position - Vector3.forward * 3f + Vector3.up * .08f, Vector3.forward);
                for (int i = 0; i < 8; i++) yield return null;
                boss.ApplyDamage(boss.CurrentHp, 0, false);
            }
            else _encounter.ResolveEnemyHazard(9971, _expedition.CombatMover.transform.position, 12f, false, 99999);
            Assert.That(_expedition.SaveData.LastOutcome, Is.EqualTo(victory ? "Victory" : "Defeat"));

            var cues = new List<string>();
            Action<string, float> onCue = (name, _) => { if (!string.IsNullOrEmpty(name)) cues.Add(name); };
            _audioPlayer.CuePlayed += onCue;
            try
            {
                yield return PressKey(Key.Enter);
                for (int i = 0; i < 6; i++) yield return null;
                Assert.That(_expedition.RunState.Phase, Is.EqualTo(ExpeditionPhase.CampCasual));
                Assert.That(_combatHud.IsCampBustPortraitVisible, Is.False);
                Assert.That(cues, Does.Not.Contain("Cue_CampChat"), "Automatic Camp-return must never play Cue_CampChat.");

                for (int i = 0; i < 12; i++) yield return null;
                _dsActor.Mover.TeleportTo(new Vector3(2.64f, 8.08f, -28.52f), Vector3.forward);
                for (int i = 0; i < 16; i++) yield return null;
                Assert.That(_expedition.NearbyInteractable?.Kind, Is.EqualTo(WorldInteractableKind.CampPartnerNpc));

                cues.Clear();
                yield return PressKey(Key.F);
                Assert.That(_combatHud.ActiveDialogue?.SpeakerId, Is.EqualTo("claude"));
                Assert.That(_combatHud.ActiveDialogue?.IsExplicitCampChat, Is.True, "F on the NPC is a manual interaction.");
                Assert.That(_combatHud.IsCampBustPortraitVisible, Is.True);
                Assert.That(cues, Does.Contain("Cue_CampChat"), "Manual [F] Camp chat must play Cue_CampChat.");
            }
            finally { _audioPlayer.CuePlayed -= onCue; }
        }

        [UnityTest] public IEnumerator AuditClaudeEFinisher() => AuditCast(true, false, true);
        [UnityTest] public IEnumerator AuditClaudeQFinisher() => AuditCast(true, true, true);
        [UnityTest] public IEnumerator AuditDeepSeekQFinisher() => AuditCast(false, true, true);
        [UnityTest] public IEnumerator AuditDeepSeekEFinisher() => AuditCast(false, false, true);
        [UnityTest] public IEnumerator AuditDeepSeekQNonlethal() => AuditCast(false, true, false);

        private IEnumerator AuditCast(bool claude, bool burst, bool lethal)
        {
            yield return AuditEnterTide();
            var boss = _encounter.Boss;
            _expedition.CombatMover.TeleportTo(boss.transform.position - Vector3.forward * 3f + Vector3.up * .08f, Vector3.forward);
            for (int i = 0; i < 8; i++) yield return null;
            boss.PauseAiForTest(true);
            if (claude) yield return PressKey(Key.Digit2);
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo(claude ? "claude" : "deepseek"));
            for (int i = 0; i < 5; i++) _encounter.TokenPool.GainFromNormalSwing(3);
            if (lethal) boss.ApplyDamage(boss.CurrentHp - 1, 0, false);
            bool cast = burst ? _encounter.ExecuteBurstQ() : _encounter.ExecuteSkillE(EffortTier.Low);
            Assert.That(cast, Is.True);
            if (!lethal) boss.ApplyDamage(boss.CurrentHp, 0, false);
            for (int i = 0; i < 300 && boss.IsAlive; i++) yield return null;
            Assert.That(_expedition.IsSettlementOpen, Is.True);
            var save = ContextIsles.Domain.Save.SaveService.LoadOrCreate(Path.Combine(_tempDir, "save.json"));
            Assert.That(save.LastOutcome, Is.EqualTo("Victory"));
            Assert.That(save.LastRunSkillCastCount, Is.EqualTo(1), "One successful cast must reach the persisted settlement.");
        }

        private static IslandWorldInteractable FindInteractable(WorldInteractableKind kind)
        {
            IslandWorldInteractable[] all = UnityEngine.Object.FindObjectsByType<IslandWorldInteractable>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++) if (all[i] != null && all[i].Kind == kind) return all[i];
            return null;
        }
    }
}
