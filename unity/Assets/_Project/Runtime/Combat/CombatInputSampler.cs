using ContextIsles.Domain.Combat;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Combat
{
    public struct CombatInputFrame
    {
        public bool ResetRequested;
        public bool ToggleGoldDurationRequested;
        public bool ToggleScreenShakeRequested;
        public bool ToggleExperimentalLabRequested;
        public bool CursorRelockRequested;
        public bool SkillReleased;
        public EffortTier SkillTier;
    }

    /// <summary>
    /// Samples M1 combat input on real (unscaled) time.
    /// - E hold duration accrues in unscaled seconds, so perfect-dodge slow-mo or hitstop never stretches the
    ///   EffortTier thresholds; thresholds come from the Domain EffortSpec (docs/01: Medium 0.45s, High 1.0s).
    /// - A press and release inside the same frame still casts (Low) instead of being swallowed.
    /// - LMB / R / Q are pushed into the 150ms unscaled input buffer (LMB relocks cursor first if unlocked).
    /// </summary>
    public sealed class CombatInputSampler
    {
        private readonly CombatInputBuffer _buffer;

        public CombatInputSampler(CombatInputBuffer buffer)
        {
            _buffer = buffer;
        }

        public bool IsHoldingSkill { get; private set; }
        public float HoldElapsedUnscaled { get; private set; }
        public EffortTier PreviewTier => ComputeEffortTierFromHold(HoldElapsedUnscaled);

        public static EffortTier ComputeEffortTierFromHold(float holdSeconds)
        {
            if (holdSeconds + 1e-5f >= CombatBalanceDefaults.DeepSeekHigh.HoldSeconds) return EffortTier.High;
            if (holdSeconds + 1e-5f >= CombatBalanceDefaults.DeepSeekMedium.HoldSeconds) return EffortTier.Medium;
            return EffortTier.Low;
        }

        public void CancelHold()
        {
            IsHoldingSkill = false;
            HoldElapsedUnscaled = 0f;
        }

        public CombatInputFrame Sample(float unscaledNow, float unscaledDt, bool relockCursorOnLeftClick = false)
        {
            var frame = new CombatInputFrame();
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null)
            {
                frame.ResetRequested = kb.f5Key.wasPressedThisFrame;
                frame.ToggleGoldDurationRequested = kb.f8Key.wasPressedThisFrame;
                frame.ToggleScreenShakeRequested = kb.f9Key.wasPressedThisFrame;
                frame.ToggleExperimentalLabRequested = kb.f7Key.wasPressedThisFrame;
                if (kb.rKey.wasPressedThisFrame) _buffer.Push(BufferedCombatAction.HandoffR, unscaledNow);
                if (kb.qKey.wasPressedThisFrame) _buffer.Push(BufferedCombatAction.BurstQ, unscaledNow);
                SampleSkillHold(kb, unscaledDt, ref frame);
            }

            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                if (relockCursorOnLeftClick) frame.CursorRelockRequested = true;
                else _buffer.Push(BufferedCombatAction.NormalAttack, unscaledNow);
            }

            return frame;
        }

        private void SampleSkillHold(Keyboard kb, float unscaledDt, ref CombatInputFrame frame)
        {
            if (kb.eKey.wasPressedThisFrame)
            {
                IsHoldingSkill = true;
                HoldElapsedUnscaled = 0f;
            }
            else if (IsHoldingSkill)
            {
                // Include the release frame's dt so exact 27-frame (0.45s) and 60-frame (1.0s) holds do not undercount.
                HoldElapsedUnscaled += unscaledDt;
            }

            // Evaluated independently of the press branch: covers same-frame taps and lost release events.
            if (IsHoldingSkill && (kb.eKey.wasReleasedThisFrame || !kb.eKey.isPressed))
            {
                frame.SkillReleased = true;
                frame.SkillTier = ComputeEffortTierFromHold(HoldElapsedUnscaled);
                CancelHold();
            }
        }
    }
}
