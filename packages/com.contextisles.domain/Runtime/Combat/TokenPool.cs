using System;
using System.Collections.Generic;

namespace ContextIsles.Domain.Combat
{
    public sealed class TokenPool
    {
        private readonly HashSet<int> _rewardedDodgeAttackIds = new HashSet<int>();
        private readonly HashSet<int> _refundedOrbPayloadIds = new HashSet<int>();
        private float _regenRemainder;

        public TokenPool(
            int initialToken = CombatBalanceDefaults.DefaultStartToken,
            int maxToken = CombatBalanceDefaults.MaxToken,
            int baselineToken = CombatBalanceDefaults.DefaultStartToken)
        {
            if (maxToken <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxToken), "Max token must be positive.");
            }

            if (baselineToken < 0 || baselineToken > maxToken)
            {
                throw new ArgumentOutOfRangeException(nameof(baselineToken), "Baseline token must be within [0, maxToken].");
            }

            Max = maxToken;
            Baseline = baselineToken;
            Current = Clamp(initialToken);
        }

        public int Max { get; }
        public int Baseline { get; }
        public int Current { get; private set; }

        public bool CanAfford(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Cost cannot be negative.");
            }

            return Current >= amount;
        }

        public bool TrySpend(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount), "Spend amount cannot be negative.");
            }

            if (amount == 0)
            {
                return true;
            }

            if (Current < amount)
            {
                return false;
            }

            Current -= amount;
            return true;
        }

        public int GainFromNormalSwing(int swingIndex)
        {
            int gain;
            switch (swingIndex)
            {
                case 1:
                    gain = CombatBalanceDefaults.NormalSwing1TokenGain;
                    break;
                case 2:
                    gain = CombatBalanceDefaults.NormalSwing2TokenGain;
                    break;
                case 3:
                    gain = CombatBalanceDefaults.NormalSwing3TokenGain;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(swingIndex), swingIndex, "Swing index must be 1, 2, or 3.");
            }

            return AddClamped(gain);
        }

        public bool TryGainFromPerfectDodge(int enemyAttackInstanceId)
        {
            if (!_rewardedDodgeAttackIds.Add(enemyAttackInstanceId))
            {
                return false;
            }

            AddClamped(CombatBalanceDefaults.PerfectDodgeTokenGain);
            return true;
        }

        public int GainFromGoldenHandoff(int bonusAmount = CombatBalanceDefaults.GoldenHandoffTokenGain)
        {
            if (bonusAmount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(bonusAmount), "Bonus amount cannot be negative.");
            }

            return AddClamped(bonusAmount);
        }

        public bool TryGainFromOrbRefund(int orbPayloadId, bool hitValidEnemy, int refundAmount)
        {
            if (refundAmount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(refundAmount), "Refund amount cannot be negative.");
            }

            if (!hitValidEnemy || refundAmount == 0)
            {
                return false;
            }

            if (!_refundedOrbPayloadIds.Add(orbPayloadId))
            {
                return false;
            }

            AddClamped(refundAmount);
            return true;
        }

        public void RegenerateOutOfCombat(float deltaSeconds, float regenPerSecond)
        {
            if (deltaSeconds <= 0f || regenPerSecond <= 0f || Current >= Baseline)
            {
                _regenRemainder = 0f;
                return;
            }

            _regenRemainder += deltaSeconds * regenPerSecond;
            int wholeGain = (int)Math.Floor(_regenRemainder);
            if (wholeGain <= 0)
            {
                return;
            }

            _regenRemainder -= wholeGain;
            Current = Math.Min(Baseline, Current + wholeGain);
        }

        public void ResetForNewEncounter()
        {
            _rewardedDodgeAttackIds.Clear();
            _refundedOrbPayloadIds.Clear();
            _regenRemainder = 0f;
            if (Current < Baseline)
            {
                Current = Baseline;
            }
        }

        /// <summary>
        /// Hard practice reset (e.g. F5 in CombatSandbox): clears anti-exploit ledgers and restores the exact
        /// baseline, discarding any above-baseline carry-over that <see cref="ResetForNewEncounter"/> keeps.
        /// </summary>
        public void ResetToBaseline()
        {
            ResetForNewEncounter();
            Current = Baseline;
        }

        private int AddClamped(int delta)
        {
            int before = Current;
            Current = Clamp(Current + delta);
            return Current - before;
        }

        private int Clamp(int value)
        {
            if (value < 0)
            {
                return 0;
            }

            return value > Max ? Max : value;
        }
    }
}
