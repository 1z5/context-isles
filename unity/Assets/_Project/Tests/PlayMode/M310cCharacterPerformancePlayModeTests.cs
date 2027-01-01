using System;
using System.Collections;
using System.IO;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// M3.10c suite: expression/PublicFallback safety, HUD-off dialogue parity, bidirectional
    /// switch speech reset & stale bubble dismissal, Claude 0.45s book-lower stagger,
    /// DeepSeek greeting/tail-flare, zero camera hijack, and 2D portrait dual-track.
    /// </summary>
    public sealed class M310cCharacterPerformancePlayModeTests
    {
        private string _tempDir;
        private float _origCaptureDelta;
        private MainIslandExpeditionController _expedition;
        private CombatEncounterController _encounter;
        private CombatEventBus _eventBus;
        private CombatHudController _combatHud;
        private ExpeditionHudOverlay _expeditionHud;
        private ThirdPersonMover _mover;
        private PartyCharacterSwitcher _switcher;
        private SimpleOrbitCameraRig _cameraRig;
        private IslandResidentRegistry _registry;
        private DailyPossessionController _possession;
        private IslandCharacterActor _dsActor;
        private IslandCharacterActor _clActor;
        private TimeScaleManager _timeScale;

        private static T FindSingle<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            _origCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            _tempDir = Path.Combine(Path.GetTempPath(), "contextisles_m310c_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            AsyncOperation load = SceneManager.LoadSceneAsync("MainIsland", LoadSceneMode.Single);
            while (load != null && !load.isDone) yield return null;
            for (int i = 0; i < 8; i++) yield return null;

            _expedition = FindSingle<MainIslandExpeditionController>();
            _encounter = FindSingle<CombatEncounterController>();
            _eventBus = FindSingle<CombatEventBus>();
            _combatHud = FindSingle<CombatHudController>();
            _expeditionHud = FindSingle<ExpeditionHudOverlay>();
            _registry = FindSingle<IslandResidentRegistry>();
            _possession = FindSingle<DailyPossessionController>();
            _dsActor = _registry.FindById(CharacterIds.DeepSeek);
            _clActor = _registry.FindById(CharacterIds.Claude);
            _mover = _expedition.ActiveMover;
            _switcher = _expedition.CombatSwitcher;
            _cameraRig = FindSingle<SimpleOrbitCameraRig>();
            _timeScale = FindSingle<TimeScaleManager>();
            _expedition.OverrideSavePathForTest(Path.Combine(_tempDir, "save.json"));
            _mover.SetExternalInputOverride(false);
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_combatHud != null) _combatHud.enabled = true;
            if (_mover != null) _mover.SetExternalInputOverride(false);
            if (_timeScale != null) _timeScale.ResetAll();
            Time.captureDeltaTime = _origCaptureDelta;
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ExpressionController_DrivesEmotionSpeechGaze_HudOffParity_AndPublicFallbackSafe()
        {
            CharacterExpressionController playerExpr = _mover.GetComponent<CharacterExpressionController>()
                ?? FindExpressionByCharacterId(CharacterIds.DeepSeek);
            Assert.That(playerExpr, Is.Not.Null);

            // HUD-off player dialogue parity: disabling CombatHudController must NOT cancel player speech/emotion.
            _combatHud.enabled = false;
            try
            {
                _eventBus.PublishDialogueLine(new DialogueLine(
                    CharacterIds.DeepSeek, "DeepSeek 蓝鲸娘", "无 HUD 口型与情绪回归测试。", 2.6f, CharacterEmotion.Surprised));
                float hudOffMouthPeak = 0f;
                for (int i = 0; i < 16; i++) { yield return null; hudOffMouthPeak = Mathf.Max(hudOffMouthPeak, playerExpr.CurrentMouthWeight); }
                Assert.That(playerExpr.RemainingSpeechSeconds, Is.GreaterThan(1.8f));
                Assert.That(playerExpr.RemainingOverrideEmotionSeconds, Is.GreaterThan(1.8f));
                Assert.That(playerExpr.ActiveEmotion, Is.EqualTo(CharacterEmotion.Surprised));
                if (playerExpr.HasExpressionRig) Assert.That(hudOffMouthPeak, Is.GreaterThan(0.05f));
            }
            finally { _combatHud.enabled = true; }

            playerExpr.SetEmotion(CharacterEmotion.Happy, 1.5f);
            playerExpr.TriggerSpeechPulse(1.2f);
            playerExpr.SetLookTarget(_clActor.transform, 1.0f);
            float peakSmile = 0f, peakMouth = 0f, peakGaze = 0f;
            for (int i = 0; i < 30; i++)
            {
                yield return null;
                peakSmile = Mathf.Max(peakSmile, playerExpr.CurrentSmileWeight);
                peakMouth = Mathf.Max(peakMouth, playerExpr.CurrentMouthWeight);
                peakGaze = Mathf.Max(peakGaze, playerExpr.CurrentGazeWeight);
            }
            Assert.That(playerExpr.ActiveEmotion, Is.EqualTo(CharacterEmotion.Happy));
            if (playerExpr.HasExpressionRig)
            {
                Assert.That(peakSmile, Is.GreaterThan(0.10f));
                Assert.That(peakMouth, Is.GreaterThan(0.05f));
                Assert.That(peakGaze, Is.GreaterThan(0.10f));
            }

            var fallbackHost = new GameObject("M310c_PublicFallbackHost");
            GameObject dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            dummy.transform.SetParent(fallbackHost.transform, false);
            try
            {
                CharacterExpressionController fb = fallbackHost.AddComponent<CharacterExpressionController>();
                fb.BindAvatar(dummy, "public_fallback");
                fb.SetBaseMood(CharacterEmotion.Relaxed); fb.SetEmotion(CharacterEmotion.Proud, 1.0f);
                fb.TriggerSpeechPulse(0.8f); fb.SetLookWorldPoint(_clActor.transform.position, 1.0f);
                fb.SetHeadBias(6f, 4f, -3f); fb.SetWhaleTailFlare(true);
                for (int i = 0; i < 8; i++) yield return null;
                Assert.That(fb.HasExpressionRig, Is.False);
                Assert.That(float.IsNaN(fb.CurrentBlinkWeight) || float.IsNaN(fb.CurrentSmileWeight), Is.False);
            }
            finally { UnityEngine.Object.Destroy(fallbackHost); }
        }

        [UnityTest]
        public IEnumerator CampChoreography_Claude045sBookDelay_SwitchSpeechReset_AndDuplicatePromptHide()
        {
            CampPartnerPerformanceDirector director = _clActor.PerformanceDirector;
            CharacterExpressionController clExpr = _clActor.Expression;
            CampPartnerPerformanceDirector dsDirector = _dsActor.PerformanceDirector;
            CharacterExpressionController dsExpr = _dsActor.Expression;
            Assert.That(director != null && clExpr != null && dsDirector != null && dsExpr != null, Is.True);

            _possession.SwitchToCharacterId(CharacterIds.DeepSeek, instantCamera: true);
            _dsActor.Mover.TeleportTo(new Vector3(0f, 8.08f, -37.0f), Vector3.forward);
            for (int i = 0; i < 24; i++) yield return null;
            Assert.That(director.CurrentState, Is.EqualTo(CampPerformanceState.Reading));
            Assert.That(director.HasBookProp && director.AttachedBookProp != null, Is.True);

            // Approach <= 5.5m: verify 0.45s book-lower delay (at t=0.36s, LookUp near peak while BookLower == 0).
            Vector3 approachPos = ComputeCampApproach(_clActor.transform.position, 2.2f);
            _dsActor.Mover.TeleportTo(approachPos, (_clActor.transform.position - approachPos).normalized);
            float lookUpAt360ms = 0f, bookLowerAt360ms = 0f;
            for (int f = 0; f < 90; f++)
            {
                yield return null;
                if (f == 21) { lookUpAt360ms = director.LookUpProgress; bookLowerAt360ms = director.BookLowerProgress; }
            }
            Assert.That(director.CurrentState, Is.EqualTo(CampPerformanceState.Noticed));
            Assert.That(lookUpAt360ms, Is.GreaterThanOrEqualTo(0.88f), $"LookUp at 0.36s={lookUpAt360ms:F3}");
            Assert.That(bookLowerAt360ms, Is.LessThanOrEqualTo(0.01f), $"BookLower at 0.36s={bookLowerAt360ms:F3}");
            Assert.That(director.BookLowerProgress, Is.GreaterThan(0.80f));
            Assert.That(_expeditionHud.IsInteractPromptVisible, Is.True, "Interact prompt should be visible before chat.");

            // Camp chat fires in-character line, hides duplicate bottom [F] prompt, and drives Claude speech timer.
            _expedition.TriggerInteractable(_clActor.Interactable);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(director.CurrentState, Is.EqualTo(CampPerformanceState.Chatting));
            Assert.That(_combatHud.ActiveDialogue?.Text, Is.EqualTo("这一页我读第三遍了。你总算来了。"));
            Assert.That(_expeditionHud.IsInteractPromptVisible, Is.False, "Duplicate bottom [F] prompt must hide during chat.");
            Assert.That(clExpr.RemainingSpeechSeconds, Is.GreaterThan(2.5f));

            // Switch DeepSeek -> Claude mid-dialogue: clears Claude's speech & temp emotion immediately and dismisses stale bubble without teleporting!
            Vector3 clPosBefore = _clActor.transform.position;
            Assert.That(_possession.SwitchToCharacterId(CharacterIds.Claude), Is.True);
            Assert.That(clExpr.RemainingSpeechSeconds, Is.EqualTo(0f), "Possession switch must synchronously reset active speaker speech timer.");
            Assert.That(clExpr.RemainingOverrideEmotionSeconds, Is.EqualTo(0f), "Possession switch must synchronously reset override emotion timer.");
            Assert.That(_combatHud.HasActiveDialogueBubble, Is.False, "Stale Camp dialogue bubble must dismiss on switch.");
            Assert.That(Vector3.Distance(_clActor.transform.position, clPosBefore), Is.LessThan(0.05f));
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(dsExpr.IsWhaleTailFlared, Is.True);
            Assert.That(dsDirector.CurrentState == CampPerformanceState.Greeting && dsDirector.IsWaveActive, Is.True);

            // Reverse direction: DeepSeek Camp chat -> switch back to DeepSeek -> DeepSeek timers MUST reset to 0!
            _expedition.TriggerInteractable(_dsActor.Interactable);
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(dsExpr.RemainingSpeechSeconds, Is.GreaterThan(2.0f));
            Assert.That(_combatHud.ActiveDialogue?.SpeakerId, Is.EqualTo(CharacterIds.DeepSeek));

            Assert.That(_possession.SwitchToCharacterId(CharacterIds.DeepSeek), Is.True);
            for (int i = 0; i < 3; i++) yield return null;
            Assert.That(dsExpr.RemainingSpeechSeconds, Is.EqualTo(0f));
            Assert.That(dsExpr.RemainingOverrideEmotionSeconds, Is.EqualTo(0f));
            Assert.That(_combatHud.HasActiveDialogueBubble, Is.False);
        }

        [UnityTest]
        public IEnumerator CampPerformance_NeverHijacksOrbitCamera_AndPreservesMovementAndCombat()
        {
            Vector3 nearNpc = ComputeCampApproach(_clActor.transform.position, 2.8f);
            _dsActor.Mover.TeleportTo(nearNpc, (_clActor.transform.position - nearNpc).normalized);
            _cameraRig.SetExternalOrbit(true, 42f, 12f, 5.0f);
            for (int i = 0; i < 16; i++) yield return null;

            _expedition.TriggerInteractable(_clActor.Interactable);
            for (int i = 0; i < 10; i++) yield return null;
            Assert.That(_cameraRig.enabled, Is.True);
            _cameraRig.SetExternalOrbit(true, 118f, 15f, 5.2f);
            yield return null;

            Vector3 startPos = _dsActor.transform.position;
            for (int i = 0; i < 20; i++) { _dsActor.Mover.SetExternalInputOverride(true, Vector2.up, false, false); yield return null; }
            _dsActor.Mover.SetExternalInputOverride(false);
            Assert.That(Vector3.Distance(startPos, _dsActor.transform.position), Is.GreaterThan(0.5f));

            _expedition.StartComputeTide("exp_m310c_test");
            for (int i = 0; i < 4; i++) yield return null;
            Assert.That(_clActor.gameObject.activeInHierarchy, Is.False);
            Assert.That(_dsActor.gameObject.activeInHierarchy, Is.False);
            _expedition.CombatMover.TeleportTo(new Vector3(0f, 0.08f, -5.0f), Vector3.forward);
            yield return null;
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
        }

        [UnityTest]
        public IEnumerator PortraitDualTrack_ResolvesSuppliedSpriteAndHidesFrameWhenAbsent()
        {
            var emptyProvider = new DefaultCharacterPortraitProvider(allowLocalOverrideProbe: false);
            _combatHud.SetPortraitProviderForTest(emptyProvider);
            Assert.That(emptyProvider.TryResolvePortrait(CharacterIds.Claude, CharacterEmotion.Relaxed, out Sprite absent, out _), Is.False);
            Assert.That(absent, Is.Null);
            _eventBus.PublishDialogueLine(new DialogueLine(CharacterIds.Claude, "Claude 大小姐", "纯 3D 模式下不画空相框。", 3.0f, CharacterEmotion.Relaxed));
            yield return null;
            Assert.That(_combatHud.HasActiveDialoguePortrait, Is.False);

            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            Sprite neutralSp = Sprite.Create(tex, new Rect(0f, 0f, 16f, 16f), Vector2.one * 0.5f);
            Sprite proudSp = Sprite.Create(tex, new Rect(0f, 0f, 16f, 16f), Vector2.one * 0.5f);
            CharacterPortraitSetSO set = ScriptableObject.CreateInstance<CharacterPortraitSetSO>();
            try
            {
                Color accent = new Color(0.95f, 0.52f, 0.22f, 1f);
                set.ConfigureRuntime(CharacterIds.Claude, accent, neutralSp);
                set.SetEmotionPortrait(CharacterEmotion.Proud, proudSp);
                var active = new DefaultCharacterPortraitProvider(new[] { set }, allowLocalOverrideProbe: false);
                _combatHud.SetPortraitProviderForTest(active);
                Assert.That(active.TryResolvePortrait(CharacterIds.Claude, CharacterEmotion.Proud, out Sprite res, out Color col), Is.True);
                Assert.That(res, Is.SameAs(proudSp));
                Assert.That(col, Is.EqualTo(accent));
                Assert.That(active.TryResolvePortrait(CharacterIds.Claude, CharacterEmotion.Teasing, out Sprite fb, out _), Is.True);
                Assert.That(fb, Is.SameAs(neutralSp));

                _eventBus.PublishDialogueLine(new DialogueLine(CharacterIds.Claude, "Claude 大小姐", "立绘轨道校验通过。", 3.0f, CharacterEmotion.Proud));
                yield return null;
                Assert.That(_combatHud.HasActiveDialoguePortrait, Is.True);
                Assert.That(DefaultCharacterPortraitProvider.IsSafeRelativePackAssetPath("portraits/claude_happy.png"), Is.True);
                Assert.That(DefaultCharacterPortraitProvider.IsSafeRelativePackAssetPath("../escape.png"), Is.False);
                Assert.That(DefaultCharacterPortraitProvider.IsSafeRelativePackAssetPath("code/hack.dll"), Is.False);
            }
            finally
            {
                _combatHud.SetPortraitProviderForTest(null);
                UnityEngine.Object.Destroy(set); UnityEngine.Object.Destroy(neutralSp);
                UnityEngine.Object.Destroy(proudSp); UnityEngine.Object.Destroy(tex);
            }
        }

        private static Vector3 ComputeCampApproach(Vector3 npcPos, float dist)
        {
            Vector3 toSpawn = new Vector3(0f, 8.08f, -37.0f) - npcPos; toSpawn.y = 0f;
            Vector3 p = npcPos + toSpawn.normalized * dist; p.y = 8.08f; return p;
        }

        private static CharacterExpressionController FindExpressionByCharacterId(string characterId)
        {
            CharacterExpressionController[] all = UnityEngine.Object.FindObjectsByType<CharacterExpressionController>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && string.Equals(all[i].BoundCharacterId, characterId, StringComparison.Ordinal)) return all[i];
            return null;
        }

        private static IslandWorldInteractable FindInteractable(WorldInteractableKind kind)
        {
            IslandWorldInteractable[] all = UnityEngine.Object.FindObjectsByType<IslandWorldInteractable>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].Kind == kind) return all[i];
            return null;
        }
    }
}
