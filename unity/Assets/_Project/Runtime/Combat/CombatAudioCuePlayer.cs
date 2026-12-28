using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Zero-dependency procedural combat audio cues synthesized via AudioClip.Create:
    /// - Crisp crystalline chime the moment a ChargeOrb enters the 65%-90% Golden Window
    /// - Rising warning shimmer when Boss starts Gold Charge telegraph
    /// - Distinct Golden Handoff / Overload Break vs Stagger Break impacts & Perfect Dodge ping
    /// Safe no-op in headless batchmode; disposes all generated AudioClips in OnDestroy.
    /// </summary>
    public sealed class CombatAudioCuePlayer : MonoBehaviour
    {
        private const int SampleRate = 22050;

        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private CombatEncounterController _encounter;

        private AudioSource _source;
        private AudioClip _goldenWindowClip;
        private AudioClip _goldTelegraphClip;
        private AudioClip _goldenHandoffClip;
        private AudioClip _normalHandoffClip;
        private AudioClip _zoneCollapseClip;
        private AudioClip _orbCastClip;
        private AudioClip _hitConfirmClip;
        private AudioClip _heavyHitClip;
        private AudioClip _overloadBreakClip;
        private AudioClip _staggerBreakClip;
        private AudioClip _perfectDodgeClip;

        private int _lastGoldenChimePayloadId = -1;
        private int _lastCastPayloadId = -1;
        private BossCombatState _lastBossState = BossCombatState.IdleMove;

#if UNITY_EDITOR
        public void ConfigureForEditor(CombatEventBus eventBus, CombatEncounterController encounter = null)
        {
            _eventBus = eventBus;
            _encounter = encounter;
        }
#endif

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0.55f;

            _goldenWindowClip = CreateTwoToneChime("Cue_GoldenWindow", 880f, 1318.5f, 0.22f, 0.42f);
            _goldTelegraphClip = CreateSweepTone("Cue_GoldTelegraph", 330f, 523.25f, 0.28f, 0.30f);
            _goldenHandoffClip = CreateGoldenChordImpact("Cue_GoldenHandoff", 0.38f, 0.56f);
            _normalHandoffClip = CreateSweepTone("Cue_NormalHandoff", 280f, 760f, 0.16f, 0.34f);
            _zoneCollapseClip = CreateImpactChime("Cue_ZoneCollapse", 95f, 620f, 0.36f, 0.52f);
            _orbCastClip = CreateTwoToneChime("Cue_OrbCast", 440f, 659.25f, 0.18f, 0.28f);
            _hitConfirmClip = CreateImpactChime("Cue_HitConfirm", 190f, 520f, 0.09f, 0.24f);
            _heavyHitClip = CreateImpactChime("Cue_HeavyHit", 125f, 680f, 0.16f, 0.36f);
            _overloadBreakClip = CreateImpactChime("Cue_OverloadBreak", 110f, 784f, 0.34f, 0.55f);
            _staggerBreakClip = CreateSweepTone("Cue_StaggerBreak", 260f, 150f, 0.20f, 0.36f);
            _perfectDodgeClip = CreateSweepTone("Cue_PerfectDodge", 660f, 1174.6f, 0.16f, 0.38f);
        }

        private void OnEnable()
        {
            if (_eventBus == null) return;
            _eventBus.EligiblePayloadChanged += HandlePayloadChanged;
            _eventBus.BossTelemetryUpdated += HandleBossTelemetry;
            _eventBus.HandoffExecuted += HandleHandoffExecuted;
            _eventBus.PerfectDodgeTriggered += HandlePerfectDodge;
            _eventBus.DamagePopRequested += HandleDamagePop;
        }

        private void OnDisable()
        {
            if (_eventBus == null) return;
            _eventBus.EligiblePayloadChanged -= HandlePayloadChanged;
            _eventBus.BossTelemetryUpdated -= HandleBossTelemetry;
            _eventBus.HandoffExecuted -= HandleHandoffExecuted;
            _eventBus.PerfectDodgeTriggered -= HandlePerfectDodge;
            _eventBus.DamagePopRequested -= HandleDamagePop;
        }

        private void OnDestroy()
        {
            DestroyClip(ref _goldenWindowClip);
            DestroyClip(ref _goldTelegraphClip);
            DestroyClip(ref _goldenHandoffClip);
            DestroyClip(ref _normalHandoffClip);
            DestroyClip(ref _zoneCollapseClip);
            DestroyClip(ref _orbCastClip);
            DestroyClip(ref _hitConfirmClip);
            DestroyClip(ref _heavyHitClip);
            DestroyClip(ref _overloadBreakClip);
            DestroyClip(ref _staggerBreakClip);
            DestroyClip(ref _perfectDodgeClip);
        }

        private void HandlePayloadChanged(ContextPayload payload)
        {
            if (payload == null)
            {
                _lastGoldenChimePayloadId = -1;
                return;
            }

            if (_lastCastPayloadId != payload.Id)
            {
                _lastCastPayloadId = payload.Id;
                Play(_orbCastClip, 0.72f);
            }

            bool inGolden = _encounter != null && _encounter.Mods != null
                ? payload.IsInGoldenWindow(_encounter.Mods.GoldenWindowMin, _encounter.Mods.GoldenWindowMax)
                : payload.IsInGoldenWindow();
            if (payload.Type == PayloadType.ChargeOrb && inGolden && _lastGoldenChimePayloadId != payload.Id)
            {
                _lastGoldenChimePayloadId = payload.Id;
                Play(_goldenWindowClip, 0.85f);
            }
        }

        private void HandleBossTelemetry(BossTelemetrySnapshot snap)
        {
            if (snap.State == _lastBossState) return;
            _lastBossState = snap.State;

            if (snap.State == BossCombatState.GoldChargeTelegraph) Play(_goldTelegraphClip, 0.70f);
            else if (snap.State == BossCombatState.Broken)
            {
                Play(snap.BreakKind == BossBreakKind.OverloadBreak ? _overloadBreakClip : _staggerBreakClip, 0.90f);
            }
        }

        private void HandleHandoffExecuted(HandoffResult result, int _)
        {
            if (result == null) return;
            if (result.ActionType == HandoffActionType.ZoneCollapse) Play(_zoneCollapseClip, 0.92f);
            else if (result.IsGolden) Play(_goldenHandoffClip, 0.95f);
            else Play(_normalHandoffClip, 0.82f);
        }

        private void HandleDamagePop(Vector3 _, int __, DamagePopKind kind)
        {
            if (kind == DamagePopKind.Normal) Play(_hitConfirmClip, 0.65f);
            else if (kind == DamagePopKind.MeleeFinisher || kind == DamagePopKind.BurstQ || kind == DamagePopKind.NaturalDetonation) Play(_heavyHitClip, 0.85f);
        }

        private void HandlePerfectDodge(int _) => Play(_perfectDodgeClip, 0.80f);

        private void Play(AudioClip clip, float volumeScale)
        {
            if (Application.isBatchMode || _source == null || clip == null) return;
            _source.PlayOneShot(clip, volumeScale);
        }

        private static AudioClip CreateTwoToneChime(string name, float f1, float f2, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            int half = count / 3;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float freq = i < half ? f1 : f2;
                float env = Mathf.Exp(-t * 12f) * Mathf.Clamp01(i / 80f);
                data[i] = (Mathf.Sin(2f * Mathf.PI * freq * t) * 0.75f + Mathf.Sin(4f * Mathf.PI * freq * t) * 0.25f) * env * amp;
            }

            return BuildClip(name, data);
        }

        private static AudioClip CreateSweepTone(string name, float startFreq, float endFreq, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float frac = i / (float)count;
                float freq = Mathf.Lerp(startFreq, endFreq, frac);
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float env = Mathf.Sin(frac * Mathf.PI) * Mathf.Exp(-frac * 2.2f);
                data[i] = Mathf.Sin(phase) * env * amp;
            }

            return BuildClip(name, data);
        }

        private static AudioClip CreateImpactChime(string name, float bassFreq, float bellFreq, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float bass = Mathf.Sin(2f * Mathf.PI * bassFreq * t) * Mathf.Exp(-t * 18f);
                float bell = Mathf.Sin(2f * Mathf.PI * bellFreq * t) * Mathf.Exp(-t * 9f);
                data[i] = (bass * 0.65f + bell * 0.55f) * amp;
            }

            return BuildClip(name, data);
        }

        private static AudioClip CreateGoldenChordImpact(string name, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float bass = Mathf.Sin(2f * Mathf.PI * (140f - 45f * (t / duration)) * t) * Mathf.Exp(-t * 15f) * 0.55f;
                float c6 = Mathf.Sin(2f * Mathf.PI * 1046.5f * t) * Mathf.Exp(-t * 8f) * 0.30f;
                float e6 = Mathf.Sin(2f * Mathf.PI * 1318.5f * t) * Mathf.Exp(-t * 7f) * 0.24f;
                float g6 = Mathf.Sin(2f * Mathf.PI * 1568.0f * t) * Mathf.Exp(-t * 6f) * 0.22f;
                data[i] = Mathf.Clamp((bass + c6 + e6 + g6) * amp, -0.95f, 0.95f);
            }

            return BuildClip(name, data);
        }

        private static AudioClip BuildClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip != null) Destroy(clip);
            clip = null;
        }
    }
}
