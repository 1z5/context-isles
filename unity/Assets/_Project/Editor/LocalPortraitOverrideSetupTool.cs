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
        public const string DeepSeekCliArgName = "-deepseekPortraitPath";
        public const string DeepSeekEnvVarName = "CONTEXTISLES_DEEPSEEK_PORTRAIT_PATH";
        public const string LocalPortraitsDir = "Assets/AssetsRestricted/CommunityNC/Portraits";
        public const string LocalClaudePortraitAssetPath = LocalPortraitsDir + "/claude_portrait.png";
        public const string LocalDeepSeekPortraitAssetPath = LocalPortraitsDir + "/deepseek_portrait.png";
        public const string LocalPortraitOverridesAssetPath = DefaultCharacterPortraitProvider.LocalOverridesAssetPath;

        private static readonly Color ClaudeAccentColor = new Color(0.96f, 0.78f, 0.36f, 1f);
        private static readonly Color DeepSeekAccentColor = new Color(0.32f, 0.78f, 1.00f, 1f);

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

        [MenuItem("ContextIsles/Local Assets/Import Local DeepSeek 2D Portrait Override")]
        public static void ImportLocalDeepSeekPortraitInteractive()
        {
            string selectedPath = EditorUtility.OpenFilePanel("Select Local DeepSeek Portrait PNG", string.Empty, "png");
            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                Debug.Log("[ContextIsles M3.10d] Local DeepSeek portrait import cancelled (no files modified).");
                return;
            }

            ImportLocalDeepSeekPortrait(selectedPath);
        }

        [MenuItem("ContextIsles/Local Assets/Sync Local 2D Expression Portraits")]
        public static void ImportLocalExpressionPortraitsBatch()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            CharacterPortraitSetSO overrides = LoadOrCreateOverridesAsset();

            Sprite claudeBase = ReimportExistingPortraitSpriteIfPresent(LocalClaudePortraitAssetPath);
            if (claudeBase != null)
            {
                overrides.ConfigureRuntime(CharacterIds.Claude, ClaudeAccentColor, claudeBase);
                ApplyEmotionSetFromDisk(
                    overrides,
                    claudeBase,
                    LocalPortraitsDir + "/claude_expr_happy.png",
                    LocalPortraitsDir + "/claude_expr_focused.png",
                    LocalPortraitsDir + "/claude_expr_surprised.png",
                    LocalPortraitsDir + "/claude_expr_shy_helpless.png",
                    relaxedUsesHappy: true,
                    proudUsesHappy: false);
                EditorUtility.SetDirty(overrides);
            }

            Sprite dsBase = ReimportExistingPortraitSpriteIfPresent(LocalDeepSeekPortraitAssetPath);
            if (dsBase != null)
            {
                CharacterPortraitSetSO dsSet = FindOrCreateDeepSeekSubAsset(overrides);
                dsSet.ConfigureRuntime(CharacterIds.DeepSeek, DeepSeekAccentColor, dsBase);
                ApplyEmotionSetFromDisk(
                    dsSet,
                    dsBase,
                    LocalPortraitsDir + "/deepseek_expr_happy.png",
                    LocalPortraitsDir + "/deepseek_expr_focused.png",
                    LocalPortraitsDir + "/deepseek_expr_surprised.png",
                    LocalPortraitsDir + "/deepseek_expr_shy_helpless.png",
                    relaxedUsesHappy: false,
                    proudUsesHappy: true);
                overrides.SetNestedSetsRuntime(dsSet);
                EditorUtility.SetDirty(dsSet);
                EditorUtility.SetDirty(overrides);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[ContextIsles M3.10d] Synced local 2D expression portraits into '{LocalPortraitOverridesAssetPath}'.");
        }

        public static void ImportLocalClaudePortraitBatch()
        {
            string sourcePath = ResolveBatchSourcePath(CliArgName, EnvVarName);
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                Debug.LogError(
                    $"[ContextIsles M3.10d] Missing local portrait source PNG path. Pass '{CliArgName} <png_path>' " +
                    $"or set environment variable '{EnvVarName}'. No files were modified.");
                return;
            }

            ImportLocalClaudePortrait(sourcePath);
        }

        public static void ImportLocalDeepSeekPortraitBatch()
        {
            string sourcePath = ResolveBatchSourcePath(DeepSeekCliArgName, DeepSeekEnvVarName);
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                Debug.LogError(
                    $"[ContextIsles M3.10d] Missing local DeepSeek portrait PNG path. Pass '{DeepSeekCliArgName} <png_path>' " +
                    $"or set environment variable '{DeepSeekEnvVarName}'. No files were modified.");
                return;
            }

            ImportLocalDeepSeekPortrait(sourcePath);
        }

        public static CharacterPortraitSetSO ImportLocalClaudePortrait(string sourcePngPath)
        {
            Sprite claudeSprite = ImportPortraitSprite(sourcePngPath, LocalClaudePortraitAssetPath, "Claude");
            CharacterPortraitSetSO overrides = LoadOrCreateOverridesAsset();
            CharacterPortraitSetSO existingDs = FindNestedSubAsset(CharacterIds.DeepSeek);

            overrides.ConfigureRuntime(CharacterIds.Claude, ClaudeAccentColor, claudeSprite);
            PopulateStandardEmotions(overrides, claudeSprite);
            if (existingDs != null) overrides.SetNestedSetsRuntime(existingDs);

            EditorUtility.SetDirty(overrides);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[ContextIsles M3.10d] Imported local Claude portrait '{LocalClaudePortraitAssetPath}' " +
                $"({claudeSprite.texture.width}x{claudeSprite.texture.height}, rect={claudeSprite.textureRect.width:F0}x{claudeSprite.textureRect.height:F0}) " +
                $"-> '{LocalPortraitOverridesAssetPath}'.");
            return overrides;
        }

        public static CharacterPortraitSetSO ImportLocalDeepSeekPortrait(string sourcePngPath)
        {
            Sprite deepSeekSprite = ImportPortraitSprite(sourcePngPath, LocalDeepSeekPortraitAssetPath, "DeepSeek");
            CharacterPortraitSetSO overrides = LoadOrCreateOverridesAsset();
            CharacterPortraitSetSO dsSet = FindNestedSubAsset(CharacterIds.DeepSeek);
            if (dsSet == null)
            {
                dsSet = ScriptableObject.CreateInstance<CharacterPortraitSetSO>();
                dsSet.name = "LocalPortraitOverrides_DeepSeek";
                AssetDatabase.AddObjectToAsset(dsSet, overrides);
            }

            dsSet.ConfigureRuntime(CharacterIds.DeepSeek, DeepSeekAccentColor, deepSeekSprite);
            PopulateStandardEmotions(dsSet, deepSeekSprite);
            overrides.SetNestedSetsRuntime(dsSet);

            EditorUtility.SetDirty(dsSet);
            EditorUtility.SetDirty(overrides);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Debug.Log(
                $"[ContextIsles M3.10d] Imported local DeepSeek portrait '{LocalDeepSeekPortraitAssetPath}' " +
                $"({deepSeekSprite.texture.width}x{deepSeekSprite.texture.height}, rect={deepSeekSprite.textureRect.width:F0}x{deepSeekSprite.textureRect.height:F0}) " +
                $"-> '{LocalPortraitOverridesAssetPath}' (nested sub-asset preserved Claude primary).");
            return overrides;
        }

        private static Sprite ImportPortraitSprite(string sourcePngPath, string destAssetPath, string label)
        {
            if (string.IsNullOrWhiteSpace(sourcePngPath) || !File.Exists(sourcePngPath))
            {
                throw new FileNotFoundException(
                    $"[ContextIsles M3.10d] Source {label} portrait PNG not found at '{sourcePngPath}'.",
                    sourcePngPath);
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string destFullPath = Path.GetFullPath(Path.Combine(projectRoot, destAssetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(destFullPath));
            File.Copy(sourcePngPath, destFullPath, overwrite: true);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(
                destAssetPath,
                ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

            TextureImporter importer = AssetImporter.GetAtPath(destAssetPath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException(
                    $"[ContextIsles M3.10d] Could not obtain TextureImporter for '{destAssetPath}'.");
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

            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(destAssetPath);
            if (sprite == null || sprite.texture == null)
            {
                throw new InvalidOperationException(
                    $"[ContextIsles M3.10d] Failed to load imported Sprite at '{destAssetPath}'.");
            }

            return sprite;
        }

        private static Sprite ReimportExistingPortraitSpriteIfPresent(string assetPath)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.GetFullPath(Path.Combine(projectRoot, assetPath));
            if (!File.Exists(fullPath)) return null;

            AssetDatabase.ImportAsset(
                assetPath,
                ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return null;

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

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static CharacterPortraitSetSO FindOrCreateDeepSeekSubAsset(CharacterPortraitSetSO overrides)
        {
            CharacterPortraitSetSO dsSet = FindNestedSubAsset(CharacterIds.DeepSeek);
            if (dsSet == null)
            {
                dsSet = ScriptableObject.CreateInstance<CharacterPortraitSetSO>();
                dsSet.name = "LocalPortraitOverrides_DeepSeek";
                AssetDatabase.AddObjectToAsset(dsSet, overrides);
            }

            return dsSet;
        }

        private static void ApplyEmotionSetFromDisk(
            CharacterPortraitSetSO target,
            Sprite baseSprite,
            string happyPath,
            string focusedPath,
            string surprisedPath,
            string shyHelplessPath,
            bool relaxedUsesHappy,
            bool proudUsesHappy)
        {
            Sprite happy = ReimportExistingPortraitSpriteIfPresent(happyPath) ?? baseSprite;
            Sprite focused = ReimportExistingPortraitSpriteIfPresent(focusedPath) ?? baseSprite;
            Sprite surprised = ReimportExistingPortraitSpriteIfPresent(surprisedPath) ?? baseSprite;
            Sprite teasing = ReimportExistingPortraitSpriteIfPresent(shyHelplessPath) ?? baseSprite;

            target.ClearEmotionPortraits();
            target.SetEmotionPortrait(CharacterEmotion.Neutral, baseSprite);
            target.SetEmotionPortrait(CharacterEmotion.Happy, happy);
            target.SetEmotionPortrait(CharacterEmotion.Focused, focused);
            target.SetEmotionPortrait(CharacterEmotion.Surprised, surprised);
            target.SetEmotionPortrait(CharacterEmotion.Relaxed, relaxedUsesHappy ? happy : baseSprite);
            target.SetEmotionPortrait(CharacterEmotion.Proud, proudUsesHappy ? happy : baseSprite);
            target.SetEmotionPortrait(CharacterEmotion.Teasing, teasing);
        }

        private static CharacterPortraitSetSO LoadOrCreateOverridesAsset()
        {
            EnsureAssetFolder(Path.GetDirectoryName(LocalPortraitOverridesAssetPath).Replace('\\', '/'));
            CharacterPortraitSetSO overrides = AssetDatabase.LoadAssetAtPath<CharacterPortraitSetSO>(LocalPortraitOverridesAssetPath);
            if (overrides == null)
            {
                overrides = ScriptableObject.CreateInstance<CharacterPortraitSetSO>();
                AssetDatabase.CreateAsset(overrides, LocalPortraitOverridesAssetPath);
            }

            return overrides;
        }

        private static CharacterPortraitSetSO FindNestedSubAsset(string characterId)
        {
            UnityEngine.Object[] all = AssetDatabase.LoadAllAssetsAtPath(LocalPortraitOverridesAssetPath);
            for (int i = 0; i < all.Length; i++)
            {
                CharacterPortraitSetSO set = all[i] as CharacterPortraitSetSO;
                if (set != null && AssetDatabase.IsSubAsset(set)
                    && string.Equals(set.CharacterId, characterId, StringComparison.OrdinalIgnoreCase))
                {
                    return set;
                }
            }

            return null;
        }

        private static void PopulateStandardEmotions(CharacterPortraitSetSO target, Sprite sprite)
        {
            target.ClearEmotionPortraits();
            target.SetEmotionPortrait(CharacterEmotion.Neutral, sprite);
            target.SetEmotionPortrait(CharacterEmotion.Happy, sprite);
            target.SetEmotionPortrait(CharacterEmotion.Focused, sprite);
            target.SetEmotionPortrait(CharacterEmotion.Relaxed, sprite);
            target.SetEmotionPortrait(CharacterEmotion.Proud, sprite);
        }

        private static string ResolveBatchSourcePath(string cliArgName, string envVarName)
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args != null)
            {
                string eqPrefix = cliArgName + "=";
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], cliArgName, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        return args[i + 1];
                    }

                    if (!string.IsNullOrEmpty(args[i]) && args[i].StartsWith(eqPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        return args[i].Substring(eqPrefix.Length);
                    }
                }
            }

            return Environment.GetEnvironmentVariable(envVarName);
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
