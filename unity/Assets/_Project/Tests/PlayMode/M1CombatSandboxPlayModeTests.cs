using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ContextIsles.Tests.PlayMode
{
    /// <summary>
    /// End-to-end M1 CombatSandbox PlayMode verification covering:
    /// 1. Standard Token loop: Perfect Dodge (+25) -> DeepSeek Medium E (-25) -> Golden R Break (+10) -> Burst Q (-60).
    /// 2. Claude TargetMark 6-stack retain -> R Handoff launches 6 homing missiles that impact Boss.
    /// 3. Claude TargetMark (N+1)th normal hit triggers melee finisher mutually exclusive with R handoff.
    /// 4. Conservative counterplay: Cover pillar blocks Gold Blast, normal attacks break Boss toughness.
    /// </summary>
    public sealed class M1CombatSandboxPlayModeTests
    {
        private float _origStep;
        private CombatEncounterController _encounter;
        private CombatEventBus _bus;
        private BossHallucinationController _boss;
        private ThirdPersonMover _mover;
        private PartyCharacterSwitcher _switcher;
        private TimeScaleManager _timeScale;

        private static T FindComp<T>() where T : Component =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        [UnitySetUp]
        public IEnumerator LoadCombatSandbox()
        {
            _origStep = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            yield return SceneManager.LoadSceneAsync("CombatSandbox");
            for (int i = 0; i < 12; i++) yield return null;

            _encounter = FindComp<CombatEncounterController>();
            _bus = FindComp<CombatEventBus>();
            _boss = FindComp<BossHallucinationController>();
            _mover = FindComp<ThirdPersonMover>();
            _switcher = FindComp<PartyCharacterSwitcher>();
            _timeScale = FindComp<TimeScaleManager>();
            _boss.PauseAiForTest(true);
        }

        [TearDown]
        public void Cleanup()
        {
            if (_timeScale != null) _timeScale.ResetAll();
            Time.captureDeltaTime = _origStep;
        }

        private void PlacePlayer(Vector3 pos)
        {
            CharacterController cc = _mover.GetComponent<CharacterController>();
            cc.enabled = false;
            _mover.transform.SetPositionAndRotation(pos, Quaternion.identity);
            cc.enabled = true;
            Physics.SyncTransforms();
        }

        [UnityTest]
        public IEnumerator StandardLoop_PerfectDodge_MediumOrb_GoldenHandoffBreak_AndBurstQ()
        {
            var dialogues = new List<DialogueLine>();
            _bus.DialogueLineRequested += line => dialogues.Add(line);

            PlacePlayer(_boss.transform.position - Vector3.forward * 3.5f);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(50));

            // 1. Trigger dodge -> resolve Boss attack during Perfect Dodge window -> +25 Token (75).
            Assert.That(_mover.TryTriggerDodgeProgrammatic(Vector3.right), Is.True);
            Assert.That(_mover.IsInPerfectDodgeWindow, Is.True);
            bool hit = _encounter.ResolveBossAttackForTest(9001, _boss.transform.position, 6f, isGoldBlast: false);
            Assert.That(hit, Is.False, "Perfect dodge must avoid damage.");
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(75));
            _timeScale.ResetAll();

            // 2. Put Boss into Gold Telegraph and cast DeepSeek Medium E (-25 -> 50 Token).
            _boss.ForceTelegraphForTest(BossCombatState.GoldChargeTelegraph, 4.0f);
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Medium), Is.True);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(50));

            // 3. Advance ~2.25s (75% maturity, dead-center inside 65%-90% golden window).
            for (int i = 0; i < 135; i++) yield return null;

            int hpBeforeR = _boss.CurrentHp;
            HandoffResult handoff = _encounter.ExecuteHandoffR();
            Assert.That(handoff.Succeeded, Is.True);
            Assert.That(handoff.DidSwap, Is.True);
            Assert.That(handoff.ExecutorId, Is.EqualTo("claude"));
            Assert.That(handoff.IsGolden, Is.True);
            Assert.That(handoff.InterruptedBoss, Is.True);
            Assert.That(_boss.IsBroken, Is.True, "RefactorDetonate must interrupt Gold Telegraph into 5.0s OverloadBreak.");
            Assert.That(_boss.CurrentBreakKind, Is.EqualTo(BossBreakKind.OverloadBreak));
            Assert.That(_encounter.ActiveCharacterId, Is.EqualTo("claude"));
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(60), "50 + 25 - 25 + 10 = 60 Token.");
            Assert.That(_boss.CurrentHp, Is.LessThan(hpBeforeR));
            _timeScale.ResetAll();

            // 4. Immediately spend 60 Token on Claude Burst Q during Break (1.5x damage = 660).
            int hpBeforeQ = _boss.CurrentHp;
            Assert.That(_encounter.ExecuteBurstQ(), Is.True);
            Assert.That(_encounter.TokenPool.Current, Is.Zero);
            Assert.That(hpBeforeQ - _boss.CurrentHp, Is.EqualTo(CombatDamageCalculator.ComputeBurstQDamage("claude", isBossBroken: true)));
            Assert.That(dialogues.Count, Is.GreaterThanOrEqualTo(1), "Expected AI-girl battle dialogue on golden handoff / break.");
        }

        private IEnumerator PerformNormalAttackAndWaitForStrike()
        {
            Assert.That(_encounter.TriggerNormalAttack(), Is.True);
            for (int f = 0; f < 20 && _encounter.HasPendingNormalStrike; f++) yield return null;
            Assert.That(_encounter.HasPendingNormalStrike, Is.False, "Normal strike did not resolve in time.");
            Assert.That(_encounter.LastNormalStrikeHit, Is.True, "Expected normal strike to hit Boss.");
            _timeScale.ResetAll();
        }

        [UnityTest]
        public IEnumerator ClaudeTargetMark_RetainsSixStacks_AndHandoffLaunchesSixHomingMissiles()
        {
            _switcher.SwitchToIndex(1); // Claude
            PlacePlayer(_boss.transform.position - Vector3.forward * 2.4f);

            // Claude Low E applies 1 initial stack; 5 normal hits bring it to 6 stacks and retain it.
            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True);
            for (int i = 0; i < 5; i++)
            {
                yield return PerformNormalAttackAndWaitForStrike();
            }

            ContextPayload mark = _encounter.ContextManager.GetEligiblePayload();
            Assert.That(mark, Is.Not.Null);
            Assert.That(mark.Type, Is.EqualTo(PayloadType.TargetMark));
            Assert.That(mark.RecordedHits, Is.EqualTo(6));

            int hpBeforeMissiles = _boss.CurrentHp;
            int tokenBeforeMissiles = _encounter.TokenPool.Current;
            HandoffResult result = _encounter.ExecuteHandoffR();
            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.DidSwap, Is.True);
            Assert.That(result.ExecutorId, Is.EqualTo("deepseek"));
            Assert.That(result.ActionType, Is.EqualTo(HandoffActionType.HomingBarrage));
            Assert.That(result.MissileCount, Is.EqualTo(6));

            // Allow homing missiles to fly and impact Boss.
            for (int i = 0; i < 90; i++) yield return null;
            int expectedTotalMissileDmg = 6 * CombatDamageCalculator.ComputeHomingMissileDamage(EffortTier.Low, isBossBroken: false);
            Assert.That(hpBeforeMissiles - _boss.CurrentHp, Is.EqualTo(expectedTotalMissileDmg));
            int expectedRefund = CombatDamageCalculator.ComputeHomingBarrageTokenRefund(6);
            Assert.That(_encounter.TokenPool.Current, Is.EqualTo(Mathf.Min(CombatBalanceDefaults.MaxToken, tokenBeforeMissiles + expectedRefund)),
                "Hit-confirmed HomingBarrage should grant its bounded once-per-mark Token refund.");
        }

        [UnityTest]
        public IEnumerator ClaudeTargetMark_NextHitAfterMaxStacks_TriggersMeleeFinisherExclusiveWithR()
        {
            _switcher.SwitchToIndex(1); // Claude
            PlacePlayer(_boss.transform.position - Vector3.forward * 2.4f);

            Assert.That(_encounter.ExecuteSkillE(EffortTier.Low), Is.True); // 1 stack
            for (int i = 0; i < 5; i++)
            {
                yield return PerformNormalAttackAndWaitForStrike();
            }

            int hpBeforeFinisher = _boss.CurrentHp;
            yield return PerformNormalAttackAndWaitForStrike(); // Next hit after 6 stacks -> Finisher!
            int delta = hpBeforeFinisher - _boss.CurrentHp;
            Assert.That(delta, Is.GreaterThan(CombatDamageCalculator.ComputeMarkMeleeFinisherDamage(6, false)),
                "Expected normal hit + 6-stack melee finisher damage.");

            // Mark consumed -> R handoff must be a clean no-op.
            Assert.That(_encounter.ExecuteHandoffR().Succeeded, Is.False);
        }

        [UnityTest]
        public IEnumerator ConservativeCounterplay_CoverBlocksGoldBlast_AndNormalsBreakToughness()
        {
            // CoverPillar_Left is at (-7, 1.8, 2.5), Boss at (0, 0, 8.5).
            // Place player directly behind CoverPillar_Left along Boss -> Pillar ray.
            Vector3 bossPos = _boss.transform.position;
            Vector3 pillarPos = new Vector3(-7.0f, 0f, 2.5f);
            Vector3 behindPillar = pillarPos + (pillarPos - bossPos).normalized * 2.4f;
            behindPillar.y = 0.05f;
            PlacePlayer(behindPillar);
            yield return null;

            int hpBefore = _encounter.PlayerHp;
            bool tookDamage = _encounter.ResolveBossAttackForTest(9002, bossPos, 22f, isGoldBlast: true);
            Assert.That(tookDamage, Is.False, "CoverPillar_Left must block Boss Gold Blast.");
            Assert.That(_encounter.PlayerHp, Is.EqualTo(hpBefore));

            // Move beside Boss and break toughness purely with normal attacks (zero R handoff).
            PlacePlayer(bossPos - Vector3.forward * 2.4f);
            for (int i = 0; i < 32 && !_boss.IsBroken; i++)
            {
                yield return PerformNormalAttackAndWaitForStrike();
            }

            Assert.That(_boss.IsBroken, Is.True, "Boss must remain breakable via regular toughness depletion without R handoff.");
            Assert.That(_boss.CurrentBreakKind, Is.EqualTo(BossBreakKind.Stagger), "Regular toughness depletion grants Stagger, distinct from Gold OverloadBreak.");
        }
    }
}
