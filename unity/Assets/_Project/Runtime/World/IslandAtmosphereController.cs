using UnityEngine;
using UnityEngine.Rendering;

namespace ContextIsles.Runtime.World
{
    public enum PhotoMoodPreview
    {
        Default = 0,
        SunnyAfternoon = 1,
        Sunset = 2,
        AuroraNight = 3
    }

    /// <summary>
    /// Smoothly blends skybox gradient, aurora intensity, twinkling stars, directional sun/moon lighting,
    /// ambient trilight, and exponential horizon fog between sunny CampCasual and electric ComputeTide,
    /// plus instant photographic mood previews (SunnyAfternoon / Sunset / AuroraNight).
    /// </summary>
    public sealed class IslandAtmosphereController : MonoBehaviour
    {
        private static readonly int ZenithId = Shader.PropertyToID("_ZenithColor");
        private static readonly int HorizonId = Shader.PropertyToID("_HorizonColor");
        private static readonly int GroundId = Shader.PropertyToID("_GroundColor");
        private static readonly int SunColorId = Shader.PropertyToID("_SunColor");
        private static readonly int SunDirId = Shader.PropertyToID("_SunDirection");
        private static readonly int CloudColorId = Shader.PropertyToID("_CloudColor");
        private static readonly int CloudOpacityId = Shader.PropertyToID("_CloudOpacity");
        private static readonly int AuroraIntensityId = Shader.PropertyToID("_AuroraIntensity");
        private static readonly int StarIntensityId = Shader.PropertyToID("_StarIntensity");

        [SerializeField] private Material _skyboxTemplate;
        [SerializeField] private Light _sunLight;
        [SerializeField] private Camera _mainCamera;

        private Material _runtimeSkybox;
        private float _tideBlend;
        private float _targetTideBlend;
        private PhotoMoodPreview _moodPreview = PhotoMoodPreview.Default;
        private bool _initialized;

        public PhotoMoodPreview ActiveMoodPreview => _moodPreview;

#if UNITY_EDITOR
        public void ConfigureForEditor(Material skyboxTemplate, Light sunLight, Camera mainCamera)
        {
            _skyboxTemplate = skyboxTemplate;
            _sunLight = sunLight;
            _mainCamera = mainCamera;
        }
#endif

        private void Awake()
        {
            if (_skyboxTemplate != null)
            {
                _runtimeSkybox = new Material(_skyboxTemplate);
                RenderSettings.skybox = _runtimeSkybox;
            }

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            ApplyBlend(0f);
            _initialized = true;
        }

        private void OnDestroy()
        {
            if (_runtimeSkybox != null)
            {
                if (RenderSettings.skybox == _runtimeSkybox) RenderSettings.skybox = _skyboxTemplate;
                Destroy(_runtimeSkybox);
            }
        }

        public void SetTideMode(bool isTide, bool instant = false)
        {
            if (isTide) _moodPreview = PhotoMoodPreview.Default;
            _targetTideBlend = isTide ? 1f : 0f;
            if (instant || !_initialized)
            {
                _tideBlend = _targetTideBlend;
                ApplyCurrentMood();
            }
        }

        public void SetPhotoMoodPreview(PhotoMoodPreview mood, bool instant = true)
        {
            _moodPreview = mood;
            if (instant || !_initialized) ApplyCurrentMood();
        }

        private void Update()
        {
            if (_moodPreview != PhotoMoodPreview.Default) return;
            if (Mathf.Abs(_tideBlend - _targetTideBlend) > 0.001f)
            {
                _tideBlend = Mathf.MoveTowards(_tideBlend, _targetTideBlend, Time.unscaledDeltaTime * 1.15f);
                ApplyBlend(_tideBlend);
            }
        }

        private void ApplyCurrentMood()
        {
            switch (_moodPreview)
            {
                case PhotoMoodPreview.SunnyAfternoon:
                    ApplyBlend(0f);
                    break;
                case PhotoMoodPreview.Sunset:
                    ApplyMoodPalette(
                        new Color(0.18f, 0.24f, 0.56f, 1f),
                        new Color(1.00f, 0.58f, 0.36f, 1f),
                        new Color(0.46f, 0.34f, 0.44f, 1f),
                        new Color(1.90f, 1.05f, 0.58f, 1f),
                        new Vector3(0.76f, 0.20f, 0.62f).normalized,
                        new Color(1.00f, 0.78f, 0.64f, 1f), 0.84f, 0.14f, 0.25f,
                        new Color(1.00f, 0.72f, 0.44f, 1f), 1.22f, Quaternion.Euler(14f, -58f, 0f),
                        new Color(0.78f, 0.56f, 0.60f, 1f), new Color(0.92f, 0.66f, 0.54f, 1f), new Color(0.36f, 0.26f, 0.32f, 1f),
                        new Color(0.92f, 0.66f, 0.52f, 1f), 0.0048f);
                    break;
                case PhotoMoodPreview.AuroraNight:
                    ApplyMoodPalette(
                        new Color(0.03f, 0.07f, 0.22f, 1f),
                        new Color(0.12f, 0.32f, 0.54f, 1f),
                        new Color(0.05f, 0.12f, 0.26f, 1f),
                        new Color(0.56f, 0.86f, 1.38f, 1f),
                        new Vector3(-0.30f, 0.42f, 0.85f).normalized,
                        new Color(0.28f, 0.44f, 0.68f, 1f), 0.42f, 1.15f, 1.25f,
                        new Color(0.70f, 0.85f, 1.00f, 1f), 0.96f, Quaternion.Euler(32f, 24f, 0f),
                        new Color(0.26f, 0.46f, 0.74f, 1f), new Color(0.28f, 0.40f, 0.58f, 1f), new Color(0.14f, 0.18f, 0.28f, 1f),
                        new Color(0.11f, 0.22f, 0.40f, 1f), 0.0050f);
                    break;
                default:
                    ApplyBlend(_tideBlend);
                    break;
            }
        }

        private void ApplyMoodPalette(
            Color zenith, Color horizon, Color ground, Color sunCol, Vector3 sunDir,
            Color cloudCol, float cloudOpacity, float aurora, float stars,
            Color lightCol, float lightIntensity, Quaternion lightRot,
            Color ambSky, Color ambEq, Color ambGround, Color fogCol, float fogDensity)
        {
            if (_runtimeSkybox != null)
            {
                _runtimeSkybox.SetColor(ZenithId, zenith);
                _runtimeSkybox.SetColor(HorizonId, horizon);
                _runtimeSkybox.SetColor(GroundId, ground);
                _runtimeSkybox.SetColor(SunColorId, sunCol);
                _runtimeSkybox.SetVector(SunDirId, sunDir);
                _runtimeSkybox.SetColor(CloudColorId, cloudCol);
                _runtimeSkybox.SetFloat(CloudOpacityId, cloudOpacity);
                _runtimeSkybox.SetFloat(AuroraIntensityId, aurora);
                _runtimeSkybox.SetFloat(StarIntensityId, stars);
            }

            if (_mainCamera != null)
            {
                _mainCamera.clearFlags = _runtimeSkybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                _mainCamera.backgroundColor = horizon;
            }

            if (_sunLight != null)
            {
                _sunLight.color = lightCol;
                _sunLight.intensity = lightIntensity;
                _sunLight.transform.rotation = lightRot;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = ambSky;
            RenderSettings.ambientEquatorColor = ambEq;
            RenderSettings.ambientGroundColor = ambGround;
            RenderSettings.fogColor = fogCol;
            RenderSettings.fogDensity = fogDensity;
        }

        private void ApplyBlend(float t)
        {
            Color campZenith = new Color(0.11f, 0.39f, 0.86f, 1f);
            Color tideZenith = new Color(0.03f, 0.06f, 0.20f, 1f);
            Color campHorizon = new Color(0.76f, 0.90f, 0.99f, 1f);
            Color tideHorizon = new Color(0.12f, 0.24f, 0.48f, 1f);
            Color campGround = new Color(0.44f, 0.68f, 0.90f, 1f);
            Color tideGround = new Color(0.05f, 0.10f, 0.24f, 1f);

            Color zenith = Color.Lerp(campZenith, tideZenith, t);
            Color horizon = Color.Lerp(campHorizon, tideHorizon, t);
            Color ground = Color.Lerp(campGround, tideGround, t);

            if (_runtimeSkybox != null)
            {
                _runtimeSkybox.SetColor(ZenithId, zenith);
                _runtimeSkybox.SetColor(HorizonId, horizon);
                _runtimeSkybox.SetColor(GroundId, ground);
                _runtimeSkybox.SetColor(SunColorId, Color.Lerp(new Color(1.65f, 1.38f, 1.02f, 1f), new Color(0.50f, 0.82f, 1.35f, 1f), t));
                _runtimeSkybox.SetVector(SunDirId, Vector3.Lerp(new Vector3(0.46f, 0.48f, 0.75f), new Vector3(-0.35f, 0.40f, 0.85f), t).normalized);
                _runtimeSkybox.SetColor(CloudColorId, Color.Lerp(new Color(1.0f, 0.97f, 0.93f, 1f), new Color(0.24f, 0.38f, 0.64f, 1f), t));
                _runtimeSkybox.SetFloat(CloudOpacityId, Mathf.Lerp(0.78f, 0.36f, t));
                _runtimeSkybox.SetFloat(AuroraIntensityId, Mathf.Lerp(0.16f, 1.20f, t));
                _runtimeSkybox.SetFloat(StarIntensityId, Mathf.Lerp(0.0f, 1.15f, t));
            }

            if (_mainCamera != null)
            {
                _mainCamera.clearFlags = _runtimeSkybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                _mainCamera.backgroundColor = horizon;
            }

            if (_sunLight != null)
            {
                _sunLight.color = Color.Lerp(new Color(1.00f, 0.92f, 0.80f, 1f), new Color(0.68f, 0.82f, 1.00f, 1f), t);
                _sunLight.intensity = Mathf.Lerp(1.14f, 0.98f, t);
                _sunLight.transform.rotation = Quaternion.Slerp(Quaternion.Euler(34f, -38f, 0f), Quaternion.Euler(36f, 28f, 0f), t);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.56f, 0.76f, 0.98f, 1f), new Color(0.22f, 0.40f, 0.70f, 1f), t);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.72f, 0.77f, 0.84f, 1f), new Color(0.24f, 0.34f, 0.52f, 1f), t);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.32f, 0.38f, 0.44f, 1f), new Color(0.12f, 0.16f, 0.26f, 1f), t);

            RenderSettings.fogColor = Color.Lerp(new Color(0.72f, 0.86f, 0.97f, 1f), new Color(0.10f, 0.19f, 0.38f, 1f), t);
            RenderSettings.fogDensity = Mathf.Lerp(0.0044f, 0.0058f, t);
        }
    }
}
