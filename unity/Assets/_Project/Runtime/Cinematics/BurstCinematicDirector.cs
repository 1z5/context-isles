using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Core;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace ContextIsles.Runtime.Cinematics
{
    public interface IBurstCinematicPlayer
    {
        bool IsPlaying { get; }
        void PlayBurst(string characterId, Transform caster, Vector3 targetPosition);
        void CancelImmediate();
    }

    /// <summary>
    /// Decoupled Cinemachine 3 + Unity Timeline Burst Q cinematic director (M3b):
    /// - Drives a snappy 0.95s unscaled anime close-up -> impact pull-back via CinemachineBrain + CinemachineCamera
    /// - Plays per-character TimelineAsset via PlayableDirector (UnscaledGameTime) when assigned
    /// - Respects AGENTS.md time-scale contract (>= 0.05f via TimeScaleManager), restores camera & FOV cleanly on end/cancel
    /// - Renders widescreen letterbox bars & character Ultimate callout banner, plus procedural Ultimate audio swell.
    /// </summary>
    public sealed class BurstCinematicDirector : MonoBehaviour, IBurstCinematicPlayer
    {
        public const float DefaultBurstDurationSeconds = 0.95f;
        private const int ActiveBurstPriority = 100;

        [Header("Scene Wiring")]
        [SerializeField] private PlayableDirector _playableDirector;
        [SerializeField] private TimelineAsset _deepSeekTimeline;
        [SerializeField] private TimelineAsset _claudeTimeline;
        [SerializeField] private CinemachineBrain _cinemachineBrain;
        [SerializeField] private CinemachineCamera _burstCamera;
        [SerializeField] private SimpleOrbitCameraRig _orbitRig;
        [SerializeField] private TimeScaleManager _timeScale;

        private AudioSource _audioSource;
        private AudioClip _deepSeekUltClip;
        private AudioClip _claudeUltClip;
        private Texture2D _blackTex;
        private Font _cjkFont;
        private GUIStyle _titleStyle;
        private GUIStyle _subStyle;

        private bool _isPlaying;
        private string _activeCharId;
        private Transform _caster;
        private Vector3 _targetPos;
        private Vector3 _casterForward;
        private float _elapsed;
        private float _duration = DefaultBurstDurationSeconds;
        private GameObject _activeVfx;

        public bool IsPlaying => _isPlaying;
        public string ActiveCharacterId => _activeCharId;
        public PlayableDirector PlayableDirector => _playableDirector;
        public CinemachineCamera BurstCamera => _burstCamera;
        public TimelineAsset DeepSeekTimeline => _deepSeekTimeline;
        public TimelineAsset ClaudeTimeline => _claudeTimeline;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            PlayableDirector playableDirector,
            TimelineAsset deepSeekTimeline,
            TimelineAsset claudeTimeline,
            CinemachineBrain cinemachineBrain,
            CinemachineCamera burstCamera,
            SimpleOrbitCameraRig orbitRig,
            TimeScaleManager timeScale)
        {
            _playableDirector = playableDirector;
            _deepSeekTimeline = deepSeekTimeline;
            _claudeTimeline = claudeTimeline;
            _cinemachineBrain = cinemachineBrain;
            _burstCamera = burstCamera;
            _orbitRig = orbitRig;
            _timeScale = timeScale;
        }
#endif

        private void Awake()
        {
            _blackTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _blackTex.SetPixel(0, 0, Color.black);
            _blackTex.Apply();
            _cjkFont = Font.CreateDynamicFontFromOSFont(
                new[] { "PingFang SC", "Hiragino Sans GB", "Heiti SC", "STHeiti", "Arial" }, 34);

            if (!Application.isBatchMode)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.playOnAwake = false;
                _audioSource.spatialBlend = 0f;
                _audioSource.volume = 0.62f;
                _deepSeekUltClip = SynthesizeUltChord("SFX_DeepSeekUlt", new[] { 146.83f, 220.00f, 293.66f, 440.00f, 587.33f }, 0.90f);
                _claudeUltClip = SynthesizeUltChord("SFX_ClaudeUlt", new[] { 196.00f, 293.66f, 392.00f, 587.33f, 783.99f }, 0.82f);
            }

            EnsureIdleCameraState();
        }

        private void OnDisable() => CancelImmediate();

        private void OnDestroy()
        {
            CancelImmediate();
            if (_blackTex != null) Destroy(_blackTex);
            if (_cjkFont != null) Destroy(_cjkFont);
            if (_deepSeekUltClip != null) Destroy(_deepSeekUltClip);
            if (_claudeUltClip != null) Destroy(_claudeUltClip);
        }

        public void PlayBurst(string characterId, Transform caster, Vector3 targetPosition)
        {
            if (caster == null) return;
            CancelImmediate();

            bool isClaude = string.Equals(characterId, CharacterIds.Claude, StringComparison.Ordinal);
            _isPlaying = true;
            _activeCharId = characterId;
            _caster = caster;
            _targetPos = targetPosition;
            _elapsed = 0f;

            Vector3 toTarget = targetPosition - caster.position;
            toTarget.y = 0f;
            _casterForward = toTarget.sqrMagnitude > 0.05f ? toTarget.normalized : caster.forward;

            TimelineAsset timeline = isClaude ? _claudeTimeline : _deepSeekTimeline;
            _duration = timeline != null && timeline.duration > 0.25d
                ? Mathf.Clamp((float)timeline.duration, 0.55f, 1.35f)
                : DefaultBurstDurationSeconds;

            if (_playableDirector != null && timeline != null)
            {
                _playableDirector.timeUpdateMode = DirectorUpdateMode.UnscaledGameTime;
                _playableDirector.playableAsset = timeline;
                _playableDirector.time = 0d;
                _playableDirector.Play();
            }

            if (_orbitRig != null) _orbitRig.SetCinematicOverride(true);

            if (_burstCamera != null)
            {
                _burstCamera.Priority = new PrioritySettings { Enabled = true, Value = ActiveBurstPriority };
                UpdateBurstCameraPose(0f);
            }

            if (_cinemachineBrain != null)
            {
                _cinemachineBrain.IgnoreTimeScale = true;
                _cinemachineBrain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.14f);
                _cinemachineBrain.enabled = true;
            }

            if (_timeScale != null) _timeScale.TriggerPerfectDodgeSlowMo(0.18f, _duration * 0.72f);

            _activeVfx = isClaude
                ? BurstCinematicVfx.SpawnRefactorStormUlt(caster.position, targetPosition, _duration)
                : BurstCinematicVfx.SpawnAbyssalWhaleUlt(caster.position, targetPosition, _duration);

            if (!Application.isBatchMode && _audioSource != null)
            {
                AudioClip clip = isClaude ? _claudeUltClip : _deepSeekUltClip;
                if (clip != null) _audioSource.PlayOneShot(clip, 0.92f);
            }
        }

        public void CancelImmediate()
        {
            _isPlaying = false;
            _elapsed = 0f;

            if (_playableDirector != null && _playableDirector.state == PlayState.Playing)
            {
                _playableDirector.Stop();
            }

            if (_activeVfx != null)
            {
                Destroy(_activeVfx);
                _activeVfx = null;
            }

            EnsureIdleCameraState();
            if (_orbitRig != null) _orbitRig.SetCinematicOverride(false);
        }

        private void LateUpdate()
        {
            if (!_isPlaying) return;
            _elapsed += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(_elapsed / _duration);
            UpdateBurstCameraPose(u);

            if (_elapsed >= _duration)
            {
                CompleteBurst();
            }
        }

        private void CompleteBurst()
        {
            _isPlaying = false;
            if (_playableDirector != null && _playableDirector.state == PlayState.Playing)
            {
                _playableDirector.Stop();
            }

            EnsureIdleCameraState();
            if (_orbitRig != null) _orbitRig.SetCinematicOverride(false);
        }

        private void EnsureIdleCameraState()
        {
            if (_burstCamera != null)
            {
                _burstCamera.Priority = new PrioritySettings { Enabled = true, Value = 0 };
            }

            if (_cinemachineBrain != null)
            {
                _cinemachineBrain.enabled = false;
            }
        }

        private void UpdateBurstCameraPose(float u)
        {
            if (_burstCamera == null || _caster == null) return;

            bool isClaude = string.Equals(_activeCharId, CharacterIds.Claude, StringComparison.Ordinal);
            Vector3 right = Vector3.Cross(Vector3.up, _casterForward).normalized;
            Vector3 heroFace = _caster.position + Vector3.up * 1.28f;
            Vector3 impactMid = Vector3.Lerp(_caster.position, _targetPos, 0.52f) + Vector3.up * 1.65f;

            // Phase 1 (0..0.52): tight anime front-3/4 close-up portrait framing hero + rising Ult VFX.
            // Claude melee Q lunges toward target, so offset slightly closer & right-front-3/4 with SphereCast guard
            // to keep Boss/pillars from clipping into the right side of the frame.
            Vector3 closeStart = isClaude
                ? heroFace + right * 1.45f + _casterForward * 1.65f - Vector3.up * 0.04f
                : heroFace + _casterForward * 2.25f - right * 0.85f - Vector3.up * 0.10f;
            Vector3 closeMid = isClaude
                ? heroFace + right * 1.75f + _casterForward * 1.35f + Vector3.up * 0.14f
                : heroFace + _casterForward * 2.45f + right * 0.35f + Vector3.up * 0.14f;
            Vector3 wideEnd = _caster.position - _casterForward * 4.8f + right * (isClaude ? 1.8f : -1.8f) + Vector3.up * 2.65f;

            Vector3 camPos;
            Vector3 lookTarget;
            float fov;
            float dutch;
            if (u < 0.52f)
            {
                float t = Mathf.SmoothStep(0f, 1f, u / 0.52f);
                camPos = Vector3.Lerp(closeStart, closeMid, t);
                lookTarget = Vector3.Lerp(heroFace, heroFace + Vector3.up * 0.22f, t);
                fov = Mathf.Lerp(34f, 40f, t);
                dutch = isClaude ? Mathf.Lerp(5f, 2f, t) : Mathf.Lerp(-4f, -1.5f, t);
            }
            else
            {
                float t = Mathf.SmoothStep(0f, 1f, (u - 0.52f) / 0.48f);
                camPos = Vector3.Lerp(closeMid, wideEnd, t);
                lookTarget = Vector3.Lerp(heroFace + Vector3.up * 0.22f, impactMid, t);
                fov = Mathf.Lerp(40f, 52f, t);
                dutch = Mathf.Lerp(isClaude ? 2f : -1.5f, 0f, t);
            }

            // Anti-occlusion SphereCast: pull camera cleanly in front of Boss/pillars if obstructed.
            Vector3 toCam = camPos - lookTarget;
            float camDist = toCam.magnitude;
            if (camDist > 0.45f)
            {
                Vector3 dir = toCam / camDist;
                RaycastHit[] hits = Physics.SphereCastAll(lookTarget, 0.25f, dir, camDist, ~0, QueryTriggerInteraction.Ignore);
                float nearest = camDist;
                for (int i = 0; i < hits.Length; i++)
                {
                    Transform ht = hits[i].transform;
                    if (ht == null || ht == _caster || ht.IsChildOf(_caster)) continue;
                    if (hits[i].distance > 0.2f && hits[i].distance < nearest) nearest = hits[i].distance;
                }

                if (nearest < camDist) camPos = lookTarget + dir * Mathf.Max(0.75f, nearest - 0.2f);
            }

            _burstCamera.transform.position = camPos;
            Vector3 lookDir = lookTarget - camPos;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                _burstCamera.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
            }

            LensSettings lens = _burstCamera.Lens;
            lens.FieldOfView = fov;
            lens.Dutch = dutch;
            _burstCamera.Lens = lens;
        }

        private void OnGUI()
        {
            if (!_isPlaying || _blackTex == null) return;
            EnsureStyles();

            float u = Mathf.Clamp01(_elapsed / _duration);
            float barAlpha = u < 0.14f ? u / 0.14f : (u > 0.82f ? (1f - u) / 0.18f : 1f);
            float barHeight = 76f * Mathf.Clamp01(barAlpha);

            Matrix4x4 prev = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(Screen.width / 1920f, Screen.height / 1080f, 1f));

            Color prevColor = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.92f * barAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, 1920f, barHeight), _blackTex);
            GUI.DrawTexture(new Rect(0f, 1080f - barHeight, 1920f, barHeight), _blackTex);

            bool isClaude = string.Equals(_activeCharId, CharacterIds.Claude, StringComparison.Ordinal);
            Color accent = isClaude ? new Color(1.0f, 0.76f, 0.24f, barAlpha) : new Color(0.28f, 0.88f, 1.0f, barAlpha);
            string title = isClaude ? "「精确重构 · 因果断斩」" : "「深渊巨鲸 · 算力涌潮」";
            string sub = isClaude ? "CLAUDE · ARCHITECTURE REFACTOR BURST" : "DEEPSEEK · ABYSSAL CONTEXT SURGE";

            GUI.color = new Color(0.05f, 0.08f, 0.14f, 0.78f * barAlpha);
            GUI.DrawTexture(new Rect(56f, 882f, 560f, 92f), _blackTex);
            GUI.color = accent;
            GUI.DrawTexture(new Rect(56f, 882f, 10f, 92f), _blackTex);
            GUI.color = new Color(1f, 1f, 1f, barAlpha);
            GUI.Label(new Rect(82f, 890f, 520f, 44f), title, _titleStyle);
            GUI.color = accent;
            GUI.Label(new Rect(84f, 936f, 520f, 30f), sub, _subStyle);

            GUI.color = prevColor;
            GUI.matrix = prev;
        }

        private void EnsureStyles()
        {
            if (_titleStyle != null) return;
            _titleStyle = new GUIStyle(GUI.skin.label) { font = _cjkFont, fontSize = 32, fontStyle = FontStyle.Bold };
            _titleStyle.normal.textColor = Color.white;
            _subStyle = new GUIStyle(_titleStyle) { fontSize = 17, fontStyle = FontStyle.Normal };
        }

        private static AudioClip SynthesizeUltChord(string name, float[] freqs, float duration)
        {
            const int sr = 22050;
            int n = Mathf.Max(256, Mathf.RoundToInt(sr * duration));
            float[] data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float frac = t / duration;
                float env = Mathf.Clamp01(t * 14f) * Mathf.Exp(-frac * 2.4f);
                float sum = 0f;
                for (int f = 0; f < freqs.Length; f++)
                {
                    float freq = freqs[f] * (1f + 0.015f * Mathf.Sin(t * 6f + f));
                    sum += Mathf.Sin(2f * Mathf.PI * freq * t) * (f == 0 ? 0.34f : 0.16f);
                }

                float boom = Mathf.Sin(2f * Mathf.PI * (90f - 45f * frac) * t) * Mathf.Exp(-t * 6.5f) * 0.42f;
                data[i] = Mathf.Clamp((sum + boom) * env, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
