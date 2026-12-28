using System.Collections.Generic;
using System.IO;
using ContextIsles.Runtime.Characters;
using UniVRM10;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    public static class LocalVrmIntegrityGuard
    {
        public const string LocalDeepSeekVrmPath = M0SceneSetupTool.LocalDeepSeekVrmPath;
        public const string LocalClaudeV3VrmPath = M0SceneSetupTool.LocalClaudeV3VrmPath;
        public const string LocalClaudeVrmPath = M0SceneSetupTool.LocalClaudeVrmPath;

        private struct LocalVrmSlot
        {
            public readonly string CharacterId;
            public readonly string AssetPath;
            public readonly bool RequireSpringBones;

            public LocalVrmSlot(string characterId, string assetPath, bool requireSpringBones)
            {
                CharacterId = characterId;
                AssetPath = assetPath;
                RequireSpringBones = requireSpringBones;
            }
        }

        private static readonly LocalVrmSlot[] Slots =
        {
            new LocalVrmSlot("deepseek", LocalDeepSeekVrmPath, requireSpringBones: true),
            new LocalVrmSlot("claude", LocalClaudeV3VrmPath, requireSpringBones: false),
            new LocalVrmSlot("claude", LocalClaudeVrmPath, requireSpringBones: true)
        };

        [MenuItem("ContextIsles/M0/Verify & Repair Local VRM Imports")]
        public static void VerifyAndRepairMenu()
        {
            bool healthy = EnsureLocalVrmHealthy(allowAutoReimport: true);
            if (!healthy)
            {
                Debug.LogError("[ContextIsles VRM Guard] Local VRM verification failed. See errors above.");
            }
        }

        public static bool EnsureLocalVrmHealthy(bool allowAutoReimport = true)
        {
            bool allOk = true;
            for (int i = 0; i < Slots.Length; i++)
            {
                if (!EnsureSlotHealthy(Slots[i], allowAutoReimport))
                {
                    allOk = false;
                }
            }

            return allOk;
        }

        private static bool EnsureSlotHealthy(LocalVrmSlot slot, bool allowAutoReimport)
        {
            if (!File.Exists(slot.AssetPath))
            {
                Debug.Log($"[ContextIsles VRM Guard] Local '{slot.CharacterId}' VRM not present at '{slot.AssetPath}'; placeholder fallback OK.");
                return true;
            }

            if (IsImportedVrmHealthy(slot.AssetPath, out string reason, slot.RequireSpringBones))
            {
                EnsureLocalOverrideBinding(slot.CharacterId, slot.AssetPath);
                Debug.Log($"[ContextIsles VRM Guard] Local '{slot.CharacterId}' VRM passed integrity check.");
                return true;
            }

            if (!allowAutoReimport)
            {
                Debug.LogError($"[ContextIsles VRM Guard] Local '{slot.CharacterId}' VRM unhealthy (no auto-reimport): {reason}");
                return false;
            }

            Debug.LogWarning($"[ContextIsles VRM Guard] Detected broken/cold-imported '{slot.CharacterId}' VRM ({reason}). Running single-asset ForceUpdate reimport...");
            AssetDatabase.ImportAsset(slot.AssetPath, ImportAssetOptions.ForceUpdate);

            if (!IsImportedVrmHealthy(slot.AssetPath, out string retryReason, slot.RequireSpringBones))
            {
                Debug.LogError($"[ContextIsles VRM Guard] Single-asset reimport failed for '{slot.AssetPath}': {retryReason}");
                return false;
            }

            EnsureLocalOverrideBinding(slot.CharacterId, slot.AssetPath);
            Debug.Log($"[ContextIsles VRM Guard] Local '{slot.CharacterId}' VRM repaired cleanly after single-asset reimport.");
            return true;
        }

        public static bool IsImportedVrmHealthy(string assetPath, out string failureReason, bool requireSpringBones = true)
        {
            failureReason = string.Empty;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                failureReason = "AssetDatabase returned null GameObject prefab (likely shader/cold-import exception).";
                return false;
            }

            Vrm10Instance vrmInstance = prefab.GetComponentInChildren<Vrm10Instance>(true);
            if (vrmInstance == null)
            {
                failureReason = "Missing Vrm10Instance component on imported prefab (ensure exported as VRM 1.0).";
                return false;
            }

            Animator animator = prefab.GetComponentInChildren<Animator>(true);
            if (animator == null || !animator.isHuman)
            {
                failureReason = "Missing Humanoid Animator on imported VRM prefab.";
                return false;
            }

            if (requireSpringBones)
            {
                VRM10SpringBoneJoint[] joints = prefab.GetComponentsInChildren<VRM10SpringBoneJoint>(true);
                if (joints == null || joints.Length == 0)
                {
                    failureReason = "Missing VRM10SpringBoneJoint components on imported prefab.";
                    return false;
                }
            }

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                failureReason = "No Renderer components found on imported prefab.";
                return false;
            }

            List<string> badShaders = new List<string>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats == null)
                {
                    continue;
                }

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null)
                    {
                        badShaders.Add($"{renderers[i].name}[{m}]:NULL_MATERIAL");
                        continue;
                    }

                    if (mat.shader == null)
                    {
                        badShaders.Add($"{mat.name}:NULL_SHADER");
                        continue;
                    }

                    if (mat.shader.name == "Hidden/InternalErrorShader")
                    {
                        badShaders.Add($"{mat.name}:ERROR_SHADER");
                    }
                }
            }

            if (badShaders.Count > 0)
            {
                failureReason = "Broken material/shader slots: " + string.Join(", ", badShaders);
                return false;
            }

            return true;
        }

        public static bool IsImportedHumanoidHealthy(string assetPath, out string failureReason)
        {
            failureReason = string.Empty;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                failureReason = "AssetDatabase returned null GameObject prefab.";
                return false;
            }

            Animator animator = prefab.GetComponentInChildren<Animator>(true);
            if (animator == null || !animator.isHuman)
            {
                failureReason = "Missing Humanoid Animator on imported prefab.";
                return false;
            }

            return AreRenderersHealthy(prefab, out failureReason);
        }

        private static bool AreRenderersHealthy(GameObject prefab, out string failureReason)
        {
            failureReason = string.Empty;
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0)
            {
                failureReason = "No Renderer components found on imported prefab.";
                return false;
            }

            List<string> badShaders = new List<string>();
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats == null)
                {
                    continue;
                }

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null)
                    {
                        badShaders.Add($"{renderers[i].name}[{m}]:NULL_MATERIAL");
                        continue;
                    }

                    if (mat.shader == null)
                    {
                        badShaders.Add($"{mat.name}:NULL_SHADER");
                        continue;
                    }

                    if (mat.shader.name == "Hidden/InternalErrorShader")
                    {
                        badShaders.Add($"{mat.name}:ERROR_SHADER");
                    }
                }
            }

            if (badShaders.Count > 0)
            {
                failureReason = "Broken material/shader slots: " + string.Join(", ", badShaders);
                return false;
            }

            return true;
        }

        private static void EnsureLocalOverrideBinding(string characterId, string vrmAssetPath)
        {
            GameObject targetPrefab = null;

            // Claude strict override priority: ClaudeV3 (lilToon variant -> raw VRM) > ClaudeOfficial FBX > legacy ClaudePlaceholder (lilToon -> raw VRM).
            if (string.Equals(characterId, "claude", System.StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(LocalVrmLilToonMigrationTool.ClaudeV3LilToonVariantPath)
                    && IsImportedVrmHealthy(LocalVrmLilToonMigrationTool.ClaudeV3LilToonVariantPath, out _, requireSpringBones: false))
                {
                    targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        LocalVrmLilToonMigrationTool.ClaudeV3LilToonVariantPath);
                }
                else if (File.Exists(LocalClaudeV3VrmPath)
                    && IsImportedVrmHealthy(LocalClaudeV3VrmPath, out _, requireSpringBones: false))
                {
                    targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LocalClaudeV3VrmPath);
                }
                else if (File.Exists(LocalVrmLilToonMigrationTool.ClaudeOfficialLilToonVariantPath)
                    && IsImportedHumanoidHealthy(LocalVrmLilToonMigrationTool.ClaudeOfficialLilToonVariantPath, out _))
                {
                    targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        LocalVrmLilToonMigrationTool.ClaudeOfficialLilToonVariantPath);
                }
                else if (File.Exists(LocalVrmLilToonMigrationTool.ClaudeLilToonVariantPath)
                    && IsImportedVrmHealthy(LocalVrmLilToonMigrationTool.ClaudeLilToonVariantPath, out _, requireSpringBones: true))
                {
                    targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        LocalVrmLilToonMigrationTool.ClaudeLilToonVariantPath);
                }
            }
            else if (string.Equals(characterId, "deepseek", System.StringComparison.OrdinalIgnoreCase)
                && File.Exists(LocalVrmLilToonMigrationTool.DeepSeekLilToonVariantPath)
                && IsImportedVrmHealthy(LocalVrmLilToonMigrationTool.DeepSeekLilToonVariantPath, out _, requireSpringBones: true))
            {
                targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    LocalVrmLilToonMigrationTool.DeepSeekLilToonVariantPath);
            }

            if (targetPrefab == null)
            {
                targetPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(vrmAssetPath);
            }

            if (targetPrefab == null)
            {
                return;
            }

            CharacterOverrideRegistrySO registry = AssetDatabase.LoadAssetAtPath<CharacterOverrideRegistrySO>(
                CharacterAvatarSpawner.LocalOverridesAssetPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<CharacterOverrideRegistrySO>();
                AssetDatabase.CreateAsset(registry, CharacterAvatarSpawner.LocalOverridesAssetPath);
            }

            if (registry.FindModelPrefab(characterId) != targetPrefab)
            {
                registry.SetOverrideForEditor(characterId, targetPrefab);
                EditorUtility.SetDirty(registry);
                AssetDatabase.SaveAssets();
            }
        }
    }
}
