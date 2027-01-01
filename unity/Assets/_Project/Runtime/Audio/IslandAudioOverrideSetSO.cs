using UnityEngine;

namespace ContextIsles.Runtime.Audio
{
    /// <summary>
    /// Local-only ScriptableObject registry for external BGM overrides stored under .gitignore-isolated
    /// Assets/AssetsRestricted/FreeLicensed/Audio/. Public builds leave this absent and fall back cleanly
    /// to procedural synthesized loops with zero missing references.
    /// </summary>
    public sealed class IslandAudioOverrideSetSO : ScriptableObject
    {
        public const string LocalOverridesAssetPath = "Assets/AssetsRestricted/FreeLicensed/Audio/LocalAudioOverrides.asset";
        public const string RuntimeLocalBuildOverridesResourceName = "ContextIslesLocalAudioOverrides";

        [SerializeField] private AudioClip _campBgmClip;
        [SerializeField, Range(0f, 1f)] private float _campBgmVolume = 0.30f;
        [SerializeField] private AudioClip _tideBgmClip;
        [SerializeField, Range(0f, 1f)] private float _tideBgmVolume = 0.26f;

        public AudioClip CampBgmClip => _campBgmClip;
        public float CampBgmVolume => Mathf.Clamp01(_campBgmVolume);
        public AudioClip TideBgmClip => _tideBgmClip;
        public float TideBgmVolume => Mathf.Clamp01(_tideBgmVolume);

        public void ConfigureRuntime(
            AudioClip campBgm,
            float campVolume = 0.30f,
            AudioClip tideBgm = null,
            float tideVolume = 0.26f)
        {
            _campBgmClip = campBgm;
            _campBgmVolume = Mathf.Clamp01(campVolume);
            _tideBgmClip = tideBgm;
            _tideBgmVolume = Mathf.Clamp01(tideVolume);
        }

        public static IslandAudioOverrideSetSO TryLoadLocalOverrides(bool allowLocalProbe = true)
        {
            if (!allowLocalProbe) return null;

            IslandAudioOverrideSetSO resourceOverride = Resources.Load<IslandAudioOverrideSetSO>(RuntimeLocalBuildOverridesResourceName);
            if (resourceOverride != null) return resourceOverride;

#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<IslandAudioOverrideSetSO>(LocalOverridesAssetPath);
#else
            return null;
#endif
        }
    }
}
