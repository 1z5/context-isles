using System;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Cinematics;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Editor
{
    public static class M1CombatSandboxSetupTool
    {
        public const string CombatSandboxScenePath = M0SceneSetupTool.ScenesDir + "/CombatSandbox.unity";

        [MenuItem("ContextIsles/M1/Build CombatSandbox Scene")]
        public static void BuildCombatSandboxScene()
        {
            CharacterBaseSO deepSeekSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.DeepSeekAssetPath);
            CharacterBaseSO claudeSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.ClaudeAssetPath);
            if (deepSeekSo == null || claudeSo == null)
            {
                M0SceneSetupTool.BuildM0AssetsAndScenes();
                deepSeekSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.DeepSeekAssetPath);
                claudeSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.ClaudeAssetPath);
            }

            Material floorMat = AssetDatabase.LoadAssetAtPath<Material>(M0SceneSetupTool.MaterialsDir + "/M0_Floor.mat");
            Material pillarMat = AssetDatabase.LoadAssetAtPath<Material>(M0SceneSetupTool.MaterialsDir + "/M0_Platform.mat");
            Material accentMat = AssetDatabase.LoadAssetAtPath<Material>(M0SceneSetupTool.MaterialsDir + "/M0_Ruler.mat");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.65f, 0.80f, 0.96f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.74f, 0.78f, 0.84f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.38f, 0.42f, 0.46f, 1f);

            GameObject lightGo = new GameObject("Directional Light");
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1.0f, 0.97f, 0.93f);
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(44f, -35f, 0f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.50f, 0.72f, 0.94f, 1f);
            camGo.transform.position = new Vector3(0f, 2.8f, -10.5f);
            camGo.AddComponent<AudioListener>();

            // Arena floor (44m x 44m) + low perimeter guard walls.
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "CombatArenaFloor_44x44";
            floor.transform.localScale = new Vector3(4.4f, 1f, 4.4f);
            AssignMaterial(floor, floorMat);

            CreateArenaWall("ArenaWall_North", new Vector3(0f, 1.0f, 22f), new Vector3(44f, 2f, 0.8f), pillarMat);
            CreateArenaWall("ArenaWall_South", new Vector3(0f, 1.0f, -22f), new Vector3(44f, 2f, 0.8f), pillarMat);
            CreateArenaWall("ArenaWall_East", new Vector3(22f, 1.0f, 0f), new Vector3(0.8f, 2f, 44f), pillarMat);
            CreateArenaWall("ArenaWall_West", new Vector3(-22f, 1.0f, 0f), new Vector3(0.8f, 2f, 44f), pillarMat);

            // Two Cover Pillars for conservative counterplay against Boss Gold Charge blast (explicit CombatCover marker).
            CreateArenaWall("CoverPillar_Left", new Vector3(-7.0f, 1.8f, 2.5f), new Vector3(2.4f, 3.6f, 2.4f), pillarMat).AddComponent<CombatCover>();
            CreateArenaWall("CoverPillar_Right", new Vector3(7.0f, 1.8f, 2.5f), new Vector3(2.4f, 3.6f, 2.4f), pillarMat).AddComponent<CombatCover>();

            // Systems root.
            GameObject systems = new GameObject("Systems");
            TimeScaleManager timeScale = systems.AddComponent<TimeScaleManager>();
            CombatEventBus eventBus = systems.AddComponent<CombatEventBus>();
            systems.AddComponent<DevSceneHotSwap>();
            CombatAudioCuePlayer audioCues = systems.AddComponent<CombatAudioCuePlayer>();

            // Player root (public SOs only; local VRM overrides resolve automatically in Editor / LocalDev).
            GameObject player = new GameObject("PlayerRoot");
            player.transform.position = new Vector3(0f, 0.05f, -6f);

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
            mover.SetCameraTransformForEditor(cam.transform);

            CharacterLocomotionAnimator loco = player.AddComponent<CharacterLocomotionAnimator>();
            player.AddComponent<CharacterWeaponRig>();

            // Geometric M1 Boss: OOM Construct.
            BossHallucinationController boss = CreateBossObject(eventBus, player.transform, accentMat);

            // Combat Camera (LMB freed for Normal Attack; Tab/MiddleClick locks onto Boss).
            SimpleOrbitCameraRig orbitRig = camGo.AddComponent<SimpleOrbitCameraRig>();
            orbitRig.SetTargetForEditor(player.transform, 0f, 17f, 4.8f);
            orbitRig.ConfigureCombatCameraForEditor(boss.transform, lockCursorOnLeftClick: false, lockCursorOnStart: true);

            // Encounter Controller + Cinemachine 3 / Timeline Burst Q Director + HUD.
            BurstCinematicDirector burstCinematic = M3bBurstCinematicSetupTool.AttachToScene(systems, cam, orbitRig, timeScale);
            CombatEncounterController encounter = systems.AddComponent<CombatEncounterController>();
            encounter.ConfigureForEditor(eventBus, timeScale, mover, switcher, spawner, loco, orbitRig, boss, sandboxAutoResetOnStart: true, burstCinematic: burstCinematic);
            audioCues.ConfigureForEditor(eventBus, encounter);

            CombatHudController hud = systems.AddComponent<CombatHudController>();
            hud.ConfigureForEditor(eventBus, encounter);

            EditorSceneManager.SaveScene(scene, CombatSandboxScenePath);

            bool hasMainIsland = AssetDatabase.LoadAssetAtPath<SceneAsset>(M2MainIslandSetupTool.MainIslandScenePath) != null;
            if (hasMainIsland)
            {
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(M2MainIslandSetupTool.MainIslandScenePath, true),
                    new EditorBuildSettingsScene(CombatSandboxScenePath, true),
                    new EditorBuildSettingsScene(M0SceneSetupTool.PlaygroundScenePath, true),
                    new EditorBuildSettingsScene(M0SceneSetupTool.CalibrationScenePath, true)
                };
            }
            else
            {
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(M0SceneSetupTool.PlaygroundScenePath, true),
                    new EditorBuildSettingsScene(CombatSandboxScenePath, true),
                    new EditorBuildSettingsScene(M0SceneSetupTool.CalibrationScenePath, true)
                };
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ContextIsles M1] CombatSandbox scene built and registered in Build Settings.");
        }

        private static BossHallucinationController CreateBossObject(CombatEventBus eventBus, Transform playerTransform, Material pipMat)
        {
            GameObject bossGo = new GameObject("Boss_OOMConstruct");
            bossGo.transform.position = new Vector3(0f, 0f, 5.5f);

            GameObject core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            core.name = "BossCore";
            core.transform.SetParent(bossGo.transform, false);
            core.transform.localPosition = new Vector3(0f, 1.85f, 0f);
            core.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            core.transform.localScale = new Vector3(1.45f, 1.45f, 1.45f);
            Renderer coreRenderer = core.GetComponent<Renderer>();

            GameObject orbitRing = new GameObject("OrbitRing");
            orbitRing.transform.SetParent(bossGo.transform, false);
            orbitRing.transform.localPosition = new Vector3(0f, 1.85f, 0f);

            for (int i = 0; i < 4; i++)
            {
                float angle = i * 90f * Mathf.Deg2Rad;
                GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = $"OrbitShard_{i}";
                CombatVfxPrimitives.DestroyCollider(shard);
                shard.transform.SetParent(orbitRing.transform, false);
                shard.transform.localPosition = new Vector3(Mathf.Cos(angle) * 1.9f, 0f, Mathf.Sin(angle) * 1.9f);
                shard.transform.localScale = new Vector3(0.35f, 0.9f, 0.35f);
                AssignMaterial(shard, pipMat);
            }

            GameObject telegraphRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            telegraphRing.name = "TelegraphRing";
            CombatVfxPrimitives.DestroyCollider(telegraphRing);
            telegraphRing.transform.SetParent(bossGo.transform, false);
            telegraphRing.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            telegraphRing.transform.localScale = new Vector3(10f, 0.03f, 10f);
            Renderer telegraphRenderer = telegraphRing.GetComponent<Renderer>();

            // 6 floating orange pips above Boss indicating Claude TargetMark stacks.
            Transform[] markPips = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                float angle = (i / 6f) * Mathf.PI * 2f;
                GameObject pip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                pip.name = $"MarkPip_{i + 1}";
                CombatVfxPrimitives.DestroyCollider(pip);
                pip.transform.SetParent(bossGo.transform, false);
                pip.transform.localPosition = new Vector3(Mathf.Cos(angle) * 1.15f, 3.35f, Mathf.Sin(angle) * 1.15f);
                pip.transform.localScale = Vector3.one * 0.24f;
                AssignMaterial(pip, pipMat);
                pip.SetActive(false);
                markPips[i] = pip.transform;
            }

            BossHallucinationController boss = bossGo.AddComponent<BossHallucinationController>();
            boss.ConfigureForEditor(eventBus, playerTransform, coreRenderer, telegraphRenderer, orbitRing.transform, markPips);
            return boss;
        }

        private static GameObject CreateArenaWall(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = scale;
            AssignMaterial(go, mat);
            return go;
        }

        private static void AssignMaterial(GameObject go, Material mat)
        {
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }
    }
}
