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

        [MenuItem("ContextIsles/M0/Verify & Repair Local VRM Import")]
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
            if (!File.Exists(LocalDeepSeekVrmPath))
            {
                Debug.Log("[ContextIsles VRM Guard] Local DeepSeek-chan.vrm not present; clean-clone placeholder mode OK.");
                return true;
            }

            if (IsImportedVrmHealthy(LocalDeepSeekVrmPath, out string reason))
            {
                EnsureLocalOverrideBinding();
                Debug.Log("[ContextIsles VRM Guard] Local DeepSeek-chan.vrm passed integrity check.");
                return true;
            }

            if (!allowAutoReimport)
            {
                Debug.LogError($"[ContextIsles VRM Guard] Local VRM unhealthy (no auto-reimport): {reason}");
                return false;
            }

            Debug.LogWarning($"[ContextIsles VRM Guard] Detected broken/cold-imported VRM ({reason}). Attempting single-asset ForceUpdate reimport...");
            AssetDatabase.ImportAsset(LocalDeepSeekVrmPath, ImportAssetOptions.ForceUpdate);

            if (!IsImportedVrmHealthy(LocalDeepSeekVrmPath, out string retryReason))
            {
                Debug.LogError($"[ContextIsles VRM Guard] Single-asset reimport failed for '{LocalDeepSeekVrmPath}': {retryReason}");
                return false;
            }

            EnsureLocalOverrideBinding();
            Debug.Log("[ContextIsles VRM Guard] Local DeepSeek-chan.vrm repaired cleanly after single-asset reimport.");
            return true;
        }

        public static bool IsImportedVrmHealthy(string assetPath, out string failureReason)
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
                failureReason = "Missing Vrm10Instance component on imported prefab.";
                return false;
            }

            VRM10SpringBoneJoint[] joints = prefab.GetComponentsInChildren<VRM10SpringBoneJoint>(true);
            if (joints == null || joints.Length == 0)
            {
                failureReason = "Missing VRM10SpringBoneJoint components on imported prefab.";
                return false;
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

        private static void EnsureLocalOverrideBinding()
        {
            GameObject vrmPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LocalDeepSeekVrmPath);
            if (vrmPrefab == null)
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

            if (registry.FindModelPrefab("deepseek") != vrmPrefab)
            {
                registry.SetOverrideForEditor("deepseek", vrmPrefab);
                EditorUtility.SetDirty(registry);
                AssetDatabase.SaveAssets();
            }
        }
    }
}
