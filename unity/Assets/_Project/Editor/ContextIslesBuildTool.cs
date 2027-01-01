using System;
using System.IO;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.UI;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ContextIsles.Editor
{
    public static class ContextIslesBuildTool
    {
        private const string TempLocalBuildRoot = "Assets/AssetsRestricted/_TempLocalBuild";
        private const string TempLocalResourcesDir = TempLocalBuildRoot + "/Resources";
        private const string TempLocalOverrideAssetPath = TempLocalResourcesDir + "/" + CharacterAvatarSpawner.RuntimeLocalBuildOverridesResourceName + ".asset";
        private const string TempLocalPortraitOverrideAssetPath = TempLocalResourcesDir + "/" + DefaultCharacterPortraitProvider.RuntimeLocalBuildOverridesResourceName + ".asset";
        private const string TempLocalAudioOverrideAssetPath = TempLocalResourcesDir + "/" + IslandAudioOverrideSetSO.RuntimeLocalBuildOverridesResourceName + ".asset";

        [MenuItem("ContextIsles/Build/Public Standalone macOS (Zero Restricted)")]
        public static void BuildPublicStandalone()
        {
            CleanupTempLocalResources();
            OpenPlaygroundScene();

            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/Public/ContextIslesPublic.app"));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            BuildReport report = BuildStandalone(outputPath);
            EnsureBuildSucceeded(report, "Public");
            LogBuildReportWarnings(report, "Public");
            VerifyPublicBuildIsolation(report, "Public");
        }

        [MenuItem("ContextIsles/Build/Public MainIsland macOS (Zero Restricted Playable Demo)")]
        public static void BuildPublicMainIslandStandalone()
        {
            CleanupTempLocalResources();
            EditorSceneManager.OpenScene(M2MainIslandSetupTool.MainIslandScenePath, OpenSceneMode.Single);

            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/PublicMainIsland/ContextIslesPublicDemo.app"));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            BuildReport report = BuildStandalone(outputPath, firstScenePath: M2MainIslandSetupTool.MainIslandScenePath);
            EnsureBuildSucceeded(report, "PublicMainIsland");
            LogBuildReportWarnings(report, "PublicMainIsland");
            VerifyPublicBuildIsolation(report, "PublicMainIsland");
        }

        [MenuItem("ContextIsles/Build/LocalDev Standalone macOS (With Local Models)")]
        public static void BuildLocalDevStandalone()
        {
            bool vrmOk = LocalVrmIntegrityGuard.EnsureLocalVrmHealthy(allowAutoReimport: true);
            if (!vrmOk)
            {
                throw new InvalidOperationException("Local VRM integrity check failed before LocalDev build.");
            }

            if (!File.Exists(CharacterAvatarSpawner.LocalOverridesAssetPath))
            {
                throw new InvalidOperationException($"Missing local override registry at '{CharacterAvatarSpawner.LocalOverridesAssetPath}'.");
            }

            OpenPlaygroundScene();
            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/LocalDev/ContextIslesLocalDev.app"));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            BuildReport report;
            try
            {
                StageTempLocalResources();
                report = BuildStandalone(outputPath);
            }
            finally
            {
                CleanupTempLocalResources();
            }

            EnsureBuildSucceeded(report, "LocalDev");

            bool expectsDeepSeek = File.Exists(M0SceneSetupTool.LocalDeepSeekVrmPath);
            bool expectsClaude = File.Exists(M0SceneSetupTool.LocalClaudeV3VrmPath)
                || File.Exists(LocalVrmLilToonMigrationTool.LocalClaudeCommunityFbxPath)
                || File.Exists(M0SceneSetupTool.LocalClaudeVrmPath);
            bool expectsController = File.Exists(MixamoLocomotionSetupTool.ControllerPath);
            int deepSeekCount = CountPackedPathsContaining(report, "DeepSeek-chan.vrm");
            int claudeCount = CountPackedPathsContaining(report, "ClaudeV3")
                + CountPackedPathsContaining(report, "ClaudeOfficial")
                + CountPackedPathsContaining(report, "ClaudePlaceholder.vrm");
            int controllerCount = CountPackedPathsContaining(report, "Locomotion_Local.controller");
            Debug.Log($"[ContextIsles Build] LocalDev report: packedAssets={CountTotalPackedAssets(report)}, DeepSeekVrm={deepSeekCount}, ClaudeAssets={claudeCount}, LocomotionController={controllerCount}, Warnings={report.summary.totalWarnings}");

            if (expectsDeepSeek && deepSeekCount == 0)
            {
                throw new InvalidOperationException("LocalDev build did not include DeepSeek-chan.vrm!");
            }

            if (expectsClaude && claudeCount == 0)
            {
                throw new InvalidOperationException("LocalDev build did not include any local Claude character model!");
            }

            if (expectsController && controllerCount == 0)
            {
                throw new InvalidOperationException("LocalDev build did not include Locomotion_Local.controller!");
            }
        }

        [MenuItem("ContextIsles/Build/LocalDev CombatSandbox macOS (Boot Straight Into M1 Arena)")]
        public static void BuildLocalDevCombatStandalone()
        {
            bool vrmOk = LocalVrmIntegrityGuard.EnsureLocalVrmHealthy(allowAutoReimport: true);
            if (!vrmOk)
            {
                throw new InvalidOperationException("Local VRM integrity check failed before LocalDev Combat build.");
            }

            if (!File.Exists(CharacterAvatarSpawner.LocalOverridesAssetPath))
            {
                throw new InvalidOperationException($"Missing local override registry at '{CharacterAvatarSpawner.LocalOverridesAssetPath}'.");
            }

            EditorSceneManager.OpenScene(M1CombatSandboxSetupTool.CombatSandboxScenePath, OpenSceneMode.Single);
            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/LocalDevCombat/ContextIslesCombatDemo.app"));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            BuildReport report;
            try
            {
                StageTempLocalResources();
                report = BuildStandalone(outputPath, combatFirst: true);
            }
            finally
            {
                CleanupTempLocalResources();
            }

            EnsureBuildSucceeded(report, "LocalDevCombat");
            int deepSeekCount = CountPackedPathsContaining(report, "DeepSeek-chan.vrm");
            int claudeCount = CountPackedPathsContaining(report, "ClaudeV3")
                + CountPackedPathsContaining(report, "ClaudeOfficial")
                + CountPackedPathsContaining(report, "ClaudePlaceholder.vrm");
            int controllerCount = CountPackedPathsContaining(report, "Locomotion_Local.controller");
            Debug.Log($"[ContextIsles Build] LocalDevCombat report: packedAssets={CountTotalPackedAssets(report)}, DeepSeekVrm={deepSeekCount}, ClaudeAssets={claudeCount}, LocomotionController={controllerCount}, Warnings={report.summary.totalWarnings}");
        }

        [MenuItem("ContextIsles/Build/LocalDev MainIsland macOS (M2 Full Playable Loop)")]
        public static void BuildLocalDevMainIslandStandalone()
        {
            bool vrmOk = LocalVrmIntegrityGuard.EnsureLocalVrmHealthy(allowAutoReimport: true);
            if (!vrmOk)
            {
                throw new InvalidOperationException("Local VRM integrity check failed before LocalDev MainIsland build.");
            }

            if (!File.Exists(CharacterAvatarSpawner.LocalOverridesAssetPath))
            {
                throw new InvalidOperationException($"Missing local override registry at '{CharacterAvatarSpawner.LocalOverridesAssetPath}'.");
            }

            EditorSceneManager.OpenScene(M2MainIslandSetupTool.MainIslandScenePath, OpenSceneMode.Single);
            string outputPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../assets_staging/Builds/LocalDevMainIsland/ContextIslesMainIslandDemo.app"));
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            bool expectsPortraits = File.Exists(DefaultCharacterPortraitProvider.LocalOverridesAssetPath);
            bool expectsAudio = File.Exists(IslandAudioOverrideSetSO.LocalOverridesAssetPath);
            BuildReport report;
            try
            {
                StageTempLocalResources();
                report = BuildStandalone(outputPath, firstScenePath: M2MainIslandSetupTool.MainIslandScenePath);
            }
            finally
            {
                CleanupTempLocalResources();
            }

            EnsureBuildSucceeded(report, "LocalDevMainIsland");
            LogBuildReportWarnings(report, "LocalDevMainIsland");
            VerifyLocalMainIslandAssets(report, "LocalDevMainIsland", expectsPortraits, expectsAudio);
        }

        private static void OpenPlaygroundScene()
        {
            // Prevents lilToon build preprocessor from attempting to open an empty active scene path.
            EditorSceneManager.OpenScene(M0SceneSetupTool.PlaygroundScenePath, OpenSceneMode.Single);
        }

        internal static string[] BuildSceneList(bool combatFirst = false, string firstScenePath = null)
        {
            var sceneList = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrEmpty(firstScenePath) && File.Exists(firstScenePath))
            {
                sceneList.Add(firstScenePath);
            }
            else if (combatFirst && File.Exists(M1CombatSandboxSetupTool.CombatSandboxScenePath))
            {
                sceneList.Add(M1CombatSandboxSetupTool.CombatSandboxScenePath);
            }

            string[] candidates =
            {
                M0SceneSetupTool.PlaygroundScenePath,
                M1CombatSandboxSetupTool.CombatSandboxScenePath,
                M2MainIslandSetupTool.MainIslandScenePath,
                M0SceneSetupTool.CalibrationScenePath
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]) && !sceneList.Contains(candidates[i]))
                {
                    sceneList.Add(candidates[i]);
                }
            }

            return sceneList.ToArray();
        }

        private static BuildReport BuildStandalone(string outputPath, bool combatFirst = false, string firstScenePath = null)
        {
            ContextIslesCrossPlatformBuildTool.ConfigureMacOSUniversalArchitecture();

            var options = new BuildPlayerOptions
            {
                scenes = BuildSceneList(combatFirst, firstScenePath),
                locationPathName = outputPath,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None
            };

            return BuildPipeline.BuildPlayer(options);
        }

        internal static void EnsureBuildSucceeded(BuildReport report, string label)
        {
            if (report == null || report.summary.result != BuildResult.Succeeded)
            {
                string result = report != null ? report.summary.result.ToString() : "NULL";
                int errors = report != null ? report.summary.totalErrors : -1;
                throw new InvalidOperationException($"{label} build failed: result={result}, errors={errors}");
            }
        }

        internal static void VerifyPublicBuildIsolation(BuildReport report, string label)
        {
            int restrictedCount = CountPackedPathsContaining(report, "Assets/AssetsRestricted/");
            int vrmCount = CountPackedPathsEndingWith(report, ".vrm");
            int mixamoCount = CountPackedPathsContaining(report, "FreeLicensed/Mixamo/");
            Debug.Log($"[ContextIsles Build] {label} report: packedAssets={CountTotalPackedAssets(report)}, RestrictedAssets={restrictedCount}, VRM={vrmCount}, Mixamo={mixamoCount}, Warnings={report.summary.totalWarnings}");

            if (restrictedCount > 0 || vrmCount > 0 || mixamoCount > 0)
            {
                throw new InvalidOperationException(
                    $"{label} build leaked restricted assets! Restricted={restrictedCount}, VRM={vrmCount}, Mixamo={mixamoCount}");
            }
        }

        internal static void VerifyLocalMainIslandAssets(BuildReport report, string label, bool expectsPortraits, bool expectsAudio)
        {
            bool expectsDeepSeek = File.Exists(M0SceneSetupTool.LocalDeepSeekVrmPath);
            bool expectsClaude = File.Exists(M0SceneSetupTool.LocalClaudeV3VrmPath)
                || File.Exists(LocalVrmLilToonMigrationTool.LocalClaudeCommunityFbxPath)
                || File.Exists(M0SceneSetupTool.LocalClaudeVrmPath);
            bool expectsController = File.Exists(MixamoLocomotionSetupTool.ControllerPath);

            int deepSeekCount = CountPackedPathsContaining(report, "DeepSeek-chan.vrm");
            int claudeCount = CountPackedPathsContaining(report, "ClaudeV3")
                + CountPackedPathsContaining(report, "ClaudeOfficial")
                + CountPackedPathsContaining(report, "ClaudePlaceholder.vrm");
            int controllerCount = CountPackedPathsContaining(report, "Locomotion_Local.controller");
            int portraitCount = CountPackedPathsContaining(report, DefaultCharacterPortraitProvider.RuntimeLocalBuildOverridesResourceName)
                + CountPackedPathsContaining(report, "CommunityNC/Portraits/");
            int audioCount = CountPackedPathsContaining(report, IslandAudioOverrideSetSO.RuntimeLocalBuildOverridesResourceName)
                + CountPackedPathsContaining(report, "FreeLicensed/Audio/");
            Debug.Log($"[ContextIsles Build] {label} report: packedAssets={CountTotalPackedAssets(report)}, DeepSeekVrm={deepSeekCount}, ClaudeAssets={claudeCount}, LocomotionController={controllerCount}, LocalPortraits={portraitCount}, LocalAudio={audioCount}, Warnings={report.summary.totalWarnings}");

            if (expectsDeepSeek && deepSeekCount == 0)
            {
                throw new InvalidOperationException($"{label} build did not include DeepSeek-chan.vrm!");
            }

            if (expectsClaude && claudeCount == 0)
            {
                throw new InvalidOperationException($"{label} build did not include any local Claude character model!");
            }

            if (expectsController && controllerCount == 0)
            {
                throw new InvalidOperationException($"{label} build did not include Locomotion_Local.controller!");
            }

            if (expectsPortraits && portraitCount == 0)
            {
                throw new InvalidOperationException($"{label} build did not include LocalPortraitOverrides / local portrait sprites!");
            }

            if (expectsAudio && audioCount == 0)
            {
                throw new InvalidOperationException($"{label} build did not include LocalAudioOverrides / local Camp BGM!");
            }
        }

        internal static void LogBuildReportWarnings(BuildReport report, string label)
        {
            if (report == null || report.steps == null) return;
            int idx = 0;
            for (int i = 0; i < report.steps.Length; i++)
            {
                BuildStep step = report.steps[i];
                if (step.messages == null) continue;
                for (int m = 0; m < step.messages.Length; m++)
                {
                    BuildStepMessage msg = step.messages[m];
                    if (msg.type == LogType.Warning)
                    {
                        idx++;
                        string firstLine = (msg.content ?? string.Empty).Replace("\r", "").Split('\n')[0];
                        Debug.Log($"[ContextIsles BuildWarning][{label}] #{idx} ({step.name}): {firstLine}");
                    }
                }
            }
        }

        internal static void StageTempLocalResources()
        {
            CleanupTempLocalResources();
            EnsureFolder(TempLocalResourcesDir);
            if (!AssetDatabase.CopyAsset(CharacterAvatarSpawner.LocalOverridesAssetPath, TempLocalOverrideAssetPath))
            {
                throw new InvalidOperationException("Failed to copy local character override registry into temporary Resources directory.");
            }

            if (File.Exists(DefaultCharacterPortraitProvider.LocalOverridesAssetPath)
                && !AssetDatabase.CopyAsset(DefaultCharacterPortraitProvider.LocalOverridesAssetPath, TempLocalPortraitOverrideAssetPath))
            {
                throw new InvalidOperationException("Failed to copy local portrait override registry into temporary Resources directory.");
            }

            if (File.Exists(IslandAudioOverrideSetSO.LocalOverridesAssetPath)
                && !AssetDatabase.CopyAsset(IslandAudioOverrideSetSO.LocalOverridesAssetPath, TempLocalAudioOverrideAssetPath))
            {
                throw new InvalidOperationException("Failed to copy local audio override registry into temporary Resources directory.");
            }

            AssetDatabase.Refresh();
        }

        internal static void CleanupTempLocalResources()
        {
            if (AssetDatabase.IsValidFolder(TempLocalBuildRoot))
            {
                AssetDatabase.DeleteAsset(TempLocalBuildRoot);
                AssetDatabase.Refresh();
            }
            else if (Directory.Exists(TempLocalBuildRoot))
            {
                Directory.Delete(TempLocalBuildRoot, true);
                string metaPath = TempLocalBuildRoot + ".meta";
                if (File.Exists(metaPath))
                {
                    File.Delete(metaPath);
                }

                AssetDatabase.Refresh();
            }
        }

        internal static int CountTotalPackedAssets(BuildReport report)
        {
            int count = 0;
            for (int i = 0; i < report.packedAssets.Length; i++)
            {
                count += report.packedAssets[i].contents.Length;
            }

            return count;
        }

        internal static int CountPackedPathsContaining(BuildReport report, string needle)
        {
            int count = 0;
            for (int i = 0; i < report.packedAssets.Length; i++)
            {
                var contents = report.packedAssets[i].contents;
                for (int c = 0; c < contents.Length; c++)
                {
                    string path = contents[c].sourceAssetPath;
                    if (!string.IsNullOrEmpty(path) && path.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        internal static int CountPackedPathsEndingWith(BuildReport report, string suffix)
        {
            int count = 0;
            for (int i = 0; i < report.packedAssets.Length; i++)
            {
                var contents = report.packedAssets[i].contents;
                for (int c = 0; c < contents.Length; c++)
                {
                    string path = contents[c].sourceAssetPath;
                    if (!string.IsNullOrEmpty(path) && path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }

                current = next;
            }
        }
    }
}
