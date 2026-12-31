using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Zero-dependency procedural combat audio cues synthesized via AudioClip.Create:
    /// - Crisp crystalline chime the moment a ChargeOrb enters the 65%-90% Golden Window
    /// - Rising warning shimmer when Boss starts Gold Charge telegraph
    /// - Distinct Golden Handoff / Overload Break vs Stagger Break impacts & Perfect Dodge ping
    /// - Refined melee blade transients (tight Combo 3 impact without electronic bell tail) and crisp hydro splashes
    /// Safe no-op playback in headless batchmode while still firing <see cref="CuePlayed"/> and supporting WAV export.
    /// </summary>
    public sealed class CombatAudioCuePlayer : MonoBehaviour
    {
        public const string CampChatCueName = "Cue_CampChat";
        public const string TideLaunchCueName = "Cue_TideLaunch";
        public const string ModSelectCueName = "Cue_ModSelect";

        private const int SampleRate = 22050;
        private const float DefaultSourceVolume = 0.55f;

        private readonly struct GeneratedClipEntry
        {
            public readonly string Name;
            public readonly float[] Samples;

            public GeneratedClipEntry(string name, float[] samples)
            {
                Name = name;
                Samples = samples;
            }
        }

        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private CombatEncounterController _encounter;

        private readonly List<GeneratedClipEntry> _generatedClips = new List<GeneratedClipEntry>(24);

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
        private AudioClip _meleeWhooshLightClip;
        private AudioClip _meleeWhooshHeavyClip;
        private AudioClip _waterCastWhooshClip;
        private AudioClip _meleeHitLightClip;
        private AudioClip _meleeHitMediumClip;
        private AudioClip _meleeHitHeavyClip;
        private AudioClip _waterHitLightClip;
        private AudioClip _waterHitHeavyClip;
        private AudioClip _campChatClip;
        private AudioClip _tideLaunchClip;
        private AudioClip _modSelectClip;

        private int _lastGoldenChimePayloadId = -1;
        private int _lastCastPayloadId = -1;
        private BossCombatState _lastBossState = BossCombatState.IdleMove;

        /// <summary>
        /// Fired whenever a combat cue is triggered (even in headless batchmode), passing (clipName, effectiveVolume).
        /// </summary>
        public event Action<string, float> CuePlayed;

#if UNITY_EDITOR
        public void ConfigureForEditor(CombatEventBus eventBus, CombatEncounterController encounter = null)
        {
            _eventBus = eventBus;
            _encounter = encounter;
        }
#endif

        public void ExportAllClipsAsWav(string outputDir)
        {
            if (string.IsNullOrEmpty(outputDir)) return;
            Directory.CreateDirectory(outputDir);
            for (int i = 0; i < _generatedClips.Count; i++)
            {
                GeneratedClipEntry entry = _generatedClips[i];
                if (string.IsNullOrEmpty(entry.Name) || entry.Samples == null || entry.Samples.Length == 0) continue;
                WriteMonoPcm16Wav(Path.Combine(outputDir, entry.Name + ".wav"), entry.Samples, SampleRate);
            }
        }

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            if (_source == null) _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = DefaultSourceVolume;

            _generatedClips.Clear();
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
            _meleeWhooshLightClip = CreateWhoosh("Cue_MeleeWhooshLight", 0.14f, 1600f, 520f, 0.24f, 1337);
            _meleeWhooshHeavyClip = CreateWhoosh("Cue_MeleeWhooshHeavy", 0.22f, 1100f, 260f, 0.34f, 7331);
            _waterCastWhooshClip = CreateWaterCast("Cue_WaterCastWhoosh", 0.13f, 0.19f, 4242);
            _meleeHitLightClip = CreateBladeCut("Cue_MeleeHitLight", 0.10f, 265f, 1360f, 0.30f);
            _meleeHitMediumClip = CreateBladeCut("Cue_MeleeHitMedium", 0.12f, 295f, 1620f, 0.34f);
            _meleeHitHeavyClip = CreateHeavyBladeImpact("Cue_MeleeHitHeavy", 0.18f, 0.44f);
            _waterHitLightClip = CreateHydroImpact("Cue_WaterHitLight", 0.105f, 680f, 0.28f, isHeavy: false, seed: 9001);
            _waterHitHeavyClip = CreateHydroImpact("Cue_WaterHitHeavy", 0.175f, 460f, 0.39f, isHeavy: true, seed: 9002);
            _campChatClip = CreateCampChatChime(CampChatCueName, 0.20f, 0.28f);
            _tideLaunchClip = CreateTideLaunchChime(TideLaunchCueName, 0.36f, 0.38f);
            _modSelectClip = CreateModSelectChime(ModSelectCueName, 0.32f, 0.38f);
        }

        public void PlayCampChatCue() => Play(_campChatClip, 0.78f);
        public void PlayTideLaunchCue() => Play(_tideLaunchClip, 0.85f);
        public void PlayModSelectCue() => Play(_modSelectClip, 0.85f);

        private void OnEnable()
        {
            if (_eventBus == null) return;
            _eventBus.EligiblePayloadChanged += HandlePayloadChanged;
            _eventBus.BossTelemetryUpdated += HandleBossTelemetry;
            _eventBus.HandoffExecuted += HandleHandoffExecuted;
            _eventBus.PerfectDodgeTriggered += HandlePerfectDodge;
            _eventBus.DamagePopRequested += HandleDamagePop;
            _eventBus.StrikeAudioRequested += HandleStrikeAudio;
        }

        private void OnDisable()
        {
            if (_eventBus == null) return;
            _eventBus.EligiblePayloadChanged -= HandlePayloadChanged;
            _eventBus.BossTelemetryUpdated -= HandleBossTelemetry;
            _eventBus.HandoffExecuted -= HandleHandoffExecuted;
            _eventBus.PerfectDodgeTriggered -= HandlePerfectDodge;
            _eventBus.DamagePopRequested -= HandleDamagePop;
            _eventBus.StrikeAudioRequested -= HandleStrikeAudio;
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
            DestroyClip(ref _meleeWhooshLightClip);
            DestroyClip(ref _meleeWhooshHeavyClip);
            DestroyClip(ref _waterCastWhooshClip);
            DestroyClip(ref _meleeHitLightClip);
            DestroyClip(ref _meleeHitMediumClip);
            DestroyClip(ref _meleeHitHeavyClip);
            DestroyClip(ref _waterHitLightClip);
            DestroyClip(ref _waterHitHeavyClip);
            DestroyClip(ref _campChatClip);
            DestroyClip(ref _tideLaunchClip);
            DestroyClip(ref _modSelectClip);
            _generatedClips.Clear();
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
            // Normal attacks play layered swing/contact cues via StrikeAudioRequested (no muddy double hit beep).
            if (kind == DamagePopKind.MeleeFinisher || kind == DamagePopKind.BurstQ || kind == DamagePopKind.NaturalDetonation) Play(_heavyHitClip, 0.85f);
        }

        private void HandleStrikeAudio(CombatStrikeAudioKind kind)
        {
            switch (kind)
            {
                case CombatStrikeAudioKind.MeleeWhooshLight: Play(_meleeWhooshLightClip, 0.62f); break;
                case CombatStrikeAudioKind.MeleeWhooshHeavy: Play(_meleeWhooshHeavyClip, 0.78f); break;
                case CombatStrikeAudioKind.WaterCastWhoosh: Play(_waterCastWhooshClip, 0.56f); break;
                case CombatStrikeAudioKind.MeleeHitLight: Play(_meleeHitLightClip, 0.78f); break;
                case CombatStrikeAudioKind.MeleeHitMedium: Play(_meleeHitMediumClip, 0.84f); break;
                case CombatStrikeAudioKind.MeleeHitHeavy: Play(_meleeHitHeavyClip, 0.94f); break;
                case CombatStrikeAudioKind.WaterHitLight: Play(_waterHitLightClip, 0.74f); break;
                case CombatStrikeAudioKind.WaterHitHeavy: Play(_waterHitHeavyClip, 0.88f); break;
            }
        }

        private void HandlePerfectDodge(int _) => Play(_perfectDodgeClip, 0.80f);

        private void Play(AudioClip clip, float volumeScale)
        {
            if (clip == null) return;
            CuePlayed?.Invoke(clip.name, volumeScale * (_source != null ? _source.volume : DefaultSourceVolume));
            if (Application.isBatchMode || _source == null) return;
            _source.PlayOneShot(clip, volumeScale);
        }

        private AudioClip CreateTwoToneChime(string name, float f1, float f2, float duration, float amp)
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

        private AudioClip CreateSweepTone(string name, float startFreq, float endFreq, float duration, float amp)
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

        private AudioClip CreateImpactChime(string name, float bassFreq, float bellFreq, float duration, float amp)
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

        private AudioClip CreateGoldenChordImpact(string name, float duration, float amp)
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

        private AudioClip CreateWhoosh(string name, float duration, float startHz, float endHz, float amp, int seed)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            var rng = new System.Random(seed);
            float lp = 0f;
            for (int i = 0; i < count; i++)
            {
                float frac = i / (float)count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(startHz, endHz, frac);
                float alpha = Mathf.Clamp01((2f * Mathf.PI * cutoff) / SampleRate);
                lp += alpha * (white - lp);
                float env = Mathf.Sin(frac * Mathf.PI) * Mathf.Clamp01(frac * 6f);
                data[i] = Mathf.Clamp(lp * env * amp * 1.9f, -0.9f, 0.9f);
            }

            return BuildClip(name, data);
        }

        private AudioClip CreateWaterCast(string name, float duration, float amp, int seed)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            var rng = new System.Random(seed);
            float lp = 0f;
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float frac = i / (float)count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float cutoff = Mathf.Lerp(320f, 880f, frac);
                lp += Mathf.Clamp01((2f * Mathf.PI * cutoff) / SampleRate) * (white - lp);
                float freq = Mathf.Lerp(330f, 720f, frac * frac);
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float env = Mathf.Sin(frac * Mathf.PI) * Mathf.Clamp01(frac * 8f);
                float softRush = lp * 0.42f;
                float liquidSwirl = Mathf.Sin(phase) * 0.52f;
                data[i] = Mathf.Clamp((softRush + liquidSwirl) * env * amp, -0.9f, 0.9f);
            }

            return BuildClip(name, data);
        }

        private AudioClip CreateBladeCut(string name, float duration, float bodyHz, float ringHz, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            var rng = new System.Random((int)ringHz);
            float prevWhite = 0f;
            float prevHp = 0f;
            float bodyPhase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp1 = (white - prevWhite) * 0.65f;
                float hp2 = (hp1 - prevHp) * 0.72f;
                prevWhite = white;
                prevHp = hp1;

                // Crisp high-frequency metallic blade shear + tight scrape; subdued inharmonic steel shimmer (no synth chirp).
                float razorShear = hp2 * Mathf.Exp(-t * 88f) * 0.76f;
                float edgeScrape = hp1 * Mathf.Exp(-t * 46f) * 0.34f;
                bodyPhase += (2f * Mathf.PI * (bodyHz * Mathf.Exp(-t * 16f))) / SampleRate;
                float body = Mathf.Sin(bodyPhase) * Mathf.Exp(-t * 42f) * 0.44f;
                float steelCluster = (
                    Mathf.Sin(2f * Mathf.PI * ringHz * t) * 0.36f
                    + Mathf.Sin(2f * Mathf.PI * (ringHz * 1.37f) * t) * 0.28f
                    + Mathf.Sin(2f * Mathf.PI * (ringHz * 1.83f) * t) * 0.20f
                    + Mathf.Sin(2f * Mathf.PI * (ringHz * 2.41f) * t) * 0.16f) * Mathf.Exp(-t * 54f) * 0.22f;
                data[i] = Mathf.Clamp((razorShear + edgeScrape + body + steelCluster) * amp, -0.95f, 0.95f);
            }

            return BuildClip(name, data);
        }

        private AudioClip CreateHeavyBladeImpact(string name, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            var rng = new System.Random(3003);
            float prevWhite = 0f;
            float bassPhase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hpNoise = (white - prevWhite) * 0.65f;
                prevWhite = white;

                // Weighty low-end punch + razor blade cut transient; 880Hz sheen heavily shortened/attenuated (zero electronic bell tail).
                float bassFreq = 132f * Mathf.Exp(-t * 8.5f) + 54f;
                bassPhase += (2f * Mathf.PI * bassFreq) / SampleRate;
                float bass = Mathf.Sin(bassPhase) * Mathf.Exp(-t * 20f) * 0.66f;
                float bladeTransient = hpNoise * Mathf.Exp(-t * 92f) * 0.56f;
                float steelCut = (Mathf.Sin(2f * Mathf.PI * 1440f * t) * 0.60f
                    + Mathf.Sin(2f * Mathf.PI * 2180f * t) * 0.40f) * Mathf.Exp(-t * 44f) * 0.28f;
                float briefGlint = Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Exp(-t * 38f) * 0.14f;
                data[i] = Mathf.Clamp((bass + bladeTransient + steelCut + briefGlint) * amp, -0.95f, 0.95f);
            }

            return BuildClip(name, data);
        }

        private AudioClip CreateHydroImpact(string name, float duration, float bubbleHz, float amp, bool isHeavy, int seed)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            var rng = new System.Random(seed);
            float lpFast = 0f;
            float lpMid = 0f;
            float lpLow = 0f;
            float prevWhite = 0f;
            float bodyPhase = 0f;
            float dropPhase = 0f;
            float bassPhase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float frac = i / (float)count;

                // Broadband crisp liquid break snap + textured droplet splatter (replaces pure-sine bubble ping).
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hpSnap = (white - prevWhite) * 0.62f;
                prevWhite = white;

                lpFast += 0.52f * (white - lpFast);
                lpMid += 0.24f * (white - lpMid);
                lpLow += 0.08f * (white - lpLow);
                float midSplashBand = lpFast - lpLow;
                float bodySplashBand = lpMid - lpLow;

                float impactSnap = hpSnap * Mathf.Exp(-t * (isHeavy ? 52f : 72f)) * 0.56f;
                float granuleMod = 0.72f + 0.28f * Mathf.Sin(t * (isHeavy ? 210f : 290f) + white * 0.6f);
                float splashSpray = midSplashBand * granuleMod * Mathf.Exp(-t * (isHeavy ? 22f : 36f)) * 0.72f;

                float secondarySpray = 0f;
                if (t > 0.020f)
                {
                    float ts = t - 0.020f;
                    secondarySpray = bodySplashBand * Mathf.Exp(-ts * (isHeavy ? 18f : 34f)) * (isHeavy ? 0.52f : 0.36f);
                }

                // Subtle damped aqueous thud + minimal low-gain droplet hint (no cartoon sine beep).
                bodyPhase += (2f * Mathf.PI * Mathf.Lerp(235f, 128f, Mathf.Clamp01(frac * 1.6f))) / SampleRate;
                float waterThud = Mathf.Sin(bodyPhase) * Mathf.Exp(-t * (isHeavy ? 28f : 40f)) * 0.28f;

                dropPhase += (2f * Mathf.PI * (bubbleHz * Mathf.Lerp(0.88f, 1.38f, frac))) / SampleRate;
                float subtleDrop = Mathf.Sin(dropPhase) * Mathf.Exp(-t * (isHeavy ? 34f : 46f)) * 0.14f;

                float heavySurge = 0f;
                if (isHeavy)
                {
                    bassPhase += (2f * Mathf.PI * Mathf.Lerp(152f, 78f, frac)) / SampleRate;
                    heavySurge = Mathf.Sin(bassPhase) * Mathf.Exp(-t * 19f) * 0.42f;
                }

                data[i] = Mathf.Clamp((impactSnap + splashSpray + secondarySpray + waterThud + subtleDrop + heavySurge) * amp, -0.95f, 0.95f);
            }

            return BuildClip(name, data);
        }

        private AudioClip CreateCampChatChime(string name, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            var rng = new System.Random(5101);
            float lp = 0f;
            int split = count / 3;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.14f * (white - lp);
                float rustle = lp * Mathf.Exp(-t * 65f) * 0.24f;
                float freq = i < split ? 587.33f : 880.00f;
                float noteT = i < split ? t : (i - split) / (float)SampleRate;
                float env = Mathf.Exp(-noteT * 14f) * Mathf.Clamp01(noteT * 140f);
                float bell = (Mathf.Sin(2f * Mathf.PI * freq * noteT) * 0.78f
                    + Mathf.Sin(4f * Mathf.PI * freq * noteT) * 0.22f) * env;
                data[i] = Mathf.Clamp((rustle + bell) * amp, -0.95f, 0.95f);
            }

            return BuildClip(name, data);
        }

        private AudioClip CreateTideLaunchChime(string name, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            var rng = new System.Random(5102);
            float lp = 0f;
            float[] freqs = { 440.00f, 659.25f, 880.00f };
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float frac = i / (float)count;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += Mathf.Clamp01((2f * Mathf.PI * Mathf.Lerp(320f, 1100f, frac)) / SampleRate) * (white - lp);
                float shimmer = lp * Mathf.Sin(frac * Mathf.PI) * 0.26f;
                float chord = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    float localT = t - n * 0.055f;
                    if (localT <= 0f) continue;
                    float env = Mathf.Exp(-localT * 8.5f) * Mathf.Clamp01(localT * 130f);
                    chord += (Mathf.Sin(2f * Mathf.PI * freqs[n] * localT) * 0.72f
                        + Mathf.Sin(4f * Mathf.PI * freqs[n] * localT) * 0.28f) * env * 0.42f;
                }

                data[i] = Mathf.Clamp((shimmer + chord) * amp, -0.95f, 0.95f);
            }

            return BuildClip(name, data);
        }

        private AudioClip CreateModSelectChime(string name, float duration, float amp)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[count];
            float[] freqs = { 523.25f, 659.25f, 783.99f, 1046.50f };
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float sum = 0f;
                for (int n = 0; n < freqs.Length; n++)
                {
                    float localT = t - n * 0.048f;
                    if (localT <= 0f) continue;
                    float env = Mathf.Exp(-localT * 11f) * Mathf.Clamp01(localT * 150f);
                    sum += (Mathf.Sin(2f * Mathf.PI * freqs[n] * localT) * 0.75f
                        + Mathf.Sin(4f * Mathf.PI * freqs[n] * localT) * 0.25f) * env * 0.36f;
                }

                data[i] = Mathf.Clamp(sum * amp, -0.95f, 0.95f);
            }

            return BuildClip(name, data);
        }

        private AudioClip BuildClip(string name, float[] samples)
        {
            _generatedClips.Add(new GeneratedClipEntry(name, samples));
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static void WriteMonoPcm16Wav(string filePath, float[] samples, int sampleRate)
        {
            int dataBytes = samples.Length * 2;
            using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
            using var bw = new BinaryWriter(fs, Encoding.ASCII);
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataBytes);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(sampleRate);
            bw.Write(sampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataBytes);
            for (int i = 0; i < samples.Length; i++)
            {
                short pcm = (short)Mathf.RoundToInt(Mathf.Clamp(samples[i], -1f, 1f) * 32767f);
                bw.Write(pcm);
            }
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip != null) Destroy(clip);
            clip = null;
        }
    }
}
