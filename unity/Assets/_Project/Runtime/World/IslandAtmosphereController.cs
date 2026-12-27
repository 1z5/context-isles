using UnityEngine;
using UnityEngine.Rendering;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// Smoothly blends skybox gradient, aurora intensity, twinkling stars, directional sun/moon lighting,
    /// ambient trilight, and exponential horizon fog between sunny CampCasual and electric ComputeTide.
    /// Also provides a lightweight floating/spinning accent component for world landmarks.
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
        private bool _initialized;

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
            _targetTideBlend = isTide ? 1f : 0f;
            if (instant || !_initialized)
            {
                _tideBlend = _targetTideBlend;
                ApplyBlend(_tideBlend);
            }
        }

        private void Update()
        {
            if (Mathf.Abs(_tideBlend - _targetTideBlend) > 0.001f)
            {
                _tideBlend = Mathf.MoveTowards(_tideBlend, _targetTideBlend, Time.unscaledDeltaTime * 1.15f);
                ApplyBlend(_tideBlend);
            }
        }

        private void ApplyBlend(float t)
        {
            Color campZenith = new Color(0.15f, 0.45f, 0.90f, 1f);
            Color tideZenith = new Color(0.04f, 0.07f, 0.22f, 1f);
            Color campHorizon = new Color(0.72f, 0.90f, 1.00f, 1f);
            Color tideHorizon = new Color(0.14f, 0.26f, 0.50f, 1f);
            Color campGround = new Color(0.46f, 0.70f, 0.92f, 1f);
            Color tideGround = new Color(0.06f, 0.11f, 0.25f, 1f);

            Color zenith = Color.Lerp(campZenith, tideZenith, t);
            Color horizon = Color.Lerp(campHorizon, tideHorizon, t);
            Color ground = Color.Lerp(campGround, tideGround, t);

            if (_runtimeSkybox != null)
            {
                _runtimeSkybox.SetColor(ZenithId, zenith);
                _runtimeSkybox.SetColor(HorizonId, horizon);
                _runtimeSkybox.SetColor(GroundId, ground);
                _runtimeSkybox.SetColor(SunColorId, Color.Lerp(new Color(1.75f, 1.52f, 1.15f, 1f), new Color(0.55f, 0.85f, 1.35f, 1f), t));
                _runtimeSkybox.SetVector(SunDirId, Vector3.Lerp(new Vector3(0.42f, 0.56f, 0.71f), new Vector3(-0.35f, 0.42f, 0.84f), t).normalized);
                _runtimeSkybox.SetColor(CloudColorId, Color.Lerp(new Color(1.0f, 0.99f, 0.97f, 1f), new Color(0.28f, 0.42f, 0.68f, 1f), t));
                _runtimeSkybox.SetFloat(CloudOpacityId, Mathf.Lerp(0.68f, 0.34f, t));
                _runtimeSkybox.SetFloat(AuroraIntensityId, Mathf.Lerp(0.14f, 1.15f, t));
                _runtimeSkybox.SetFloat(StarIntensityId, Mathf.Lerp(0.0f, 1.10f, t));
            }

            if (_mainCamera != null)
            {
                _mainCamera.clearFlags = _runtimeSkybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                _mainCamera.backgroundColor = horizon;
            }

            if (_sunLight != null)
            {
                _sunLight.color = Color.Lerp(new Color(1.00f, 0.95f, 0.86f, 1f), new Color(0.70f, 0.84f, 1.00f, 1f), t);
                _sunLight.intensity = Mathf.Lerp(1.32f, 1.05f, t);
                _sunLight.transform.rotation = Quaternion.Slerp(Quaternion.Euler(44f, -34f, 0f), Quaternion.Euler(38f, 28f, 0f), t);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(new Color(0.60f, 0.80f, 1.00f, 1f), new Color(0.24f, 0.42f, 0.72f, 1f), t);
            RenderSettings.ambientEquatorColor = Color.Lerp(new Color(0.76f, 0.82f, 0.88f, 1f), new Color(0.26f, 0.36f, 0.54f, 1f), t);
            RenderSettings.ambientGroundColor = Color.Lerp(new Color(0.36f, 0.44f, 0.48f, 1f), new Color(0.14f, 0.18f, 0.28f, 1f), t);

            RenderSettings.fogColor = Color.Lerp(new Color(0.68f, 0.86f, 0.98f, 1f), new Color(0.11f, 0.20f, 0.40f, 1f), t);
            RenderSettings.fogDensity = Mathf.Lerp(0.0028f, 0.0046f, t);
        }
    }
}
