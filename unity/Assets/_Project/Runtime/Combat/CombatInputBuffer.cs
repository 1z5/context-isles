using System.Collections.Generic;

namespace ContextIsles.Runtime.Combat
{
    public enum BufferedCombatAction
    {
        None = 0,
        NormalAttack = 1,
        HandoffR = 2,
        BurstQ = 3,
        Dodge = 4
    }

    /// <summary>
    /// Unscaled-time input buffer (150ms default) so inputs pressed during hitstop or swing recovery
    /// execute cleanly on the first available frame without being dropped.
    /// </summary>
    public sealed class CombatInputBuffer
    {
        private readonly float _windowSeconds;
        private readonly Dictionary<BufferedCombatAction, float> _expiresAt = new Dictionary<BufferedCombatAction, float>();

        public CombatInputBuffer(float windowSeconds = 0.15f)
        {
            _windowSeconds = windowSeconds;
        }

        public void Push(BufferedCombatAction action, float unscaledNow)
        {
            if (action == BufferedCombatAction.None)
            {
                return;
            }

            _expiresAt[action] = unscaledNow + _windowSeconds;
        }

        public bool ConsumeIfBuffered(BufferedCombatAction action, float unscaledNow)
        {
            if (_expiresAt.TryGetValue(action, out float expiry) && unscaledNow <= expiry)
            {
                _expiresAt.Remove(action);
                return true;
            }

            return false;
        }

        public void Clear()
        {
            _expiresAt.Clear();
        }
    }
}
