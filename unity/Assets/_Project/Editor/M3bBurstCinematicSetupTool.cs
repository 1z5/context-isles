using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Cinematics;
using ContextIsles.Runtime.Core;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace ContextIsles.Editor
{
    /// <summary>
    /// M3b Editor builder for public-safe Timeline assets (`DeepSeek_BurstQ.playable`, `Claude_BurstQ.playable`)
    /// and Cinemachine 3 (`CinemachineBrain` + `CinemachineCamera`) scene wiring shared by MainIsland & CombatSandbox.
    /// </summary>
    public static class M3bBurstCinematicSetupTool
    {
        public const string TimelinesDir = "Assets/_Project/Timelines";
        public const string DeepSeekTimelinePath = TimelinesDir + "/DeepSeek_BurstQ.playable";
        public const string ClaudeTimelinePath = TimelinesDir + "/Claude_BurstQ.playable";

        public static BurstCinematicDirector AttachToScene(
            GameObject systemsRoot,
            Camera mainCamera,
            SimpleOrbitCameraRig orbitRig,
            TimeScaleManager timeScale)
        {
            TimelineAsset deepSeekTl = EnsureBurstTimeline(DeepSeekTimelinePath, "DeepSeek_BurstQ", BurstCinematicDirector.DefaultBurstDurationSeconds);
            TimelineAsset claudeTl = EnsureBurstTimeline(ClaudeTimelinePath, "Claude_BurstQ", BurstCinematicDirector.DefaultBurstDurationSeconds);

            CinemachineBrain brain = mainCamera.GetComponent<CinemachineBrain>();
            if (brain == null) brain = mainCamera.gameObject.AddComponent<CinemachineBrain>();
            brain.IgnoreTimeScale = true;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, 0.14f);
            brain.enabled = false;

            var camHost = new GameObject("CM_BurstCinematicCamera");
            camHost.transform.SetParent(systemsRoot.transform, false);
            CinemachineCamera burstCam = camHost.AddComponent<CinemachineCamera>();
            burstCam.Priority = new PrioritySettings { Enabled = true, Value = 0 };
            LensSettings lens = burstCam.Lens;
            lens.FieldOfView = 36f;
            lens.NearClipPlane = 0.1f;
            lens.FarClipPlane = 360f;
            burstCam.Lens = lens;

            PlayableDirector playableDirector = systemsRoot.GetComponent<PlayableDirector>();
            if (playableDirector == null) playableDirector = systemsRoot.AddComponent<PlayableDirector>();
            playableDirector.playOnAwake = false;
            playableDirector.timeUpdateMode = DirectorUpdateMode.UnscaledGameTime;

            BurstCinematicDirector director = systemsRoot.GetComponent<BurstCinematicDirector>();
            if (director == null) director = systemsRoot.AddComponent<BurstCinematicDirector>();
            StylizedVisualLibrarySO visLib = M39StylizedAssetBinder.EnsureVisualLibrary();
            director.ConfigureForEditor(playableDirector, deepSeekTl, claudeTl, brain, burstCam, orbitRig, timeScale, visLib);
            return director;
        }

        private static TimelineAsset EnsureBurstTimeline(string assetPath, string trackLabel, float durationSeconds)
        {
            EnsureFolder(TimelinesDir);
            TimelineAsset asset = AssetDatabase.LoadAssetAtPath<TimelineAsset>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }

            asset.fixedDuration = durationSeconds;
            asset.durationMode = TimelineAsset.DurationMode.FixedLength;

            if (asset.outputTrackCount == 0)
            {
                ActivationTrack act = asset.CreateTrack<ActivationTrack>(null, trackLabel + "_CinematicWindow");
                TimelineClip clip = act.CreateDefaultClip();
                clip.start = 0d;
                clip.duration = durationSeconds;
                clip.displayName = trackLabel;
            }

            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
