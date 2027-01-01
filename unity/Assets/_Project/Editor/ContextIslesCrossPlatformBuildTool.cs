using System;
using System.IO;
using System.Reflection;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Cross-platform build pipelines for macOS Universal (x86_64 + arm64), Windows x64 (Mono),
    /// and WebGL (browser), plus WebGL texture/audio import overrides to keep web builds nimble.
    /// Always restores the Editor active build target back to macOS Standalone and cleans temp Resources.
    /// </summary>
    public static class ContextIslesCrossPlatformBuildTool
    {
        private const string LocalPortraitsDir = "Assets/AssetsRestricted/CommunityNC/Portraits";
        private const string LocalAudioDir = "Assets/AssetsRestricted/FreeLicensed/Audio";
        private const string BreezeAudioPath = "Assets/AssetsFree/Audio/Ambient/amb_observatory_breeze.wav";
        private const string WebGLTemplateId = "PROJECT:ContextIsles";

        public static void ConfigureMacOSUniversalArchitecture()
        {
            ConfigureEditorPlatformArchitecture("UnityEditor.OSXStandalone.UserBuildSettings", "x64ARM64", RuntimePlatform.OSXEditor, "macOS Universal");
        }

        public static void ConfigureWindowsX64Architecture()
        {
            ConfigureEditorPlatformArchitecture("UnityEditor.WindowsStandalone.UserBuildSettings", "x64", RuntimePlatform.OSXEditor, "Windows x64");
        }

        private static void ConfigureEditorPlatformArchitecture(string typeFullName, string enumValueName, RuntimePlatform requiredHost, string label)
        {
            Type userBuildSettingsType = FindLoadedType(typeFullName);
            if (userBuildSettingsType != null)
            {
                PropertyInfo archProp = userBuildSettingsType.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static);
                if (archProp != null && archProp.CanWrite)
                {
                    object val = Enum.Parse(archProp.PropertyType, enumValueName, ignoreCase: false);
                    archProp.SetValue(null, val);
                    Debug.Log($"[ContextIsles Build] Configured {label} architecture: {val} ({archProp.PropertyType.FullName})");
                    return;
                }

                FieldInfo archField = userBuildSettingsType.GetField("architecture", BindingFlags.Public | BindingFlags.Static);
                if (archField != null)
                {
                    object val = Enum.Parse(archField.FieldType, enumValueName, ignoreCase: false);
                    archField.SetValue(null, val);
                    Debug.Log($"[ContextIsles Build] Configured {label} architecture: {val} ({archField.FieldType.FullName})");
                    return;
                }
            }

            if (Application.platform == requiredHost)
            {
                throw new InvalidOperationException($"Failed to configure {typeFullName}.architecture = {enumValueName} ({label}).");
            }
        }

        [MenuItem("ContextIsles/Build/Configure WebGL Asset Overrides")]
        public static void ConfigureWebGLAssetOverrides()
        {
            int portraitUpdated = 0;
            if (Directory.Exists(LocalPortraitsDir))
            {
                string[] pngFiles = Directory.GetFiles(LocalPortraitsDir, "*.png", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < pngFiles.Length; i++)
                {
                    string assetPath = pngFiles[i].Replace('\\', '/');
                    TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                    if (importer == null) continue;

                    TextureImporterPlatformSettings webgl = importer.GetPlatformTextureSettings("WebGL");
                    webgl.name = "WebGL";
                    webgl.overridden = true;
                    webgl.maxTextureSize = 1024;
                    webgl.textureCompression = TextureImporterCompression.Compressed;
                    webgl.crunchedCompression = true;
                    webgl.compressionQuality = 80;
                    importer.SetPlatformTextureSettings(webgl);
                    importer.SaveAndReimport();
                    portraitUpdated++;
                }
            }

            int audioUpdated = 0;
            if (Directory.Exists(LocalAudioDir))
            {
                string[] wavFiles = Directory.GetFiles(LocalAudioDir, "*.wav", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < wavFiles.Length; i++)
                {
                    if (ApplyWebGLAudioOverride(wavFiles[i].Replace('\\', '/'))) audioUpdated++;
                }
            }

            if (File.Exists(BreezeAudioPath) && ApplyWebGLAudioOverride(BreezeAudioPath))
            {
                audioUpdated++;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[ContextIsles Build] Configured WebGL overrides: portraits={portraitUpdated}, audio={audioUpdated}");
        }

        [MenuItem("ContextIsles/Build/Public MainIsland Windows x64 (Zero Restricted)")]
        public static void BuildPublicMainIslandWindows64()
        {
            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/PublicMainIsland_Win64/ContextIslesPublicDemo.exe"));
            BuildPublicForTarget(outputPath, BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64, "PublicMainIsland_Win64");
        }

        [MenuItem("ContextIsles/Build/LocalDev MainIsland Windows x64 (With Local Models)")]
        public static void BuildLocalDevMainIslandWindows64()
        {
            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/LocalDevMainIsland_Win64/ContextIslesMainIslandDemo.exe"));
            BuildLocalMainIslandForTarget(outputPath, BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64, "LocalDevMainIsland_Win64");
        }

        [MenuItem("ContextIsles/Build/Public MainIsland WebGL (Zero Restricted)")]
        public static void BuildPublicMainIslandWebGL()
        {
            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/PublicMainIsland_WebGL"));
            BuildPublicForTarget(outputPath, BuildTargetGroup.WebGL, BuildTarget.WebGL, "PublicMainIsland_WebGL");
        }

        [MenuItem("ContextIsles/Build/LocalDev MainIsland WebGL (With Local Models)")]
        public static void BuildLocalDevMainIslandWebGL()
        {
            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/LocalDevMainIsland_WebGL"));
            BuildLocalMainIslandForTarget(outputPath, BuildTargetGroup.WebGL, BuildTarget.WebGL, "LocalDevMainIsland_WebGL");
        }

        private static void BuildPublicForTarget(string outputPath, BuildTargetGroup targetGroup, BuildTarget target, string label)
        {
            ContextIslesBuildTool.CleanupTempLocalResources();
            EditorSceneManager.OpenScene(M2MainIslandSetupTool.MainIslandScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(target == BuildTarget.WebGL ? outputPath : Path.GetDirectoryName(outputPath));

            BuildReport report = BuildForTarget(outputPath, targetGroup, target, stageLocal: false, label: label);
            ContextIslesBuildTool.EnsureBuildSucceeded(report, label);
            ContextIslesBuildTool.LogBuildReportWarnings(report, label);
            ContextIslesBuildTool.VerifyPublicBuildIsolation(report, label);
        }

        private static void BuildLocalMainIslandForTarget(string outputPath, BuildTargetGroup targetGroup, BuildTarget target, string label)
        {
            if (!LocalVrmIntegrityGuard.EnsureLocalVrmHealthy(allowAutoReimport: true))
            {
                throw new InvalidOperationException($"Local VRM integrity check failed before {label} build.");
            }

            if (!File.Exists(CharacterAvatarSpawner.LocalOverridesAssetPath))
            {
                throw new InvalidOperationException($"Missing local override registry at '{CharacterAvatarSpawner.LocalOverridesAssetPath}'.");
            }

            EditorSceneManager.OpenScene(M2MainIslandSetupTool.MainIslandScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(target == BuildTarget.WebGL ? outputPath : Path.GetDirectoryName(outputPath));

            bool expectsPortraits = File.Exists(DefaultCharacterPortraitProvider.LocalOverridesAssetPath);
            bool expectsAudio = File.Exists(IslandAudioOverrideSetSO.LocalOverridesAssetPath);

            BuildReport report = BuildForTarget(outputPath, targetGroup, target, stageLocal: true, label: label);
            ContextIslesBuildTool.EnsureBuildSucceeded(report, label);
            ContextIslesBuildTool.LogBuildReportWarnings(report, label);
            ContextIslesBuildTool.VerifyLocalMainIslandAssets(report, label, expectsPortraits, expectsAudio);
        }

        private static BuildReport BuildForTarget(
            string outputPath,
            BuildTargetGroup targetGroup,
            BuildTarget target,
            bool stageLocal,
            string label)
        {
            BuildTarget prevTarget = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup prevGroup = BuildPipeline.GetBuildTargetGroup(prevTarget);
            if (prevGroup == BuildTargetGroup.Unknown) prevGroup = BuildTargetGroup.Standalone;

            try
            {
                if (target == BuildTarget.StandaloneWindows64)
                {
                    PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
                    ConfigureWindowsX64Architecture();
                }
                else if (target == BuildTarget.WebGL)
                {
                    ConfigureWebGLPlayerSettings();
                }

                if (EditorUserBuildSettings.activeBuildTarget != target)
                {
                    Debug.Log($"[ContextIsles Build] Switching active build target: {prevTarget} -> {target} ({label})");
                    if (!EditorUserBuildSettings.SwitchActiveBuildTarget(targetGroup, target))
                    {
                        throw new InvalidOperationException($"Failed to switch active build target to {target} for {label}.");
                    }
                }

                if (stageLocal) ContextIslesBuildTool.StageTempLocalResources();
                else ContextIslesBuildTool.CleanupTempLocalResources();

                var options = new BuildPlayerOptions
                {
                    scenes = ContextIslesBuildTool.BuildSceneList(firstScenePath: M2MainIslandSetupTool.MainIslandScenePath),
                    locationPathName = outputPath,
                    targetGroup = targetGroup,
                    target = target,
                    options = BuildOptions.None
                };

                return BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                ContextIslesBuildTool.CleanupTempLocalResources();
                BuildTarget restoreTarget = prevTarget != BuildTarget.NoTarget ? prevTarget : BuildTarget.StandaloneOSX;
                BuildTargetGroup restoreGroup = prevTarget != BuildTarget.NoTarget ? prevGroup : BuildTargetGroup.Standalone;
                if (EditorUserBuildSettings.activeBuildTarget != restoreTarget)
                {
                    Debug.Log($"[ContextIsles Build] Restoring active build target: {EditorUserBuildSettings.activeBuildTarget} -> {restoreTarget}");
                    EditorUserBuildSettings.SwitchActiveBuildTarget(restoreGroup, restoreTarget);
                }
            }
        }

        private static void ConfigureWebGLPlayerSettings()
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.initialMemorySize = 64;
            PlayerSettings.WebGL.maximumMemorySize = 2048;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.template = WebGLTemplateId;
        }

        private static bool ApplyWebGLAudioOverride(string assetPath)
        {
            AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null) return false;

            AudioImporterSampleSettings webgl = importer.GetOverrideSampleSettings("WebGL");
            webgl.loadType = AudioClipLoadType.CompressedInMemory;
            webgl.compressionFormat = AudioCompressionFormat.Vorbis;
            webgl.quality = 0.65f;
            importer.SetOverrideSampleSettings("WebGL", webgl);
            importer.SaveAndReimport();
            return true;
        }

        private static Type FindLoadedType(string fullTypeName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type t = assemblies[i].GetType(fullTypeName, throwOnError: false);
                if (t != null) return t;
            }

            return null;
        }
    }
}
