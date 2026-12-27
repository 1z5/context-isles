using UnityEngine;

namespace ContextIsles.Runtime.Core
{
    public enum TimeScaleChannel
    {
        Normal = 0,
        PerfectDodgeSlowMo = 1,
        Hitstop = 2
    }

    /// <summary>
    /// Single owner for global Time.timeScale with priority channels (Hitstop > PerfectDodgeSlowMo > Normal).
    /// Never sets Time.timeScale to 0f (clamped to >= MinTimeScale) to prevent division-by-zero bugs.
    /// </summary>
    public sealed class TimeScaleManager : MonoBehaviour
    {
        public const float MinTimeScale = 0.05f;

        private float _slowMoScale = 1f;
        private float _slowMoRemainingUnscaled;
        private float _hitstopScale = 1f;
        private float _hitstopRemainingUnscaled;

        public TimeScaleChannel ActiveChannel { get; private set; } = TimeScaleChannel.Normal;

        public void TriggerPerfectDodgeSlowMo(float timeScale, float durationRealSeconds)
        {
            if (durationRealSeconds <= 0f)
            {
                return;
            }

            _slowMoScale = Mathf.Clamp(timeScale, MinTimeScale, 1f);
            _slowMoRemainingUnscaled = Mathf.Max(_slowMoRemainingUnscaled, durationRealSeconds);
            ApplyEffectiveScale();
        }

        public void TriggerHitstop(float timeScale, float durationRealSeconds)
        {
            if (durationRealSeconds <= 0f)
            {
                return;
            }

            _hitstopScale = Mathf.Clamp(timeScale, MinTimeScale, 1f);
            _hitstopRemainingUnscaled = Mathf.Max(_hitstopRemainingUnscaled, durationRealSeconds);
            ApplyEffectiveScale();
        }

        public void ResetAll()
        {
            _slowMoRemainingUnscaled = 0f;
            _hitstopRemainingUnscaled = 0f;
            _slowMoScale = 1f;
            _hitstopScale = 1f;
            ActiveChannel = TimeScaleChannel.Normal;
            Time.timeScale = 1f;
        }

        private void Update()
        {
            float unscaledDt = Time.unscaledDeltaTime;

            if (_hitstopRemainingUnscaled > 0f)
            {
                _hitstopRemainingUnscaled = Mathf.Max(0f, _hitstopRemainingUnscaled - unscaledDt);
            }

            if (_slowMoRemainingUnscaled > 0f)
            {
                _slowMoRemainingUnscaled = Mathf.Max(0f, _slowMoRemainingUnscaled - unscaledDt);
            }

            ApplyEffectiveScale();
        }

        private void OnDisable()
        {
            ResetAll();
        }

        private void ApplyEffectiveScale()
        {
            if (_hitstopRemainingUnscaled > 0f)
            {
                ActiveChannel = TimeScaleChannel.Hitstop;
                Time.timeScale = _hitstopScale;
                return;
            }

            if (_slowMoRemainingUnscaled > 0f)
            {
                ActiveChannel = TimeScaleChannel.PerfectDodgeSlowMo;
                Time.timeScale = _slowMoScale;
                return;
            }

            ActiveChannel = TimeScaleChannel.Normal;
            Time.timeScale = 1f;
        }
    }
}
