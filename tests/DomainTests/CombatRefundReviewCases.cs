// Integrated from Codex review (ContextIsles / eed9e6f).
// Base golden reward is granted immediately on handoff; plugin hit-confirmed refunds must go
// through TokenPool.TryGainFromOrbRefund. Reusing a payload ID in the same encounter is rejected.
using System;
using ContextIsles.Domain.Combat;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class CombatRefundReviewCases
    {
        private static ContextPayload MakeLowOrb(int id)
        {
            EffortSpec spec = CombatBalanceDefaults.DeepSeekLow;
            return new ContextPayload(id, PayloadType.ChargeOrb, "deepseek", "deepseek_r1",
                spec.Tier, spec.PostReleaseDetonationSeconds, spec.InitialMaturity);
        }

        private static HandoffResult TriggerGolden(TokenPool pool)
        {
            var manager = new CombatContextManager();
            Assert.That(pool.TrySpend(CombatBalanceDefaults.DeepSeekLow.TokenCost), Is.True);
            manager.RegisterPayload(MakeLowOrb(7));
            manager.Tick(1.75f);
            HandoffResult result = manager.TryExecuteHandoff("deepseek", "claude", pool);
            Assert.That(result.IsGolden, Is.True);
            return result;
        }

        [Test]
        public void MissingAllTargetsPaysOnlyTheBaseTimingReward()
        {
            var pool = new TokenPool(50);
            HandoffResult result = TriggerGolden(pool);
            Assert.That(pool.TryGainFromOrbRefund(result.ConsumedPayloadId, false, 10), Is.False);
            Assert.That(pool.Current, Is.EqualTo(45), "50 - 15 + 10，空放不触发插件。");
        }

        [Test]
        public void FirstHitPaysPluginOnceEvenWithRepeatedCallbacks()
        {
            var pool = new TokenPool(50);
            HandoffResult result = TriggerGolden(pool);
            Assert.That(pool.TryGainFromOrbRefund(result.ConsumedPayloadId, true, 10), Is.True);
            Assert.That(pool.TryGainFromOrbRefund(result.ConsumedPayloadId, true, 10), Is.False);
            Assert.That(pool.Current, Is.EqualTo(55), "50 - 15 + 10 + 10，插件只发一次。");
        }

        [Test]
        public void SameEncounterCannotAcceptAnotherCastAndSilentlyDropItsRefund()
        {
            var manager = new CombatContextManager();
            var pool = new TokenPool(50);
            manager.RegisterPayload(MakeLowOrb(7));
            Assert.That(manager.Tick(2.5f).Count, Is.EqualTo(1));
            Assert.That(pool.TryGainFromOrbRefund(7, true, 20), Is.True);

            // 同一战斗可以明确拒绝复用旧 ID。若允许复用，就必须能分辨两次独立施法。
            ContextPayload another = MakeLowOrb(7);
            try { manager.RegisterPayload(another); }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }

            Assert.That(manager.Tick(2.5f).Count, Is.EqualTo(1));
            Assert.That(pool.TryGainFromOrbRefund(another.Id, true, 20), Is.True,
                "第二颗水核被正常登记并结算，却被当作第一颗的重复返还。");
        }
    }
}
