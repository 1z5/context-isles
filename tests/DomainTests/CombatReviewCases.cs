// Integrated from Codex review (ContextIsles / 3cbbeee) plus outside-window & uneven-step regressions.

using System;
using ContextIsles.Domain.Combat;
using NUnit.Framework;

namespace ContextIsles.Domain.Tests
{
    [TestFixture]
    public sealed class CombatReviewCases
    {
        private const string Deep = "deepseek";
        private const string Claude = "claude";

        private static ContextPayload Orb(int id = 1)
        {
            EffortSpec spec = CombatBalanceDefaults.DeepSeekMedium;
            return new ContextPayload(id, PayloadType.ChargeOrb, Deep, "deepseek_r1",
                spec.Tier, spec.PostReleaseDetonationSeconds, spec.InitialMaturity,
                targetEntityIds: new[] { 42 });
        }

        private static HandoffResult AtFrame(int frame, bool oneStep)
        {
            var manager = new CombatContextManager();
            manager.RegisterPayload(Orb());
            if (oneStep)
            {
                manager.Tick(frame / 60f);
            }
            else
            {
                for (int i = 0; i < frame; i++)
                    manager.Tick(1f / 60f);
            }
            return manager.TryExecuteHandoff(Deep, Claude, new TokenPool());
        }

        // 从松手出核时开始计时，两个端点分别为 65% 和 90%，按当前规则均包含。
        [TestCase(117)]
        [TestCase(162)]
        [Category("Timing")]
        public void GoldenBoundariesAgreeAcrossStepSizes(int frame)
        {
            HandoffResult direct = AtFrame(frame, true);
            HandoffResult stepped = AtFrame(frame, false);
            Assert.That(new[] { direct.IsGolden, stepped.IsGolden }, Is.EqualTo(new[] { true, true }),
                $"frame={frame}, one step={direct.IsGolden}, 60 Hz={stepped.IsGolden}");
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        [Category("Timing")]
        public void ThreeSecondsSettlesExactlyOnceAndClosesHandoff(int hz)
        {
            var manager = new CombatContextManager();
            ContextPayload orb = Orb();
            manager.RegisterPayload(orb);
            int settlements = 0;
            for (int i = 0; i < 3 * hz; i++)
                settlements += manager.Tick(1f / hz).Count;

            float remaining = orb.RemainingTime;
            HandoffResult late = manager.TryExecuteHandoff(Deep, Claude, new TokenPool());
            Assert.That(settlements == 1 && !late.Succeeded, Is.True,
                $"hz={hz}, settlements={settlements}, remaining={remaining:R}, late R={late.Succeeded}");
            Assert.That(manager.Tick(1f).Count, Is.Zero);
        }

        [TestCase(1.94f)]
        [TestCase(2.71f)]
        [Category("Timing")]
        public void OutsideGoldenWindow_IsRejectedAcrossStepModes(float targetSeconds)
        {
            var directManager = new CombatContextManager();
            directManager.RegisterPayload(Orb());
            directManager.Tick(targetSeconds);
            HandoffResult direct = directManager.TryExecuteHandoff(Deep, Claude, new TokenPool());

            var unevenManager = new CombatContextManager();
            unevenManager.RegisterPayload(Orb());
            float[] chunks = BuildUnevenSteps(targetSeconds);
            for (int i = 0; i < chunks.Length; i++)
            {
                unevenManager.Tick(chunks[i]);
            }
            HandoffResult uneven = unevenManager.TryExecuteHandoff(Deep, Claude, new TokenPool());

            Assert.That(direct.Succeeded && !direct.IsGolden, Is.True);
            Assert.That(uneven.Succeeded && !uneven.IsGolden, Is.True);
        }

        [Test]
        [Category("Timing")]
        public void PreExpiry_LeavesOrbActive()
        {
            var manager = new CombatContextManager();
            ContextPayload orb = Orb();
            manager.RegisterPayload(orb);

            Assert.That(manager.Tick(2.99f), Is.Empty);
            Assert.That(orb.IsActive, Is.True);
            Assert.That(orb.RemainingTime, Is.GreaterThan(0f));
        }

        [TestCase(1.95f, true)]
        [TestCase(2.70f, true)]
        [TestCase(3.00f, false)]
        [Category("Timing")]
        public void UnevenSteps_AgreeWithExactBoundariesAndExpiry(float targetSeconds, bool shouldBeGolden)
        {
            var manager = new CombatContextManager();
            ContextPayload orb = Orb();
            manager.RegisterPayload(orb);

            float[] steps = BuildUnevenSteps(targetSeconds);
            int expiredCount = 0;
            for (int i = 0; i < steps.Length; i++)
            {
                expiredCount += manager.Tick(steps[i]).Count;
            }

            if (targetSeconds >= 3.00f)
            {
                Assert.That(expiredCount, Is.EqualTo(1));
                Assert.That(manager.TryExecuteHandoff(Deep, Claude, new TokenPool()).Succeeded, Is.False);
            }
            else
            {
                Assert.That(expiredCount, Is.Zero);
                HandoffResult result = manager.TryExecuteHandoff(Deep, Claude, new TokenPool());
                Assert.That(result.Succeeded, Is.True);
                Assert.That(result.IsGolden, Is.EqualTo(shouldBeGolden));
            }
        }

        private static float[] BuildUnevenSteps(float totalSeconds)
        {
            double first = Math.Round((double)totalSeconds * 0.13d, 4);
            double second = Math.Round((double)totalSeconds * 0.27d, 4);
            double third = Math.Round((double)totalSeconds * 0.31d, 4);
            double fourth = (double)totalSeconds - first - second - third;
            return new[] { (float)first, (float)second, (float)third, (float)fourth };
        }

        private static void TryInvalidRegistration(CombatContextManager manager,
            Func<ContextPayload> makePayload)
        {
            try { manager.RegisterPayload(makePayload()); }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
        }

        [Test]
        [Category("Registration")]
        public void SameInstanceCannotAdvanceTwiceInOneTick()
        {
            var manager = new CombatContextManager();
            ContextPayload orb = Orb();
            manager.RegisterPayload(orb);
            TryInvalidRegistration(manager, () => orb);
            Assert.That(manager.Tick(1.5f), Is.Empty);
            Assert.That(orb.RemainingTime, Is.EqualTo(1.5f).Within(0.00001f));
            Assert.That(manager.Tick(1.5f).Count, Is.EqualTo(1));
        }

        [Test]
        [Category("Registration")]
        public void SameLiveIdCannotBeBothConsumedAndSettled()
        {
            var manager = new CombatContextManager();
            manager.RegisterPayload(Orb(7));
            TryInvalidRegistration(manager, () => Orb(7));
            HandoffResult result = manager.TryExecuteHandoff(Deep, Claude, new TokenPool());
            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.ConsumedPayloadId, Is.EqualTo(7));
            Assert.That(manager.Tick(3f), Is.Empty, "ID 7 已经接力消费，不能再自然结算。");
        }

        [Test]
        [Category("Registration")]
        public void NoTargetsCannotReplaceAnExistingOrb()
        {
            var manager = new CombatContextManager();
            ContextPayload orb = Orb();
            manager.RegisterPayload(orb);
            TryInvalidRegistration(manager, () => new ContextPayload(2, PayloadType.TargetMark,
                Claude, "claude_sonnet", EffortTier.Low, 6f, targetEntityIds: Array.Empty<int>()));
            Assert.That(manager.GetEligiblePayload(), Is.SameAs(orb));
        }

        [Test]
        [Category("Gameplay")]
        public void ZeroStacksWithALiveTargetStillGivesOneMissile()
        {
            var manager = new CombatContextManager();
            manager.RegisterPayload(new ContextPayload(3, PayloadType.TargetMark, Claude,
                "claude_sonnet", EffortTier.Low, 6f, targetEntityIds: new[] { 42 }));
            HandoffResult result = manager.TryExecuteHandoff(Claude, Deep, new TokenPool());
            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.MissileCount, Is.EqualTo(1));
        }

        [TestCase(EffortTier.Low, 1, 6, 1, 5)]
        [TestCase(EffortTier.Medium, 2, 6, 1, 4)]
        [TestCase(EffortTier.Medium, 2, 10, 2, 4)]
        [TestCase(EffortTier.High, 3, 10, 2, 4)]
        [Category("Gameplay")]
        public void MarkFinisherDependsOnStacksRatherThanNumberOfSwings(
            EffortTier tier, int initial, int cap, int increment, int swingsToFill)
        {
            var mark = new ContextPayload(4, PayloadType.TargetMark, Claude, "claude_sonnet",
                tier, tier == EffortTier.High ? 8f : 6f, initialRecordedHits: initial,
                maxRecordedHits: cap, targetEntityIds: new[] { 42 });
            for (int i = 0; i < swingsToFill; i++)
            {
                Assert.That(mark.RecordedHits, Is.LessThan(cap));
                Assert.That(mark.ApplyNormalHit(increment), Is.EqualTo(MarkHitOutcome.StackAdded));
            }
            Assert.That(mark.RecordedHits, Is.EqualTo(cap));
            Assert.That(mark.ApplyNormalHit(increment), Is.EqualTo(MarkHitOutcome.MeleeFinisherTriggered));
        }

        [Test]
        [Category("Gameplay")]
        public void LowNormalHandoffActuallyInterruptsAndLeavesEnoughForQ()
        {
            var pool = new TokenPool();
            var manager = new CombatContextManager();
            EffortSpec spec = CombatBalanceDefaults.DeepSeekLow;
            Assert.That(pool.TryGainFromPerfectDodge(19), Is.True);
            Assert.That(pool.TrySpend(spec.TokenCost), Is.True);
            manager.RegisterPayload(new ContextPayload(5, PayloadType.ChargeOrb, Deep,
                "deepseek_r1", spec.Tier, spec.PostReleaseDetonationSeconds,
                targetEntityIds: new[] { 42 }));
            HandoffResult r = manager.TryExecuteHandoff(Deep, Claude, pool, bossInGoldTelegraph: true);
            Assert.That(r.InterruptedBoss && r.Succeeded && !r.IsGolden, Is.True);
            Assert.That(pool.TrySpend(CombatBalanceDefaults.BurstQTokenCost), Is.True);
            Assert.That(pool.Current, Is.Zero);
        }

        [Test]
        [Category("Gameplay")]
        public void FieldZoneCollapsesOnlyOnceAndDoesNotTriggerOrbRewards()
        {
            var manager = new CombatContextManager();
            var pool = new TokenPool();
            manager.RegisterPayload(new ContextPayload(6, PayloadType.FieldZone, Deep,
                "deepseek_r1", EffortTier.Medium, 7f));
            manager.Tick(5f);
            HandoffResult r = manager.TryExecuteHandoff(Deep, Claude, pool, bossInGoldTelegraph: true);
            Assert.That(r.ActionType, Is.EqualTo(HandoffActionType.ZoneCollapse));
            Assert.That(r.IsGolden || r.InterruptedBoss, Is.False);
            Assert.That(pool.Current, Is.EqualTo(50));
            Assert.That(manager.Tick(7f), Is.Empty);
        }
    }
}
