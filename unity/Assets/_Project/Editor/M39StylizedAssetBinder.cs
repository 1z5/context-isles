using System;
using ContextIsles.Runtime.Core;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// M3.9 Editor asset binder for our original MIT Blender stylized 3D meshes in Assets/AssetsFree/Models/M39/:
    /// - Populates & persists <see cref="StylizedVisualLibrarySO"/> (serialized into scenes, zero Resources/ bloat)
    /// - Builds clean URP-material public fallback anime figurine prefabs for DeepSeek & Claude
    /// - Provides zero-collider / collider-safe stylized mesh instantiation helpers for scene builders.
    /// </summary>
    public static class M39StylizedAssetBinder
    {
        public const string ModelsDir = "Assets/AssetsFree/Models/M39";
        public const string M310bModelsDir = "Assets/AssetsFree/Models/M310b";
        public const string QuaterniusNatureDir = "Assets/AssetsFree/ThirdParty/Quaternius/Nature";
        public const string QuaterniusPropsDir = "Assets/AssetsFree/ThirdParty/Quaternius/Props";
        public const string VisualLibraryAssetPath = "Assets/_Project/Data/M39StylizedVisualLibrary.asset";
        public const string PublicPrefabsDir = "Assets/_Project/Prefabs/PublicFallbacks";
        public const string DeepSeekFallbackPrefabPath = PublicPrefabsDir + "/PublicFallback_DeepSeek.prefab";
        public const string ClaudeFallbackPrefabPath = PublicPrefabsDir + "/PublicFallback_Claude.prefab";
        public const string HandheldBookPrefabPath = PublicPrefabsDir + "/Observatory_HandheldBook.prefab";

        [MenuItem("ContextIsles/M3.9/Rebuild All Stylized Assets & Scenes")]
        public static void RebuildAllM39AssetsAndScenes()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureVisualLibrary();
            M0SceneSetupTool.BuildM0AssetsAndScenes();
            M1CombatSandboxSetupTool.BuildCombatSandboxScene();
            M2MainIslandSetupTool.BuildMainIslandScene();
            AssetDatabase.SaveAssets();
            Debug.Log("[ContextIsles M3.9] Rebuilt stylized visual library, public fallback figurines, and all 4 scenes.");
        }

        public static void BindVisualLibraryBatch()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureVisualLibrary();
            AssetDatabase.SaveAssets();
            Debug.Log("[ContextIsles M3.9] Updated M39StylizedVisualLibrary.asset bindings.");
        }

        public static Mesh LoadMesh(string fbxFileName) => LoadMeshAtPath($"{ModelsDir}/{fbxFileName}");

        public static Mesh LoadM310bMesh(string fbxFileName) => LoadMeshAtPath($"{M310bModelsDir}/{fbxFileName}");

        public static Mesh LoadMeshAtPath(string assetPath)
        {
            UnityEngine.Object[] all = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            if (all == null || all.Length == 0) return null;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is Mesh m) return m;
            }

            return null;
        }

        public static GameObject CreateM310bProp(
            Transform parent,
            string fbxFileName,
            string goName,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material mat,
            PrimitiveType fallbackType = PrimitiveType.Cube,
            Vector3? fallbackScale = null)
        {
            return CreateMeshPropFromPath(
                parent, $"{M310bModelsDir}/{fbxFileName}", goName, localPos, localRot, localScale, mat, fallbackType, fallbackScale);
        }

        public static GameObject CreateStylizedProp(
            Transform parent,
            string fbxFileName,
            string goName,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material mat,
            PrimitiveType fallbackType = PrimitiveType.Cube,
            Vector3? fallbackScale = null)
        {
            return CreateMeshPropFromPath(
                parent, $"{ModelsDir}/{fbxFileName}", goName, localPos, localRot, localScale, mat, fallbackType, fallbackScale);
        }

        private static GameObject CreateMeshPropFromPath(
            Transform parent,
            string assetPath,
            string goName,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            Material mat,
            PrimitiveType fallbackType,
            Vector3? fallbackScale)
        {
            Mesh mesh = LoadMeshAtPath(assetPath);
            if (mesh != null)
            {
                var go = new GameObject(goName);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = localPos;
                go.transform.localRotation = localRot;
                go.transform.localScale = localScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                if (mat != null) mr.sharedMaterial = mat;
                return go;
            }

            GameObject fb = GameObject.CreatePrimitive(fallbackType);
            fb.name = goName;
            Collider col = fb.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
            fb.transform.SetParent(parent, false);
            fb.transform.localPosition = localPos;
            fb.transform.localRotation = localRot;
            fb.transform.localScale = fallbackScale ?? localScale;
            Renderer r = fb.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return fb;
        }

        public static StylizedVisualLibrarySO EnsureVisualLibrary()
        {
            EnsureFolder("Assets/_Project/Data");
            StylizedVisualLibrarySO lib = AssetDatabase.LoadAssetAtPath<StylizedVisualLibrarySO>(VisualLibraryAssetPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<StylizedVisualLibrarySO>();
                AssetDatabase.CreateAsset(lib, VisualLibraryAssetPath);
            }

            lib.ConfigureForEditor(
                abyssalWhaleMesh: LoadMesh("AbyssalWhale_Mesh.fbx"),
                slashArcMesh: LoadMesh("SlashArc_Mesh.fbx"),
                abyssalWhaleShader: Shader.Find("ContextIsles/AbyssalWhaleVfx"),
                animeSlashShader: Shader.Find("ContextIsles/AnimeSlashVfx"),
                slimeBodyMesh: LoadMesh("Enemy_Slime404.fbx"),
                droneBodyMesh: LoadMesh("Enemy_DriftDrone.fbx"),
                eliteBodyMesh: LoadMesh("Enemy_RuinElite.fbx"),
                bossCoreMesh: LoadMesh("Boss_OOMConstruct_Core.fbx"),
                bossRingMesh: LoadMesh("Boss_OOMConstruct_Ring.fbx"),
                bossShardMesh: LoadMesh("Boss_OOMConstruct_Shard.fbx"),
                claudeRapierHiltMesh: LoadMesh("Claude_Rapier_Hilt.fbx"),
                claudeRapierBladeMesh: LoadMesh("Claude_Rapier_Blade.fbx"),
                enemyToonShader: Shader.Find("ContextIsles/StylizedEnemyToon"),
                hydroStreamShader: Shader.Find("ContextIsles/HydroStreamVfx"),
                skillVfxShader: Shader.Find("ContextIsles/StylizedSkillVfx"),
                cloudBankShader: Shader.Find("ContextIsles/StylizedCloudBank"),
                observatoryHandheldBookPrefab: EnsureHandheldBookPrefab(),
                webGLAnimeToonShader: Shader.Find("ContextIsles/WebGLAnimeToon"));

            EditorUtility.SetDirty(lib);
            StylizedVisualLibrarySO.Active = lib;
            return lib;
        }

        public static GameObject EnsurePublicFallbackPrefab(bool isClaude)
        {
            EnsureFolder("Assets/_Project/Prefabs");
            EnsureFolder(PublicPrefabsDir);

            string fbxPath = $"{ModelsDir}/{(isClaude ? "PublicFallback_Claude.fbx" : "PublicFallback_DeepSeek.fbx")}";
            string prefabPath = isClaude ? ClaudeFallbackPrefabPath : DeepSeekFallbackPrefabPath;
            GameObject fbxRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbxRoot == null) return null;

            Material skinMat = EnsureUrpLitMat("M39_Fig_Skin", new Color(0.99f, 0.89f, 0.83f, 1f));
            Material eyeMat = EnsureUrpLitMat("M39_Fig_Eye", new Color(0.14f, 0.13f, 0.20f, 1f));
            Material hairMat = EnsureUrpLitMat(
                isClaude ? "M39_Fig_ClaudeHair" : "M39_Fig_DeepSeekHair",
                isClaude ? new Color(0.95f, 0.56f, 0.26f, 1f) : new Color(0.18f, 0.54f, 0.98f, 1f));
            Material dressMat = EnsureUrpLitMat(
                isClaude ? "M39_Fig_ClaudeDress" : "M39_Fig_DeepSeekDress",
                isClaude ? new Color(0.98f, 0.94f, 0.86f, 1f) : new Color(0.15f, 0.24f, 0.56f, 1f));
            Material accentMat = EnsureUrpLitMat(
                isClaude ? "M39_Fig_ClaudeAccent" : "M39_Fig_DeepSeekAccent",
                isClaude ? new Color(0.92f, 0.68f, 0.22f, 1f) : new Color(0.36f, 0.84f, 1.00f, 1f));

            GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(fbxRoot);
            try
            {
                temp.name = isClaude ? "PublicFallback_Claude" : "PublicFallback_DeepSeek";
                MeshRenderer[] renderers = temp.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    string n = renderers[i].gameObject.name;
                    if (n.IndexOf("Hair", StringComparison.OrdinalIgnoreCase) >= 0) renderers[i].sharedMaterial = hairMat;
                    else if (n.IndexOf("Dress", StringComparison.OrdinalIgnoreCase) >= 0) renderers[i].sharedMaterial = dressMat;
                    else if (n.IndexOf("Accent", StringComparison.OrdinalIgnoreCase) >= 0) renderers[i].sharedMaterial = accentMat;
                    else if (n.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0) renderers[i].sharedMaterial = eyeMat;
                    else renderers[i].sharedMaterial = skinMat;
                }

                // Remove any imported colliders so CharacterController remains the sole capsule.
                Collider[] cols = temp.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) UnityEngine.Object.DestroyImmediate(cols[i]);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }
        }

        public static GameObject EnsureHandheldBookPrefab()
        {
            EnsureFolder("Assets/_Project/Prefabs");
            EnsureFolder(PublicPrefabsDir);

            string fbxPath = $"{M310bModelsDir}/Observatory_HandheldBook.fbx";
            Mesh mesh = LoadMeshAtPath(fbxPath);
            if (mesh == null) return null;

            Material leatherMat = EnsureUrpLitMat("M310c_BookLeather", new Color(0.42f, 0.20f, 0.14f, 1f), smoothness: 0.28f);
            Material pagesMat = EnsureUrpLitMat("M310c_BookPages", new Color(0.96f, 0.92f, 0.83f, 1f), smoothness: 0.12f);
            Material goldMat = EnsureUrpLitMat("M310c_BookGoldRibbon", new Color(0.94f, 0.76f, 0.30f, 1f), smoothness: 0.58f, metallic: 0.45f);
            Material[] fallbackOrder = { leatherMat, pagesMat, goldMat };

            GameObject fbxRoot = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            MeshRenderer fbxRenderer = fbxRoot != null ? fbxRoot.GetComponentInChildren<MeshRenderer>(true) : null;
            Material[] srcMats = fbxRenderer != null ? fbxRenderer.sharedMaterials : null;

            var temp = new GameObject("Observatory_HandheldBook");
            try
            {
                temp.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = temp.AddComponent<MeshRenderer>();
                int subMeshCount = Mathf.Max(1, mesh.subMeshCount);
                Material[] assigned = new Material[subMeshCount];
                for (int i = 0; i < subMeshCount; i++)
                {
                    string slotName = srcMats != null && i < srcMats.Length && srcMats[i] != null ? srcMats[i].name : string.Empty;
                    if (slotName.IndexOf("Page", StringComparison.OrdinalIgnoreCase) >= 0) assigned[i] = pagesMat;
                    else if (slotName.IndexOf("Gold", StringComparison.OrdinalIgnoreCase) >= 0
                        || slotName.IndexOf("Ribbon", StringComparison.OrdinalIgnoreCase) >= 0) assigned[i] = goldMat;
                    else if (slotName.IndexOf("Leather", StringComparison.OrdinalIgnoreCase) >= 0
                        || slotName.IndexOf("Cover", StringComparison.OrdinalIgnoreCase) >= 0) assigned[i] = leatherMat;
                    else assigned[i] = fallbackOrder[Mathf.Min(i, fallbackOrder.Length - 1)];
                }

                mr.sharedMaterials = assigned;
                return PrefabUtility.SaveAsPrefabAsset(temp, HandheldBookPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp);
            }
        }

        private static Material EnsureUrpLitMat(string name, Color color, float smoothness = 0.25f, float metallic = 0f)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = System.IO.Path.GetDirectoryName(assetPath).Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(assetPath);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
