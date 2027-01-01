using System;
using System.IO;
using ContextIsles.Runtime.Audio;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Local-only Camp BGM importer for .gitignore-isolated Assets/AssetsRestricted/FreeLicensed/Audio/.
    /// Copies a user-selected audio file (.wav/.ogg/.mp3), imports it with Vorbis looping-ready settings,
    /// and registers it in LocalAudioOverrides.asset. Public repo & Public builds remain untouched.
    /// </summary>
    public static class LocalAudioOverrideSetupTool
    {
        public const string CliArgName = "-campBgmPath";
        public const string EnvVarName = "CONTEXTISLES_CAMP_BGM_PATH";
        public const string LocalAudioDir = "Assets/AssetsRestricted/FreeLicensed/Audio";
        public const string LocalCampBgmBaseName = "bgm_observatory_afternoon";
        public const string LocalAudioOverridesAssetPath = IslandAudioOverrideSetSO.LocalOverridesAssetPath;

        [MenuItem("ContextIsles/Local Assets/Import Local Camp BGM Override")]
        public static void ImportLocalCampBgmInteractive()
        {
            string selectedPath = EditorUtility.OpenFilePanel("Select Local Camp BGM Audio", string.Empty, "wav,ogg,mp3");
            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                Debug.Log("[ContextIsles Audio] Local Camp BGM import cancelled (no files modified).");
                return;
            }

            ImportLocalCampBgm(selectedPath);
        }

        public static void ImportLocalCampBgmBatch()
        {
            string sourcePath = ResolveBatchSourcePath();
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                Debug.LogError(
                    $"[ContextIsles Audio] Missing source audio path. Pass '{CliArgName} <audio_path>' " +
                    $"or set environment variable '{EnvVarName}'. No files were modified.");
                return;
            }

            ImportLocalCampBgm(sourcePath);
        }

        public static IslandAudioOverrideSetSO ImportLocalCampBgm(string sourceAudioPath, float campVolume = 0.30f)
        {
            if (string.IsNullOrWhiteSpace(sourceAudioPath) || !File.Exists(sourceAudioPath))
            {
                throw new FileNotFoundException(
                    $"[ContextIsles Audio] Source Camp BGM audio not found at '{sourceAudioPath}'.",
                    sourceAudioPath);
            }

            string ext = Path.GetExtension(sourceAudioPath).ToLowerInvariant();
            if (string.IsNullOrEmpty(ext)) ext = ".wav";
            string destAssetPath = $"{LocalAudioDir}/{LocalCampBgmBaseName}{ext}";

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string destFullPath = Path.GetFullPath(Path.Combine(projectRoot, destAssetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(destFullPath));
            File.Copy(sourceAudioPath, destFullPath, overwrite: true);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(
                destAssetPath,
                ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

            AudioImporter importer = AssetImporter.GetAtPath(destAssetPath) as AudioImporter;
            if (importer == null)
            {
                throw new InvalidOperationException(
                    $"[ContextIsles Audio] Could not obtain AudioImporter for '{destAssetPath}'.");
            }

            importer.forceToMono = false;
            importer.loadInBackground = true;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.85f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();

            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(destAssetPath);
            if (clip == null)
            {
                throw new InvalidOperationException(
                    $"[ContextIsles Audio] Failed to load imported AudioClip at '{destAssetPath}'.");
            }

            EnsureAssetFolder(LocalAudioDir);
            IslandAudioOverrideSetSO overrides = AssetDatabase.LoadAssetAtPath<IslandAudioOverrideSetSO>(LocalAudioOverridesAssetPath);
            if (overrides == null)
            {
                overrides = ScriptableObject.CreateInstance<IslandAudioOverrideSetSO>();
                AssetDatabase.CreateAsset(overrides, LocalAudioOverridesAssetPath);
            }

            overrides.ConfigureRuntime(clip, campVolume, overrides.TideBgmClip, overrides.TideBgmVolume);
            EditorUtility.SetDirty(overrides);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[ContextIsles Audio] Imported local Camp BGM '{destAssetPath}' " +
                $"({clip.length:F2}s, {clip.channels}ch, {clip.frequency}Hz, vol={campVolume:F2}) -> '{LocalAudioOverridesAssetPath}'.");
            return overrides;
        }

        private static string ResolveBatchSourcePath()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args != null)
            {
                string eqPrefix = CliArgName + "=";
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], CliArgName, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        return args[i + 1];
                    }

                    if (!string.IsNullOrEmpty(args[i]) && args[i].StartsWith(eqPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return args[i].Substring(eqPrefix.Length);
                    }
                }
            }

            return Environment.GetEnvironmentVariable(EnvVarName);
        }

        private static void EnsureAssetFolder(string assetFolderPath)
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
