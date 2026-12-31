using System;
using System.IO;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.UI;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// M3.10d.1 local-only portrait importer for .gitignore-isolated Assets/AssetsRestricted/.
    /// Copies a user-selected local Claude standing PNG into Assets/AssetsRestricted/CommunityNC/Portraits/
    /// as an uncompressed native-resolution Sprite (NPOT None) and registers it in
    /// Assets/AssetsRestricted/CommunityNC/LocalPortraitOverrides.asset. Public repo & Public builds stay untouched.
    /// </summary>
    public static class LocalPortraitOverrideSetupTool
    {
        public const string CliArgName = "-claudePortraitPath";
        public const string EnvVarName = "CONTEXTISLES_CLAUDE_PORTRAIT_PATH";
        public const string LocalPortraitsDir = "Assets/AssetsRestricted/CommunityNC/Portraits";
        public const string LocalClaudePortraitAssetPath = LocalPortraitsDir + "/claude_portrait.png";
        public const string LocalPortraitOverridesAssetPath = DefaultCharacterPortraitProvider.LocalOverridesAssetPath;

        private static readonly Color ClaudeAccentColor = new Color(0.96f, 0.78f, 0.36f, 1f);

        [MenuItem("ContextIsles/Local Assets/Import Local Claude 2D Portrait Override")]
        public static void ImportLocalClaudePortraitInteractive()
        {
            string selectedPath = EditorUtility.OpenFilePanel("Select Local Claude Portrait PNG", string.Empty, "png");
            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                Debug.Log("[ContextIsles M3.10d] Local Claude portrait import cancelled (no files modified).");
                return;
            }

            ImportLocalClaudePortrait(selectedPath);
        }

        public static void ImportLocalClaudePortraitBatch()
        {
            string sourcePath = ResolveBatchSourcePath();
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                Debug.LogError(
                    $"[ContextIsles M3.10d] Missing local portrait source PNG path. Pass '{CliArgName} <png_path>' " +
                    $"or set environment variable '{EnvVarName}'. No files were modified.");
                return;
            }

            ImportLocalClaudePortrait(sourcePath);
        }

        public static CharacterPortraitSetSO ImportLocalClaudePortrait(string sourcePngPath)
        {
            if (string.IsNullOrWhiteSpace(sourcePngPath) || !File.Exists(sourcePngPath))
            {
                throw new FileNotFoundException(
                    $"[ContextIsles M3.10d] Source Claude portrait PNG not found at '{sourcePngPath}'.",
                    sourcePngPath);
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string destFullPath = Path.GetFullPath(Path.Combine(projectRoot, LocalClaudePortraitAssetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(destFullPath));
            File.Copy(sourcePngPath, destFullPath, overwrite: true);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(
                LocalClaudePortraitAssetPath,
                ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

            TextureImporter importer = AssetImporter.GetAtPath(LocalClaudePortraitAssetPath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException(
                    $"[ContextIsles M3.10d] Could not obtain TextureImporter for '{LocalClaudePortraitAssetPath}'.");
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 2048;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.isReadable = false;
            importer.SaveAndReimport();

            Sprite claudeSprite = AssetDatabase.LoadAssetAtPath<Sprite>(LocalClaudePortraitAssetPath);
            if (claudeSprite == null || claudeSprite.texture == null)
            {
                throw new InvalidOperationException(
                    $"[ContextIsles M3.10d] Failed to load imported Sprite at '{LocalClaudePortraitAssetPath}'.");
            }

            EnsureAssetFolder(Path.GetDirectoryName(LocalPortraitOverridesAssetPath).Replace('\\', '/'));
            CharacterPortraitSetSO overrides = AssetDatabase.LoadAssetAtPath<CharacterPortraitSetSO>(LocalPortraitOverridesAssetPath);
            if (overrides == null)
            {
                overrides = ScriptableObject.CreateInstance<CharacterPortraitSetSO>();
                AssetDatabase.CreateAsset(overrides, LocalPortraitOverridesAssetPath);
            }

            overrides.ConfigureRuntime(CharacterIds.Claude, ClaudeAccentColor, claudeSprite);
            overrides.ClearEmotionPortraits();
            overrides.SetEmotionPortrait(CharacterEmotion.Neutral, claudeSprite);
            overrides.SetEmotionPortrait(CharacterEmotion.Happy, claudeSprite);
            overrides.SetEmotionPortrait(CharacterEmotion.Focused, claudeSprite);
            overrides.SetEmotionPortrait(CharacterEmotion.Relaxed, claudeSprite);
            overrides.SetEmotionPortrait(CharacterEmotion.Proud, claudeSprite);

            EditorUtility.SetDirty(overrides);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[ContextIsles M3.10d] Imported local Claude portrait '{LocalClaudePortraitAssetPath}' " +
                $"({claudeSprite.texture.width}x{claudeSprite.texture.height}, rect={claudeSprite.textureRect.width:F0}x{claudeSprite.textureRect.height:F0}) " +
                $"-> '{LocalPortraitOverridesAssetPath}'.");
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
