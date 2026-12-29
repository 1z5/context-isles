using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.Diagnostics;
using UniVRM10;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Editor
{
    public static class M0SceneSetupTool
    {
        public const string CharactersDataDir = "Assets/_Project/Data/Characters";
        public const string MaterialsDir = "Assets/_Project/Materials";
        public const string ScenesDir = "Assets/_Project/Scenes";
        public const string DeepSeekAssetPath = CharactersDataDir + "/DeepSeek.asset";
        public const string ClaudeAssetPath = CharactersDataDir + "/Claude.asset";
        public const string CalibrationScenePath = ScenesDir + "/ScaleCalibration.unity";
        public const string PlaygroundScenePath = ScenesDir + "/M0Playground.unity";
        public const string LilToonCheckMaterialPath = MaterialsDir + "/M0_LilToonCheck.mat";
        public const string LocalDeepSeekVrmPath = "Assets/AssetsRestricted/CommunityNC/DeepSeekChan/DeepSeek-chan.vrm";
        public const string LocalClaudeVrmPath = "Assets/AssetsRestricted/CommunityNC/ClaudePlaceholder/ClaudePlaceholder.vrm";
        public const string LocalClaudeV3VrmPath = "Assets/AssetsRestricted/CommunityNC/ClaudeV3/model.vrm";

        [MenuItem("ContextIsles/M0/Rebuild Calibration & Playground Scenes")]
        public static void BuildM0AssetsAndScenes()
        {
            EnsureFolder(CharactersDataDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(ScenesDir);

            // 1. Public character SOs (logical IDs + clean colors only; NEVER reference AssetsRestricted/).
            CharacterBaseSO deepSeekSo = CreateOrUpdateCharacterSO(
                DeepSeekAssetPath,
                "deepseek",
                "DeepSeek 蓝鲸娘",
                1.56f,
                new Color(0.20f, 0.56f, 0.96f, 1f));

            CharacterBaseSO claudeSo = CreateOrUpdateCharacterSO(
                ClaudeAssetPath,
                "claude",
                "Claude 大小姐",
                1.65f,
                new Color(0.95f, 0.50f, 0.22f, 1f));

            // 2. Local private override registry (strictly inside gitignored AssetsRestricted/).
            TryConfigureLocalVrmOverrides();

            // 3. Shared clean URP & lilToon verification materials.
            Material floorMat = CreateOrUpdateMaterial(MaterialsDir + "/M0_Floor.mat", new Color(0.76f, 0.85f, 0.74f, 1f));
            Material accentMat = CreateOrUpdateMaterial(MaterialsDir + "/M0_Platform.mat", new Color(0.84f, 0.82f, 0.77f, 1f));
            Material rulerMat = CreateOrUpdateMaterial(MaterialsDir + "/M0_Ruler.mat", new Color(0.96f, 0.74f, 0.28f, 1f));
            Material lilToonCheckMat = CreateOrUpdateLilToonMaterial(LilToonCheckMaterialPath, new Color(0.95f, 0.62f, 0.34f, 1f));

            // 4. Build public scenes (zero references to AssetsRestricted/).
            BuildScaleCalibrationScene(deepSeekSo, claudeSo, floorMat, rulerMat, lilToonCheckMat);
            BuildPlaygroundScene(deepSeekSo, claudeSo, floorMat, accentMat, lilToonCheckMat);

            // 5. Register scenes in Build Settings (preserve CombatSandbox if present).
            var buildScenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(PlaygroundScenePath, true)
            };
            if (File.Exists(M1CombatSandboxSetupTool.CombatSandboxScenePath))
            {
                buildScenes.Add(new EditorBuildSettingsScene(M1CombatSandboxSetupTool.CombatSandboxScenePath, true));
            }

            buildScenes.Add(new EditorBuildSettingsScene(CalibrationScenePath, true));
            EditorBuildSettings.scenes = buildScenes.ToArray();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ContextIsles M0] Assets and scenes built successfully.");
        }

        private static void TryConfigureLocalVrmOverrides()
        {
            if (!LocalVrmIntegrityGuard.EnsureLocalVrmHealthy(allowAutoReimport: true))
            {
                Debug.LogError("[ContextIsles M0] Local VRM override verification failed.");
                return;
            }

            LogVrmIfPresent("DeepSeek-chan.vrm", LocalDeepSeekVrmPath);
            LogVrmIfPresent("ClaudeV3/model.vrm", LocalClaudeV3VrmPath);
            LogVrmIfPresent("ClaudePlaceholder.vrm", LocalClaudeVrmPath);
        }

        private static void LogVrmIfPresent(string label, string assetPath)
        {
            if (!File.Exists(assetPath))
            {
                return;
            }

            GameObject vrmPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (vrmPrefab != null)
            {
                LogVrmDiagnostics(label, vrmPrefab);
            }
        }

        private static void LogVrmDiagnostics(string label, GameObject vrmPrefab)
        {
            Vrm10Instance vrmInstance = vrmPrefab.GetComponentInChildren<Vrm10Instance>(true);
            VRM10SpringBoneJoint[] joints = vrmPrefab.GetComponentsInChildren<VRM10SpringBoneJoint>(true);
            VRM10SpringBoneCollider[] colliders = vrmPrefab.GetComponentsInChildren<VRM10SpringBoneCollider>(true);
            VRM10SpringBoneColliderGroup[] groups = vrmPrefab.GetComponentsInChildren<VRM10SpringBoneColliderGroup>(true);
            Renderer[] renderers = vrmPrefab.GetComponentsInChildren<Renderer>(true);

            HashSet<string> shaders = new HashSet<string>();
            int materialCount = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats == null)
                {
                    continue;
                }

                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null)
                    {
                        shaders.Add("<NULL_MATERIAL>");
                        continue;
                    }

                    materialCount++;
                    shaders.Add(mats[m].shader != null ? mats[m].shader.name : "<NULL_SHADER>");
                }
            }

            float measuredHeight = -1f;
            if (CharacterAvatarSpawner.TryMeasureBounds(vrmPrefab, out Bounds bounds))
            {
                measuredHeight = bounds.size.y;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"[ContextIsles M0] {label} Diagnostics:");
            sb.AppendLine($"  Vrm10Instance: {(vrmInstance != null ? "FOUND" : "MISSING")}");
            sb.AppendLine($"  VRM10SpringBoneJoint count: {joints.Length}");
            sb.AppendLine($"  VRM10SpringBoneCollider count: {colliders.Length}");
            sb.AppendLine($"  VRM10SpringBoneColliderGroup count: {groups.Length}");
            sb.AppendLine($"  Renderers: {renderers.Length}, Material slots: {materialCount}");
            sb.AppendLine($"  Measured Bounds Height: {measuredHeight:F3} m");
            sb.AppendLine("  Shaders: " + string.Join(", ", shaders));
            Debug.Log(sb.ToString());
        }

        private static void BuildScaleCalibrationScene(
            CharacterBaseSO deepSeekSo,
            CharacterBaseSO claudeSo,
            Material floorMat,
            Material rulerMat,
            Material lilToonCheckMat)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CreateLightingAndCamera(new Vector3(0f, 1.35f, 3.6f), new Vector3(0f, 0.95f, 0f), 42f);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "CalibrationFloor";
            floor.transform.localScale = new Vector3(2f, 1f, 2f);
            AssignMaterial(floor, floorMat);

            // Height reference pillars: 1.00m, 1.56m, 1.65m, 2.00m.
            float[] heights = { 1.00f, 1.56f, 1.65f, 2.00f };
            float[] xPositions = { -2.2f, -1.6f, 1.6f, 2.2f };
            for (int i = 0; i < heights.Length; i++)
            {
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.name = $"Ruler_{heights[i]:F2}m";
                pillar.transform.localScale = new Vector3(0.14f, heights[i], 0.14f);
                pillar.transform.position = new Vector3(xPositions[i], heights[i] * 0.5f, 0f);
                AssignMaterial(pillar, rulerMat);
            }

            // Forward (+Z) floor arrow marker.
            GameObject forwardBar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            forwardBar.name = "Forward_PlusZ_Axis";
            forwardBar.transform.localScale = new Vector3(0.08f, 0.02f, 1.6f);
            forwardBar.transform.position = new Vector3(0f, 0.01f, 0.8f);
            AssignMaterial(forwardBar, rulerMat);

            CreateLilToonProbe(new Vector3(0f, 0.30f, -1.5f), lilToonCheckMat);

            CreateStand("Stand_DeepSeek_1.56m", deepSeekSo, new Vector3(-0.9f, 0f, 0f));
            CreateStand("Stand_Claude_1.65m", claudeSo, new Vector3(0.9f, 0f, 0f));

            EditorSceneManager.SaveScene(scene, CalibrationScenePath);
        }

        private static void BuildPlaygroundScene(
            CharacterBaseSO deepSeekSo,
            CharacterBaseSO claudeSo,
            Material floorMat,
            Material accentMat,
            Material lilToonCheckMat)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Camera mainCam = CreateLightingAndCamera(new Vector3(0f, 2.5f, -4.2f), new Vector3(0f, 1.2f, 0f), 52f);

            GameObject systems = new GameObject("Systems");
            systems.AddComponent<TimeScaleManager>();
            systems.AddComponent<M0StandaloneBenchmarkRunner>();
            systems.AddComponent<DevSceneHotSwap>();

            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "PlaygroundGround_60x60";
            ground.transform.localScale = new Vector3(6f, 1f, 6f);
            AssignMaterial(ground, floorMat);

            // Simple jump platforms and ramp for movement testing.
            CreateBox("Platform_Low", new Vector3(0f, 0.5f, 7f), new Vector3(4f, 1f, 3f), accentMat);
            CreateBox("Platform_Mid", new Vector3(5f, 1.2f, 11f), new Vector3(4f, 2.4f, 4f), accentMat);
            GameObject ramp = CreateBox("Ramp", new Vector3(-4.5f, 0.9f, 9f), new Vector3(3f, 0.35f, 6f), accentMat);
            ramp.transform.rotation = Quaternion.Euler(-18f, 0f, 0f);

            CreateLilToonProbe(new Vector3(-6.5f, 0.5f, 4.0f), lilToonCheckMat);

            // Playable player root (public SO only; local override resolved automatically in Editor / LocalDev build).
            GameObject player = new GameObject("PlayerRoot");
            player.transform.position = new Vector3(0f, 0.05f, 0f);

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = deepSeekSo.TargetHeightMeters;
            cc.radius = 0.28f;
            cc.center = new Vector3(0f, deepSeekSo.TargetHeightMeters * 0.5f, 0f);
            cc.stepOffset = 0.35f;
            cc.skinWidth = 0.02f;

            GameObject visualAnchor = new GameObject("VisualAnchor");
            visualAnchor.transform.SetParent(player.transform, false);
            visualAnchor.transform.localPosition = new Vector3(0f, -0.02f, 0f);

            CharacterAvatarSpawner spawner = player.AddComponent<CharacterAvatarSpawner>();
            spawner.ConfigureForEditor(deepSeekSo, visualAnchor.transform, true);

            PartyCharacterSwitcher switcher = player.AddComponent<PartyCharacterSwitcher>();
            switcher.ConfigureForEditor(new[] { deepSeekSo, claudeSo }, 0);

            ThirdPersonMover mover = player.AddComponent<ThirdPersonMover>();
            mover.SetCameraTransformForEditor(mainCam.transform);

            player.AddComponent<CharacterLocomotionAnimator>();
            player.AddComponent<CharacterWeaponRig>();

            SimpleOrbitCameraRig orbitRig = mainCam.gameObject.AddComponent<SimpleOrbitCameraRig>();
            orbitRig.SetTargetForEditor(player.transform, 0f, 16f, 4.2f);

            EditorSceneManager.SaveScene(scene, PlaygroundScenePath);
        }

        private static Camera CreateLightingAndCamera(Vector3 camPos, Vector3 lookTarget, float fov)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.82f, 0.98f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.76f, 0.80f, 0.84f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.46f, 0.42f, 1f);

            GameObject lightGo = new GameObject("Directional Light");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1.0f, 0.97f, 0.93f);
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(42f, -32f, 0f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.56f, 0.77f, 0.96f, 1f);
            camGo.transform.position = camPos;
            camGo.transform.LookAt(lookTarget);
            camGo.AddComponent<AudioListener>();
            return cam;
        }

        private static void CreateStand(string name, CharacterBaseSO data, Vector3 position)
        {
            GameObject stand = new GameObject(name);
            stand.transform.position = position;
            CharacterAvatarSpawner spawner = stand.AddComponent<CharacterAvatarSpawner>();
            spawner.ConfigureForEditor(data, stand.transform, true);
            stand.AddComponent<CharacterLocomotionAnimator>();
        }

        private static GameObject CreateBox(string name, Vector3 position, Vector3 scale, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = position;
            box.transform.localScale = scale;
            AssignMaterial(box, mat);
            return box;
        }

        private static void AssignMaterial(GameObject go, Material mat)
        {
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null && mat != null)
            {
                renderer.sharedMaterial = mat;
            }
        }

        private static CharacterBaseSO CreateOrUpdateCharacterSO(
            string path,
            string id,
            string displayName,
            float heightMeters,
            Color placeholderColor)
        {
            CharacterBaseSO asset = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CharacterBaseSO>();
                AssetDatabase.CreateAsset(asset, path);
            }

            bool isClaude = string.Equals(id, "claude", StringComparison.Ordinal);
            GameObject fallbackFigurine = M39StylizedAssetBinder.EnsurePublicFallbackPrefab(isClaude);
            asset.ConfigureForEditor(id, displayName, heightMeters, placeholderColor, fallbackFigurine);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static GameObject CreateLilToonProbe(Vector3 position, Material lilToonMat)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "LilToon_ShaderCheck_Sphere";
            sphere.transform.position = position;
            sphere.transform.localScale = Vector3.one * 0.6f;
            AssignMaterial(sphere, lilToonMat);
            return sphere;
        }

        private static Material CreateOrUpdateLilToonMaterial(string path, Color color)
        {
            Shader shader = Shader.Find("lilToon");
            if (shader == null)
            {
                throw new InvalidOperationException("Could not find shader 'lilToon'. Ensure jp.lilxyzw.liltoon is installed.");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateMaterial(string path, Color color)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    throw new InvalidOperationException("Could not find shader 'Universal Render Pipeline/Lit'.");
                }

                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }
            else
            {
                mat.color = color;
            }

            EditorUtility.SetDirty(mat);
            return mat;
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
