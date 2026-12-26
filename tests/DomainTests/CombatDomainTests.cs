using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class CombatDomainTests
    {
        private const string DeepSeekId = "deepseek";
        private const string ClaudeId = "claude";
        private const string DeepSeekR1 = "deepseek_r1";
        private const string ClaudeSonnet = "claude_sonnet";

        [Test]
        public void TokenPool_NormalSwingsAndOutOfCombatRegen_RespectCaps()
        {
            var pool = new TokenPool();
            Assert.That(pool.Current, Is.EqualTo(50));

            Assert.That(pool.GainFromNormalSwing(1), Is.EqualTo(5));
            Assert.That(pool.GainFromNormalSwing(2), Is.EqualTo(5));
            Assert.That(pool.GainFromNormalSwing(3), Is.EqualTo(10));
            Assert.That(pool.Current, Is.EqualTo(70));

            // Regen never reduces tokens that are already above baseline 50.
            pool.RegenerateOutOfCombat(10f, 5f);
            Assert.That(pool.Current, Is.EqualTo(70));

            Assert.That(pool.TrySpend(60), Is.True);
            Assert.That(pool.Current, Is.EqualTo(10));

            // Regen restores smoothly up to baseline 50 and stops there.
            pool.RegenerateOutOfCombat(100f, 10f);
            Assert.That(pool.Current, Is.EqualTo(50));
        }

        [Test]
        public void TokenPool_PerfectDodgeAndOrbRefund_EnforceAntiExploitRules()
        {
            var pool = new TokenPool();

            Assert.That(pool.TryGainFromPerfectDodge(enemyAttackInstanceId: 42), Is.True);
            Assert.That(pool.TryGainFromPerfectDodge(enemyAttackInstanceId: 42), Is.False);
            Assert.That(pool.Current, Is.EqualTo(75));

            // Empty-air orb never refunds.
            Assert.That(pool.TryGainFromOrbRefund(orbPayloadId: 7, hitValidEnemy: false, refundAmount: 20), Is.False);
            Assert.That(pool.Current, Is.EqualTo(75));

            // Valid hit refunds once per orb payload ID.
            Assert.That(pool.TryGainFromOrbRefund(orbPayloadId: 7, hitValidEnemy: true, refundAmount: 20), Is.True);
            Assert.That(pool.TryGainFromOrbRefund(orbPayloadId: 7, hitValidEnemy: true, refundAmount: 20), Is.False);
            Assert.That(pool.Current, Is.EqualTo(95));

            pool.ResetForNewEncounter();
            Assert.That(pool.TryGainFromPerfectDodge(enemyAttackInstanceId: 42), Is.True);
            Assert.That(pool.Current, Is.EqualTo(100));
        }

        [TestCase(EffortTier.Low, 70, true)]
        [TestCase(EffortTier.Medium, 60, true)]
        [TestCase(EffortTier.High, 45, false)]
        [TestCase(EffortTier.Max, 30, false)]
        public void EffortTier_GoldenHandoffTokenTable_MatchesDesignExpectations(
            EffortTier tier,
            int expectedTokenAfterGoldenHandoff,
            bool expectedCanCastQ)
        {
            var pool = new TokenPool();
            Assert.That(pool.TryGainFromPerfectDodge(1), Is.True); // 50 -> 75

            EffortSpec spec = CombatBalanceDefaults.GetDeepSeekSpec(tier);
            Assert.That(pool.TrySpend(spec.TokenCost), Is.True);
            pool.GainFromGoldenHandoff();

            Assert.That(pool.Current, Is.EqualTo(expectedTokenAfterGoldenHandoff));
            Assert.That(pool.CanAfford(CombatBalanceDefaults.BurstQTokenCost), Is.EqualTo(expectedCanCastQ));
        }

        [Test]
        public void LowNormalHandoff_AfterPerfectDodge_StillAllowsQ_WatchItemConfirmed()
        {
            var pool = new TokenPool();
            Assert.That(pool.TryGainFromPerfectDodge(1), Is.True); // 75
            Assert.That(pool.TrySpend(CombatBalanceDefaults.DeepSeekLow.TokenCost), Is.True); // 60

            // No golden bonus on normal handoff, yet 60 still affords Q.
            Assert.That(pool.Current, Is.EqualTo(60));
            Assert.That(pool.CanAfford(CombatBalanceDefaults.BurstQTokenCost), Is.True);
        }

        [Test]
        public void TimingWindowCalculator_MatchesDoc1BaselineAndComparisonTables()
        {
            EffortSpec low = CombatBalanceDefaults.DeepSeekLow;
            EffortSpec med = CombatBalanceDefaults.DeepSeekMedium;
            EffortSpec high = CombatBalanceDefaults.DeepSeekHigh;

            Assert.That(TimingWindowCalculator.GetGoldenWindowEntrySeconds(low), Is.EqualTo(1.625f).Within(0.001f));
            Assert.That(TimingWindowCalculator.ComputeGoldenOverlapSeconds(low, 2.5f, 0f), Is.EqualTo(0.625f).Within(0.001f));
            Assert.That(TimingWindowCalculator.ComputeGoldenOverlapSeconds(low, 2.5f, 0.15f), Is.EqualTo(0.625f).Within(0.001f));

            Assert.That(TimingWindowCalculator.GetGoldenWindowEntrySeconds(med), Is.EqualTo(2.400f).Within(0.001f));
            Assert.That(TimingWindowCalculator.ComputeGoldenOverlapSeconds(med, 2.5f, 0f), Is.EqualTo(0.100f).Within(0.001f));
            Assert.That(TimingWindowCalculator.ComputeGoldenOverlapSeconds(med, 2.5f, 0.15f), Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(TimingWindowCalculator.ComputeGoldenOverlapSeconds(med, 2.8f, 0.15f), Is.EqualTo(0.250f).Within(0.001f));

            Assert.That(TimingWindowCalculator.GetGoldenWindowEntrySeconds(high), Is.EqualTo(2.167f).Within(0.001f));
            Assert.That(TimingWindowCalculator.ComputeGoldenOverlapSeconds(high, 2.5f, 0f), Is.EqualTo(0.333f).Within(0.001f));
            Assert.That(TimingWindowCalculator.ComputeGoldenOverlapSeconds(high, 2.5f, 0.15f), Is.EqualTo(0.183f).Within(0.001f));
            Assert.That(
                TimingWindowCalculator.GetTotalDetonationSeconds(high),
                Is.LessThan(CombatBalanceDefaults.BossBreakDurationSeconds));

            Assert.Throws<InvalidOperationException>(() =>
                TimingWindowCalculator.GetGoldenWindowEntrySeconds(CombatBalanceDefaults.DeepSeekMax));
        }

        [Test]
        public void ZeroDeadlockRKey_HandlesAllThreeCasesAndGoldenBonus()
        {
            var manager = new CombatContextManager();
            var pool = new TokenPool();

            // Case 1: no eligible payload -> no-op.
            HandoffResult emptyResult = manager.TryExecuteHandoff(DeepSeekId, ClaudeId, pool);
            Assert.That(emptyResult.Succeeded, Is.False);

            // Case 2: current == owner -> swap to partner and transform; advance orb into golden window.
            var orb = new ContextPayload(1, PayloadType.ChargeOrb, DeepSeekId, DeepSeekR1, EffortTier.Medium, durationSeconds: 3.0f);
            manager.RegisterPayload(orb);
            Assert.That(pool.TryGainFromPerfectDodge(10), Is.True); // 75
            Assert.That(pool.TrySpend(CombatBalanceDefaults.DeepSeekMedium.TokenCost), Is.True); // 50
            manager.Tick(2.1f); // maturity = 0.70 (inside 0.65..0.90 golden window)

            HandoffResult swapResult = manager.TryExecuteHandoff(DeepSeekId, ClaudeId, pool, bossInGoldTelegraph: true);
            Assert.That(swapResult.Succeeded, Is.True);
            Assert.That(swapResult.DidSwap, Is.True);
            Assert.That(swapResult.ExecutorId, Is.EqualTo(ClaudeId));
            Assert.That(swapResult.ActionType, Is.EqualTo(HandoffActionType.RefactorDetonate));
            Assert.That(swapResult.IsGolden, Is.True);
            Assert.That(swapResult.InterruptedBoss, Is.True);
            Assert.That(swapResult.TokenAwarded, Is.EqualTo(10));
            Assert.That(pool.Current, Is.EqualTo(60));

            // No secondary handoff after consuming.
            Assert.That(manager.TryExecuteHandoff(ClaudeId, DeepSeekId, pool).Succeeded, Is.False);

            // Case 3: player already swapped manually (current != owner) -> transform in-place without swapping.
            var earlyOrb = new ContextPayload(2, PayloadType.ChargeOrb, DeepSeekId, DeepSeekR1, EffortTier.Low, durationSeconds: 2.5f);
            manager.RegisterPayload(earlyOrb);
            HandoffResult inPlaceResult = manager.TryExecuteHandoff(ClaudeId, DeepSeekId, pool, bossInGoldTelegraph: true);
            Assert.That(inPlaceResult.Succeeded, Is.True);
            Assert.That(inPlaceResult.DidSwap, Is.False);
            Assert.That(inPlaceResult.ExecutorId, Is.EqualTo(ClaudeId));
            Assert.That(inPlaceResult.IsGolden, Is.False);
            Assert.That(inPlaceResult.InterruptedBoss, Is.True); // Any maturity interrupts Boss gold telegraph.
            Assert.That(inPlaceResult.TokenAwarded, Is.EqualTo(0));
        }

        [Test]
        public void PayloadLifecycle_MultipleActivePassiveDoesNotHijackAndDeadTargetsCleanUp()
        {
            var manager = new CombatContextManager();

            var firstOrb = new ContextPayload(1, PayloadType.ChargeOrb, DeepSeekId, DeepSeekR1, EffortTier.Medium, durationSeconds: 3.0f);
            manager.RegisterPayload(firstOrb);

            // Passive/plugin mark must NOT steal HandoffEligible from active orb.
            var passiveMark = new ContextPayload(
                2, PayloadType.TargetMark, ClaudeId, ClaudeSonnet, EffortTier.Low, durationSeconds: 6.0f, targetEntityIds: new[] { 101 });
            manager.RegisterPayload(passiveMark, isPassiveOrPluginDerived: true);
            Assert.That(manager.GetEligiblePayload().Id, Is.EqualTo(1));

            // A new active skill strips eligibility from the old orb without killing it.
            var zone = new ContextPayload(3, PayloadType.FieldZone, DeepSeekId, DeepSeekR1, EffortTier.Medium, durationSeconds: 7.0f);
            manager.RegisterPayload(zone);
            Assert.That(firstOrb.IsActive, Is.True);
            Assert.That(firstOrb.HandoffEligible, Is.False);
            Assert.That(manager.GetEligiblePayload().Id, Is.EqualTo(3));

            // Dead entity removes target safely and expires empty mark.
            manager.NotifyEntityDied(101);
            Assert.That(passiveMark.IsExpired, Is.True);

            // First orb still expires naturally after 3.0s while zone remains active.
            List<ContextPayload> expired = manager.Tick(3.0f);
            Assert.That(expired.Count, Is.EqualTo(1));
            Assert.That(expired[0].Id, Is.EqualTo(1));
            Assert.That(zone.IsActive, Is.True);
        }

        [TestCase(6)]
        [TestCase(10)]
        public void ClaudeTargetMark_NthHitRetainsAndNPlus1TriggersMeleeFinisher(int maxStacks)
        {
            var mark = new ContextPayload(
                id: 10,
                type: PayloadType.TargetMark,
                ownerId: ClaudeId,
                variantId: ClaudeSonnet,
                effortTier: EffortTier.Low,
                durationSeconds: 6.0f,
                initialRecordedHits: 0,
                maxRecordedHits: maxStacks,
                targetEntityIds: new[] { 200 });

            for (int hit = 1; hit <= maxStacks; hit++)
            {
                MarkHitOutcome outcome = mark.ApplyNormalHit(1);
                Assert.That(outcome, Is.EqualTo(MarkHitOutcome.StackAdded));
                Assert.That(mark.RecordedHits, Is.EqualTo(hit));
                Assert.That(mark.IsActive, Is.True);
            }

            // (N+1)th hit triggers melee finisher and consumes mark.
            MarkHitOutcome finisher = mark.ApplyNormalHit(1);
            Assert.That(finisher, Is.EqualTo(MarkHitOutcome.MeleeFinisherTriggered));
            Assert.That(mark.IsConsumed, Is.True);
            Assert.That(mark.IsActive, Is.False);
        }

        [Test]
        public void ClaudeTargetMark_HandoffMutuallyExclusiveWithFinisherAndZeroStackFloorIsOne()
        {
            var manager = new CombatContextManager();
            var pool = new TokenPool();

            // Zero-stack immediate R handoff guarantees at least 1 missile.
            var zeroMark = new ContextPayload(
                20, PayloadType.TargetMark, ClaudeId, ClaudeSonnet, EffortTier.Low, durationSeconds: 6.0f, initialRecordedHits: 0, targetEntityIds: new[] { 300 });
            manager.RegisterPayload(zeroMark);

            HandoffResult zeroResult = manager.TryExecuteHandoff(ClaudeId, DeepSeekId, pool);
            Assert.That(zeroResult.Succeeded, Is.True);
            Assert.That(zeroResult.ActionType, Is.EqualTo(HandoffActionType.HomingBarrage));
            Assert.That(zeroResult.MissileCount, Is.EqualTo(1));
            Assert.That(zeroMark.ApplyNormalHit(1), Is.EqualTo(MarkHitOutcome.IgnoredInactive));

            // Full 6-stack mark handed off launches 6 missiles and prevents subsequent melee finisher.
            var fullMark = new ContextPayload(
                21, PayloadType.TargetMark, ClaudeId, ClaudeSonnet, EffortTier.Medium, durationSeconds: 6.0f, initialRecordedHits: 6, targetEntityIds: new[] { 301 });
            manager.RegisterPayload(fullMark);

            HandoffResult fullResult = manager.TryExecuteHandoff(ClaudeId, DeepSeekId, pool);
            Assert.That(fullResult.Succeeded, Is.True);
            Assert.That(fullResult.MissileCount, Is.EqualTo(6));
            Assert.That(fullMark.ApplyNormalHit(1), Is.EqualTo(MarkHitOutcome.IgnoredInactive));
        }
    }
}
