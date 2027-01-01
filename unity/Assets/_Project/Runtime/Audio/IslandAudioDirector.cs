using System;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Audio
{
    /// <summary>
    /// M3a zero-dependency procedural BGM & world-event audio director:
    /// - Synthesizes 2 bar-aligned seamless looping BGM tracks (Warm Camp Sky-Island & Energetic Compute Tide)
    /// - Crossfades smoothly between CampCasual and TideActive
    /// - Applies a real-time AudioLowPassFilter ducking to 680 Hz during bullet-time / hitstop slow-mo
    /// - Plays milestone world SFX (Mod Pick, Shard Collect, Bridge Repaired, Victory Fanfare).
    /// Safe no-op in headless batchmode; disposes all generated AudioClips cleanly in OnDestroy.
    /// </summary>
    public sealed class IslandAudioDirector : MonoBehaviour
    {
        private const int SampleRate = 22050;
        private const float DailyBreezeVolume = 0.16f;
        private const float TideBreezeVolume = 0.03f;

        [Header("Optional CC0 / MIT Daily Audio")]
        [SerializeField] private AudioClip _breezeAmbienceClip;
        [SerializeField] private AudioClip _bookOpenClip;
        [SerializeField] private AudioClip _bookCloseClip;
        [SerializeField] private AudioClip[] _bookFlipClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] _clothClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] _grassFootstepClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip[] _stoneFootstepClips = Array.Empty<AudioClip>();
        [SerializeField] private AudioClip _shutterClickA;
        [SerializeField] private AudioClip _shutterClickB;
        [SerializeField] private AudioClip _softUiTickClip;

        private AudioSource _campBgmSource;
        private AudioSource _tideBgmSource;
        private AudioSource _breezeSource;
        private AudioSource _worldSfxSource;
        private readonly AudioSource[] _sfxPool = new AudioSource[4];
        private int _sfxPoolCursor;
        private AudioLowPassFilter _campFilter;
        private AudioLowPassFilter _tideFilter;
        private int _foleyCursor;

        private AudioClip _campBgmClip;
        private AudioClip _tideBgmClip;
        private AudioClip _modPickClip;
        private AudioClip _shardCollectClip;
        private AudioClip _bridgeRepairClip;
        private AudioClip _victoryFanfareClip;
        private bool _ownsCampBgmClip;
        private bool _ownsTideBgmClip;
        private float _campBgmBaseVolume = 0.24f;
        private float _tideBgmBaseVolume = 0.26f;

        private float _tideMix;
        private float _targetTideMix;
        private float _currentCutoff = 22000f;

        public bool IsUsingExternalCampBgm { get; private set; }
        public AudioClip ActiveCampBgmClip => _campBgmClip;
        public bool HasBreezeAmbience => _breezeAmbienceClip != null;

#if UNITY_EDITOR
        public void ConfigureDailyAudioForEditor(
            AudioClip breeze,
            AudioClip bookOpen,
            AudioClip bookClose,
            AudioClip[] bookFlips,
            AudioClip[] cloth,
            AudioClip[] grassSteps,
            AudioClip[] stoneSteps,
            AudioClip shutterA,
            AudioClip shutterB,
            AudioClip softUiTick)
        {
            _breezeAmbienceClip = breeze;
            _bookOpenClip = bookOpen;
            _bookCloseClip = bookClose;
            _bookFlipClips = bookFlips ?? Array.Empty<AudioClip>();
            _clothClips = cloth ?? Array.Empty<AudioClip>();
            _grassFootstepClips = grassSteps ?? Array.Empty<AudioClip>();
            _stoneFootstepClips = stoneSteps ?? Array.Empty<AudioClip>();
            _shutterClickA = shutterA;
            _shutterClickB = shutterB;
            _softUiTickClip = softUiTick;
        }
#endif

        private void Awake()
        {
            if (Application.isBatchMode) return;

            _campBgmSource = CreateBgmSource("BGM_Camp", out _campFilter);
            _tideBgmSource = CreateBgmSource("BGM_Tide", out _tideFilter);
            _worldSfxSource = gameObject.AddComponent<AudioSource>();
            _worldSfxSource.playOnAwake = false;
            _worldSfxSource.spatialBlend = 0f;
            _worldSfxSource.volume = 0.50f;
            for (int i = 0; i < _sfxPool.Length; i++)
            {
                var poolGo = new GameObject($"SFX_Pool_{i}");
                poolGo.transform.SetParent(transform, false);
                AudioSource s = poolGo.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.volume = 0.50f;
                _sfxPool[i] = s;
            }

            IslandAudioOverrideSetSO overrides = IslandAudioOverrideSetSO.TryLoadLocalOverrides();
            if (overrides != null && overrides.CampBgmClip != null)
            {
                _campBgmClip = overrides.CampBgmClip;
                _campBgmBaseVolume = overrides.CampBgmVolume;
                _ownsCampBgmClip = false;
                IsUsingExternalCampBgm = true;
            }
            else
            {
                _campBgmClip = SynthesizeCampLoop();
                _campBgmBaseVolume = 0.24f;
                _ownsCampBgmClip = true;
                IsUsingExternalCampBgm = false;
            }

            if (overrides != null && overrides.TideBgmClip != null)
            {
                _tideBgmClip = overrides.TideBgmClip;
                _tideBgmBaseVolume = overrides.TideBgmVolume;
                _ownsTideBgmClip = false;
            }
            else
            {
                _tideBgmClip = SynthesizeTideLoop();
                _tideBgmBaseVolume = 0.26f;
                _ownsTideBgmClip = true;
            }

            _modPickClip = SynthesizeArpeggio("SFX_ModPick", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.08f, 0.34f);
            _shardCollectClip = SynthesizeArpeggio("SFX_Shard", new[] { 783.99f, 987.77f, 1318.5f }, 0.07f, 0.34f);
            _bridgeRepairClip = SynthesizeArpeggio("SFX_BridgeRepair", new[] { 261.63f, 329.63f, 392.00f, 523.25f, 659.25f, 783.99f }, 0.11f, 0.42f);
            _victoryFanfareClip = SynthesizeArpeggio("SFX_Victory", new[] { 392.00f, 523.25f, 659.25f, 783.99f, 1046.5f }, 0.13f, 0.45f);

            _campBgmSource.clip = _campBgmClip;
            _tideBgmSource.clip = _tideBgmClip;
            _campBgmSource.volume = _campBgmBaseVolume;
            _tideBgmSource.volume = 0f;
            _campBgmSource.Play();
            _tideBgmSource.Play();

            if (_breezeAmbienceClip != null)
            {
                var breezeGo = new GameObject("AMB_ObservatoryBreeze");
                breezeGo.transform.SetParent(transform, false);
                _breezeSource = breezeGo.AddComponent<AudioSource>();
                _breezeSource.clip = _breezeAmbienceClip;
                _breezeSource.loop = true;
                _breezeSource.playOnAwake = false;
                _breezeSource.spatialBlend = 0f;
                _breezeSource.volume = DailyBreezeVolume;
                _breezeSource.Play();
            }
        }

        private void OnDestroy()
        {
            if (_ownsCampBgmClip) DestroyClip(ref _campBgmClip);
            else _campBgmClip = null;
            if (_ownsTideBgmClip) DestroyClip(ref _tideBgmClip);
            else _tideBgmClip = null;
            DestroyClip(ref _modPickClip);
            DestroyClip(ref _shardCollectClip);
            DestroyClip(ref _bridgeRepairClip);
            DestroyClip(ref _victoryFanfareClip);
        }

        public void SetTideMode(bool isTide) => _targetTideMix = isTide ? 1f : 0f;
        public void PlayModPick() => PlayWorld(_modPickClip, 0.85f);
        public void PlayShardCollect() => PlayWorld(_shardCollectClip, 0.85f);
        public void PlayBridgeRepaired() => PlayWorld(_bridgeRepairClip, 0.95f);
        public void PlayVictoryFanfare() => PlayWorld(_victoryFanfareClip, 0.95f);
        public void PlayBookOpen() => PlayVaried(_bookOpenClip, 0.55f, 0.96f, 1.04f);
        public void PlayBookClose() => PlayVaried(_bookCloseClip, 0.58f, 0.95f, 1.03f);
        public void PlayBookFlip() => PlayFromPool(_bookFlipClips, 0.55f, 0.94f, 1.06f);
        public void PlayClothRustle() => PlayFromPool(_clothClips, 0.36f, 0.94f, 1.06f);
        public void PlaySoftUiTick() => PlayVaried(_softUiTickClip, 0.35f, 0.98f, 1.03f);

        public void PlayFootstep(bool onGrass, float volumeScale = 1f)
            => PlayFromPool(onGrass ? _grassFootstepClips : _stoneFootstepClips, 0.24f * Mathf.Clamp01(volumeScale), 0.92f, 1.08f);

        public void PlayShutter()
        {
            if (Application.isBatchMode || _worldSfxSource == null) return;
            if (_shutterClickA != null) _worldSfxSource.PlayOneShot(_shutterClickA, 0.72f);
            if (_shutterClickB != null) _worldSfxSource.PlayOneShot(_shutterClickB, 0.52f);
        }

        private void Update()
        {
            if (Application.isBatchMode || _campBgmSource == null) return;
            float dt = Time.unscaledDeltaTime;

            // Smooth crossfade between Camp and Tide BGM (+ duck breeze ambience in combat).
            _tideMix = Mathf.MoveTowards(_tideMix, _targetTideMix, dt * 0.85f);
            _campBgmSource.volume = (1f - _tideMix) * _campBgmBaseVolume;
            _tideBgmSource.volume = _tideMix * _tideBgmBaseVolume;
            if (_breezeSource != null) _breezeSource.volume = Mathf.Lerp(DailyBreezeVolume, TideBreezeVolume, _tideMix);

            // Bullet-time / hitstop real-time low-pass filter sweep (docs/05 M3/M5).
            float targetCutoff = Time.timeScale < 0.75f ? 680f : 22000f;
            _currentCutoff = Mathf.Lerp(_currentCutoff, targetCutoff, 1f - Mathf.Exp(-14f * dt));
            if (_campFilter != null) _campFilter.cutoffFrequency = _currentCutoff;
            if (_tideFilter != null) _tideFilter.cutoffFrequency = _currentCutoff;
        }

        private AudioSource CreateBgmSource(string childName, out AudioLowPassFilter filter)
        {
            var go = new GameObject(childName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            filter = go.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 22000f;
            filter.lowpassResonanceQ = 1.15f;
            return src;
        }

        private void PlayWorld(AudioClip clip, float scale)
        {
            if (Application.isBatchMode || _worldSfxSource == null || clip == null) return;
            _worldSfxSource.PlayOneShot(clip, scale);
        }

        private void PlayFromPool(AudioClip[] pool, float scale, float minPitch, float maxPitch)
        {
            if (pool == null || pool.Length == 0) return;
            _foleyCursor = (_foleyCursor + 1) % pool.Length;
            PlayVaried(pool[_foleyCursor], scale, minPitch, maxPitch);
        }

        private void PlayVaried(AudioClip clip, float scale, float minPitch, float maxPitch)
        {
            if (Application.isBatchMode || clip == null) return;
            AudioSource src = _sfxPool[_sfxPoolCursor];
            _sfxPoolCursor = (_sfxPoolCursor + 1) % _sfxPool.Length;
            if (src == null) src = _worldSfxSource;
            if (src == null) return;
            src.pitch = UnityEngine.Random.Range(minPitch, maxPitch);
            src.PlayOneShot(clip, scale);
        }

        /// <summary>16-second warm pentatonic sky-island acoustic celesta + soft pad loop (Cmaj9 -> Am9 -> Fmaj7 -> G6).</summary>
        private static AudioClip SynthesizeCampLoop()
        {
            const float duration = 16.0f;
            int total = (int)(SampleRate * duration);
            float[] data = new float[total];
            float[][] chords =
            {
                new[] { 130.81f, 261.63f, 329.63f, 392.00f, 493.88f }, // Cmaj7
                new[] { 110.00f, 220.00f, 261.63f, 329.63f, 392.00f }, // Am7
                new[] { 174.61f, 220.00f, 261.63f, 329.63f, 392.00f }, // Fmaj9
                new[] { 196.00f, 246.94f, 293.66f, 329.63f, 392.00f }  // G6
            };
            float[] melody = { 523.25f, 659.25f, 783.99f, 659.25f, 587.33f, 523.25f, 659.25f, 440.00f,
                               523.25f, 659.25f, 783.99f, 880.00f, 783.99f, 659.25f, 587.33f, 523.25f };

            for (int i = 0; i < total; i++)
            {
                float t = i / (float)SampleRate;
                int bar = Mathf.Clamp((int)(t / 4.0f), 0, 3);
                float barFrac = (t % 4.0f) / 4.0f;
                float padEnv = Mathf.Sin(barFrac * Mathf.PI) * 0.45f + 0.55f;

                float pad = 0f;
                float[] ch = chords[bar];
                for (int c = 0; c < ch.Length; c++)
                {
                    pad += Mathf.Sin(2f * Mathf.PI * ch[c] * t) * (c == 0 ? 0.16f : 0.08f);
                }

                // Gentle celesta pluck on 1.0s beats.
                int step = Mathf.Clamp((int)t, 0, melody.Length - 1);
                float localT = t - step;
                float bellEnv = Mathf.Exp(-localT * 3.8f) * Mathf.Clamp01(localT * 90f);
                float freq = melody[step];
                float bell = (Mathf.Sin(2f * Mathf.PI * freq * localT) * 0.7f
                    + Mathf.Sin(4f * Mathf.PI * freq * localT) * 0.22f
                    + Mathf.Sin(6f * Mathf.PI * freq * localT) * 0.08f) * bellEnv * 0.26f;

                data[i] = Mathf.Clamp((pad * padEnv + bell) * 0.85f, -0.95f, 0.95f);
            }

            return BuildClip("BGM_CampLoop", data);
        }

        /// <summary>8-second energetic 120-BPM Compute Tide pulse + D-minor cyber-synth arpeggio loop.</summary>
        private static AudioClip SynthesizeTideLoop()
        {
            const float duration = 8.0f;
            int total = (int)(SampleRate * duration);
            float[] data = new float[total];
            float[] bassRoots = { 73.42f, 58.27f, 65.41f, 55.00f }; // D2, Bb1, C2, A1
            float[][] arps =
            {
                new[] { 293.66f, 349.23f, 440.00f, 587.33f },
                new[] { 233.08f, 293.66f, 349.23f, 466.16f },
                new[] { 261.63f, 329.63f, 392.00f, 523.25f },
                new[] { 220.00f, 277.18f, 329.63f, 440.00f }
            };

            uint rng = 2463534242u;
            for (int i = 0; i < total; i++)
            {
                float t = i / (float)SampleRate;
                int bar = Mathf.Clamp((int)(t / 2.0f), 0, 3);
                float beatT = t % 0.5f; // 120 BPM quarter note
                float eighthT = t % 0.25f;
                int arpIdx = ((int)(t / 0.25f)) % 4;

                // Driving warm bass pulse on eighth notes.
                float bassFreq = bassRoots[bar];
                float bassEnv = Mathf.Exp(-eighthT * 6.5f);
                float bass = (Mathf.Sin(2f * Mathf.PI * bassFreq * t) * 0.7f
                    + Mathf.Sin(4f * Mathf.PI * bassFreq * t) * 0.3f) * bassEnv * 0.36f;

                // Bright synth arpeggio.
                float arpFreq = arps[bar][arpIdx];
                float arpEnv = Mathf.Exp(-eighthT * 11f) * Mathf.Clamp01(eighthT * 120f);
                float arp = (Mathf.Sin(2f * Mathf.PI * arpFreq * t) * 0.65f
                    + Mathf.Sin(6f * Mathf.PI * arpFreq * t) * 0.20f) * arpEnv * 0.24f;

                // Punchy kick on every beat + crisp hi-hat on offbeats.
                float kickEnv = Mathf.Exp(-beatT * 26f);
                float kickFreq = 52f + 95f * Mathf.Exp(-beatT * 38f);
                float kick = Mathf.Sin(2f * Mathf.PI * kickFreq * beatT) * kickEnv * 0.30f;

                rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                float white = ((rng & 0xFFFF) / 32768f) - 1f;
                float hatT = (t + 0.25f) % 0.5f;
                float hat = white * Mathf.Exp(-hatT * 48f) * 0.08f;

                data[i] = Mathf.Clamp((bass + arp + kick + hat) * 0.90f, -0.95f, 0.95f);
            }

            return BuildClip("BGM_TideLoop", data);
        }

        private static AudioClip SynthesizeArpeggio(string name, float[] freqs, float stepSec, float amp)
        {
            float totalDur = freqs.Length * stepSec + 0.35f;
            int total = Mathf.Max(128, Mathf.RoundToInt(SampleRate * totalDur));
            float[] data = new float[total];
            for (int n = 0; n < freqs.Length; n++)
            {
                int startSample = Mathf.RoundToInt(n * stepSec * SampleRate);
                float freq = freqs[n];
                for (int i = startSample; i < total; i++)
                {
                    float localT = (i - startSample) / (float)SampleRate;
                    if (localT > 0.45f) break;
                    float env = Mathf.Exp(-localT * 9.5f) * Mathf.Clamp01(localT * 120f);
                    data[i] += (Mathf.Sin(2f * Mathf.PI * freq * localT) * 0.72f
                        + Mathf.Sin(4f * Mathf.PI * freq * localT) * 0.28f) * env * amp;
                }
            }

            for (int i = 0; i < total; i++) data[i] = Mathf.Clamp(data[i], -0.95f, 0.95f);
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
