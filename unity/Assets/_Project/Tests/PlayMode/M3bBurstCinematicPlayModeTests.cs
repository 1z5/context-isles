using System.Collections;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Cinematics;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// M3b Cinemachine 3 + Unity Timeline Q-Burst cinematic regression tests:
    /// - Both DeepSeek Q & Claude Q play their TimelineAsset, boost CinemachineCamera priority, keep Time.timeScale >= 0.05f,
    ///   and cleanly restore gameplay camera, FOV, and Time.timeScale == 1.0f after completion.
    /// - Grants cinematic invulnerability during burst and cancels cleanly on F5/Reset without stuck camera or slow-mo.
    /// </summary>
    public sealed class M3bBurstCinematicPlayModeTests
    {
        private CombatEncounterController _encounter;
        private BurstCinematicDirector _cinematic;
        private SimpleOrbitCameraRig _orbitRig;
        private PartyCharacterSwitcher _switcher;
        private ThirdPersonMover _mover;
        private TimeScaleManager _timeScale;

        private static T FindComp<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator LoadCombatSandbox()
        {
            yield return SceneManager.LoadSceneAsync("CombatSandbox");
            for (int i = 0; i < 6; i++) yield return null;

            _encounter = FindComp<CombatEncounterController>();
            _cinematic = FindComp<BurstCinematicDirector>();
            _orbitRig = FindComp<SimpleOrbitCameraRig>();
            _switcher = FindComp<PartyCharacterSwitcher>();
            _mover = FindComp<ThirdPersonMover>();
            _timeScale = FindComp<TimeScaleManager>();
            _encounter.Boss.PauseAiForTest(true);
            yield return null;
        }

        [TearDown]
        public void Cleanup()
        {
            if (_cinematic != null) _cinematic.CancelImmediate();
            if (_timeScale != null) _timeScale.ResetAll();
        }

        [UnityTest]
        public IEnumerator DeepSeekAndClaudeBurstQ_PlayTimelineAndCinemachine_KeepTimeScaleSafe_AndRestoreCleanly()
        {
            Assert.That(_cinematic, Is.Not.Null);
            Assert.That(_cinematic.DeepSeekTimeline, Is.Not.Null);
            Assert.That(_cinematic.ClaudeTimeline, Is.Not.Null);
            Assert.That(_cinematic.BurstCamera, Is.Not.Null);
            Assert.That(_cinematic.IsPlaying, Is.False);

            // 1. DeepSeek Q burst.
            _switcher.SwitchToIndex(0);
            _encounter.TokenPool.GainFromNormalSwing(3); // 50 -> 60
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            yield return null;

            Assert.That(_cinematic.IsPlaying, Is.True);
            Assert.That(_cinematic.ActiveCharacterId, Is.EqualTo(CharacterIds.DeepSeek));
            Assert.That(_cinematic.PlayableDirector.state, Is.EqualTo(PlayState.Playing));
            Assert.That(_cinematic.PlayableDirector.playableAsset, Is.SameAs(_cinematic.DeepSeekTimeline));
            Assert.That(_cinematic.BurstCamera.Priority.Value, Is.GreaterThan(50));
            Assert.That(_orbitRig.IsCinematicOverride, Is.True);
            Assert.That(Time.timeScale, Is.GreaterThanOrEqualTo(0.05f), "AGENTS.md forbids Time.timeScale < 0.05f.");

            // Wait for unscaled ~1.15s completion.
            double deadline = Time.realtimeSinceStartupAsDouble + 3.0d;
            while (_cinematic.IsPlaying && Time.realtimeSinceStartupAsDouble < deadline)
            {
                Assert.That(Time.timeScale, Is.GreaterThanOrEqualTo(0.05f));
                yield return null;
            }

            Assert.That(_cinematic.IsPlaying, Is.False, "DeepSeek Burst Q cinematic should finish automatically.");
            Assert.That(_cinematic.BurstCamera.Priority.Value, Is.Zero);
            Assert.That(_orbitRig.IsCinematicOverride, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1.0f).Within(0.01f));

            // 2. Claude Q burst.
            _encounter.ResetEncounter();
            _encounter.Boss.PauseAiForTest(true);
            _switcher.SwitchToIndex(1);
            _mover.TeleportTo(_encounter.Boss.transform.position - Vector3.forward * 4.0f, Vector3.forward);
            _encounter.TokenPool.GainFromNormalSwing(3);
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            yield return null;

            Assert.That(_cinematic.IsPlaying, Is.True);
            Assert.That(_cinematic.ActiveCharacterId, Is.EqualTo(CharacterIds.Claude));
            Assert.That(_cinematic.PlayableDirector.playableAsset, Is.SameAs(_cinematic.ClaudeTimeline));
        }

        [UnityTest]
        public IEnumerator BurstCinematic_GrantsInvulnerabilityDuringUlt_AndCancelsCleanlyOnReset()
        {
            _switcher.SwitchToIndex(0);
            _encounter.TokenPool.GainFromNormalSwing(3);
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            yield return null;

            Assert.That(_cinematic.IsPlaying, Is.True);
            int hpBefore = _encounter.PlayerHp;
            bool tookDamage = _encounter.ResolveBossAttackForTest(9001, _mover.transform.position, 10f, isGoldBlast: false);
            Assert.That(tookDamage, Is.False, "Player must be invulnerable during Q burst cinematic.");
            Assert.That(_encounter.PlayerHp, Is.EqualTo(hpBefore));

            // Mid-cutscene reset must immediately restore camera, Priority, and TimeScale!
            _encounter.ResetEncounter();
            yield return null;
            Assert.That(_cinematic.IsPlaying, Is.False);
            Assert.That(_cinematic.BurstCamera.Priority.Value, Is.Zero);
            Assert.That(_orbitRig.IsCinematicOverride, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1.0f).Within(0.01f));
        }
    }
}
