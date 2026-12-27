using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.Diagnostics;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Builds the M2 v0.0.5 public-safe MainIsland floating-island sandbox scene:
    /// Camp Plateau (+12m) -> Meadow Clearing (0m) -> Data Ruins (+6m) -> Tower Shrine (+14m) -> Summit Boss (+20m),
    /// plus permanent Broken/Repaired Hard-Light Shortcut Bridge, Camp Partner NPC, Victory Monument, and 2 Shards.
    /// </summary>
    public static class M2MainIslandSetupTool
    {
        public const string MainIslandScenePath = M0SceneSetupTool.ScenesDir + "/MainIsland.unity";

        [MenuItem("ContextIsles/M2/Build MainIsland Scene")]
        public static void BuildMainIslandScene()
        {
            CharacterBaseSO deepSeekSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.DeepSeekAssetPath);
            CharacterBaseSO claudeSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.ClaudeAssetPath);
            if (deepSeekSo == null || claudeSo == null)
            {
                M0SceneSetupTool.BuildM0AssetsAndScenes();
                deepSeekSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.DeepSeekAssetPath);
                claudeSo = AssetDatabase.LoadAssetAtPath<CharacterBaseSO>(M0SceneSetupTool.ClaudeAssetPath);
            }

            Material campStoneMat = CreateOrUpdateMat("M2_CampStone", new Color(0.76f, 0.78f, 0.82f, 1f));
            Material meadowMat = CreateOrUpdateMat("M2_MeadowGrass", new Color(0.36f, 0.68f, 0.44f, 1f));
            Material ruinsMat = CreateOrUpdateMat("M2_DataRuins", new Color(0.46f, 0.50f, 0.60f, 1f));
            Material summitMat = CreateOrUpdateMat("M2_SummitAltar", new Color(0.30f, 0.34f, 0.46f, 1f));
            Material bridgeGlowMat = CreateOrUpdateMat("M2_HardLightBridge", new Color(0.24f, 0.84f, 1.0f, 1f));
            Material accentGoldMat = CreateOrUpdateMat("M2_GoldAccent", new Color(1.0f, 0.72f, 0.22f, 1f));
            Material telegraphTransMat = CreateOrUpdateTransparentMat("M2_TelegraphTransparent", new Color(1.0f, 0.78f, 0.10f, 0.20f));
            Material pillarMat = AssetDatabase.LoadAssetAtPath<Material>(M0SceneSetupTool.MaterialsDir + "/M0_Platform.mat");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.80f, 0.98f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.72f, 0.78f, 0.86f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.42f, 0.48f, 1f);

            GameObject lightGo = new GameObject("Directional Light");
            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.25f;
            sun.color = new Color(1.0f, 0.96f, 0.90f);
            sun.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(46f, -32f, 0f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.46f, 0.72f, 0.96f, 1f);
            camGo.AddComponent<AudioListener>();

            // === Floating Island Multi-Elevation Terrain (all ramps <= 26.6 deg for smooth walking) ===
            GameObject world = new GameObject("FloatingIslandGeometry");
            // 1. Camp Plateau (+8m)
            CreateBlock(world.transform, "CampPlateau", new Vector3(0f, 7.5f, -34f), new Vector3(24f, 1f, 22f), campStoneMat);
            // 2. Meadow Clearing (0m)
            CreateBlock(world.transform, "MeadowClearing", new Vector3(0f, -0.5f, -2f), new Vector3(36f, 1f, 26f), meadowMat);
            // Ramp: Camp (+8m, z=-23) down to Meadow (0m, z=-7) -> 26.6 deg
            CreateRamp(world.transform, "Ramp_CampToMeadow", new Vector3(9f, 8.0f, -23f), new Vector3(9f, 0.0f, -7f), 5.6f, campStoneMat);

            // 3. Data Ruins (+4m)
            CreateBlock(world.transform, "DataRuinsPlateau", new Vector3(-26f, 3.5f, 16f), new Vector3(22f, 1f, 22f), ruinsMat);
            CreateBlock(world.transform, "RuinsPillar_A", new Vector3(-32f, 6.5f, 12f), new Vector3(2.2f, 5f, 2.2f), ruinsMat);
            CreateBlock(world.transform, "RuinsPillar_B", new Vector3(-20f, 6.5f, 20f), new Vector3(2.2f, 5f, 2.2f), ruinsMat);
            // Ramp: Meadow (0m) to Ruins (+4m) -> 23.0 deg
            CreateRamp(world.transform, "Ramp_MeadowToRuins", new Vector3(-14f, 0.0f, 4f), new Vector3(-19f, 4.0f, 12f), 5.6f, ruinsMat);

            // 4. Tower Shrine Plaza (+9m)
            CreateBlock(world.transform, "TowerShrinePlaza", new Vector3(0f, 8.5f, 22f), new Vector3(16f, 1f, 16f), campStoneMat);
            // Ramp: Ruins (+4m) to Tower (+9m) -> 26.6 deg
            CreateRamp(world.transform, "Ramp_RuinsToTower", new Vector3(-17f, 4.0f, 22f), new Vector3(-7f, 9.0f, 22f), 5.6f, ruinsMat);

            // Broken Bridge vs Repaired Glowing Shortcut Bridge (Camp z=-23 -> Tower z=14, 1.5 deg)
            GameObject brokenBridge = new GameObject("BrokenBridgeDebris");
            brokenBridge.transform.SetParent(world.transform, false);
            CreateBlock(brokenBridge.transform, "BrokenStub_South", new Vector3(0f, 7.7f, -21.5f), new Vector3(5f, 0.6f, 4f), ruinsMat);
            CreateBlock(brokenBridge.transform, "BrokenStub_North", new Vector3(0f, 8.7f, 12.5f), new Vector3(5f, 0.6f, 4f), ruinsMat);

            GameObject repairedBridge = new GameObject("RepairedHardLightBridge");
            repairedBridge.transform.SetParent(world.transform, false);
            repairedBridge.transform.position = new Vector3(0f, 8.5f, -4.5f);
            CreateRamp(repairedBridge.transform, "HardLightDeck", new Vector3(0f, 8.0f, -23.5f), new Vector3(0f, 9.0f, 14.5f), 5.4f, bridgeGlowMat);
            repairedBridge.SetActive(false);

            // 5. Summit Boss Altar (+14m, 32m x 32m with 2 CombatCover pillars)
            CreateBlock(world.transform, "SummitBossPlaza", new Vector3(0f, 13.5f, 56f), new Vector3(32f, 1f, 32f), summitMat);
            // Ramp: Tower (+9m, z=29.5) to Summit (+14m, z=41) -> 23.5 deg
            CreateRamp(world.transform, "Ramp_TowerToSummit", new Vector3(0f, 9.0f, 29.5f), new Vector3(0f, 14.0f, 41.0f), 6.2f, summitMat);
            CreateBlock(world.transform, "SummitCover_Left", new Vector3(-7.5f, 15.8f, 53f), new Vector3(2.4f, 3.6f, 2.4f), pillarMat).AddComponent<CombatCover>();
            CreateBlock(world.transform, "SummitCover_Right", new Vector3(7.5f, 15.8f, 53f), new Vector3(2.4f, 3.6f, 2.4f), pillarMat).AddComponent<CombatCover>();

            // === Camp Landmarks & Interactables ===
            CreateBlock(world.transform, "CampfireTerminal", new Vector3(0f, 8.6f, -33f), new Vector3(1.2f, 1.2f, 1.2f), accentGoldMat);
            IslandWorldInteractable tideAnchor = CreateInteractable(
                world.transform, "TideAnchor", new Vector3(-4.5f, 9.2f, -30f), new Vector3(1.1f, 2.4f, 1.1f),
                bridgeGlowMat, WorldInteractableKind.TideAnchor, "tide_anchor", "[F] 开启算力潮汐出征", 3.8f);

            IslandWorldInteractable towerShrine = CreateInteractable(
                world.transform, "TowerModShrine", new Vector3(0f, 10.0f, 22f), new Vector3(1.4f, 2.0f, 1.4f),
                accentGoldMat, WorldInteractableKind.TowerModShrine, "tower_shrine", "[F] 领取塔前保底插件（三选一）", 3.8f);
            towerShrine.gameObject.SetActive(false);

            IslandWorldInteractable shard1 = CreateInteractable(
                world.transform, "Shard_MeadowOverlook", new Vector3(-13f, 1.1f, -10f), new Vector3(0.6f, 1.2f, 0.6f),
                bridgeGlowMat, WorldInteractableKind.ComputeShard, "shard_meadow_01", "[F] 收集隐藏算力碎片 (+15 结晶)", 3.2f);
            IslandWorldInteractable shard2 = CreateInteractable(
                world.transform, "Shard_RuinsArch", new Vector3(-32f, 5.1f, 22f), new Vector3(0.6f, 1.2f, 0.6f),
                bridgeGlowMat, WorldInteractableKind.ComputeShard, "shard_ruins_01", "[F] 收集隐藏算力碎片 (+15 结晶)", 3.2f);

            GameObject victoryMonument = CreateBlock(world.transform, "OOMVictoryMonument", new Vector3(5.5f, 9.8f, -35.5f), new Vector3(1.4f, 3.6f, 1.4f), accentGoldMat);
            victoryMonument.SetActive(false);

            // Spawn Anchors
            Transform campSpawn = CreateAnchor(world.transform, "Anchor_CampSpawn", new Vector3(0f, 8.08f, -37f));
            Transform meadowSpawn = CreateAnchor(world.transform, "Anchor_MeadowNode", new Vector3(0f, 0.05f, -2f));
            Transform ruinsSpawn = CreateAnchor(world.transform, "Anchor_RuinsNode", new Vector3(-26f, 4.05f, 16f));

            // === Player Root ===
            GameObject player = new GameObject("PlayerRoot");
            player.transform.position = campSpawn.position;
            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = deepSeekSo.TargetHeightMeters;
            cc.radius = 0.28f;
            cc.center = new Vector3(0f, deepSeekSo.TargetHeightMeters * 0.5f, 0f);
            cc.slopeLimit = 50f;
            cc.stepOffset = 0.45f;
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

            // === Camp Partner NPC ===
            GameObject npcRoot = new GameObject("CampPartnerNpc");
            npcRoot.transform.position = new Vector3(3.0f, 8.05f, -32.5f);
            GameObject npcVisual = new GameObject("NpcVisualAnchor");
            npcVisual.transform.SetParent(npcRoot.transform, false);
            CharacterAvatarSpawner npcSpawner = npcRoot.AddComponent<CharacterAvatarSpawner>();
            npcSpawner.ConfigureForEditor(claudeSo, npcVisual.transform, true);
            npcRoot.AddComponent<CharacterLocomotionAnimator>();
            CampPartnerNpc campNpc = npcRoot.AddComponent<CampPartnerNpc>();
            campNpc.ConfigureForEditor(switcher, npcSpawner, deepSeekSo, claudeSo, player.transform);
            IslandWorldInteractable campNpcInteract = npcRoot.AddComponent<IslandWorldInteractable>();
            campNpcInteract.ConfigureForEditor(WorldInteractableKind.CampPartnerNpc, "camp_partner", "[F] 与营地 AI 娘聊天", 3.6f);

            // === Systems + Boss + Controllers ===
            GameObject systems = new GameObject("Systems");
            TimeScaleManager timeScale = systems.AddComponent<TimeScaleManager>();
            CombatEventBus eventBus = systems.AddComponent<CombatEventBus>();
            systems.AddComponent<DevSceneHotSwap>();
            systems.AddComponent<MainIslandVerificationHarness>();
            CombatAudioCuePlayer audioCues = systems.AddComponent<CombatAudioCuePlayer>();

            BossHallucinationController boss = CreateSummitBoss(eventBus, player.transform, accentGoldMat, telegraphTransMat);

            SimpleOrbitCameraRig orbitRig = camGo.AddComponent<SimpleOrbitCameraRig>();
            orbitRig.SetTargetForEditor(player.transform, 0f, 17f, 5.0f);
            orbitRig.ConfigureCombatCameraForEditor(boss.transform, lockCursorOnLeftClick: false, lockCursorOnStart: true);

            CombatEncounterController encounter = systems.AddComponent<CombatEncounterController>();
            encounter.ConfigureForEditor(eventBus, timeScale, mover, switcher, spawner, loco, orbitRig, boss, sandboxAutoResetOnStart: false);
            audioCues.ConfigureForEditor(eventBus, encounter);

            CombatHudController combatHud = systems.AddComponent<CombatHudController>();
            combatHud.ConfigureForEditor(eventBus, encounter);

            MainIslandExpeditionController expedition = systems.AddComponent<MainIslandExpeditionController>();
            expedition.ConfigureForEditor(
                encounter, eventBus, combatHud, timeScale, mover, orbitRig, cam, sun, boss, campNpc,
                brokenBridge, repairedBridge, victoryMonument,
                tideAnchor, campNpcInteract, towerShrine, new[] { shard1, shard2 },
                campSpawn, meadowSpawn, ruinsSpawn);

            ExpeditionHudOverlay expeditionHud = systems.AddComponent<ExpeditionHudOverlay>();
            expeditionHud.ConfigureForEditor(expedition, player.transform);

            EditorSceneManager.SaveScene(scene, MainIslandScenePath);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainIslandScenePath, true),
                new EditorBuildSettingsScene(M1CombatSandboxSetupTool.CombatSandboxScenePath, true),
                new EditorBuildSettingsScene(M0SceneSetupTool.PlaygroundScenePath, true),
                new EditorBuildSettingsScene(M0SceneSetupTool.CalibrationScenePath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ContextIsles M2] MainIsland floating-island scene built and registered in Build Settings.");
        }

        private static BossHallucinationController CreateSummitBoss(
            CombatEventBus eventBus, Transform playerTransform, Material pipMat, Material telegraphTransMat)
        {
            GameObject bossGo = new GameObject("Boss_OOMConstruct");
            bossGo.transform.position = new Vector3(0f, 14.0f, 60f);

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
                float a = i * 90f * Mathf.Deg2Rad;
                GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shard.name = $"OrbitShard_{i}";
                CombatVfxPrimitives.DestroyCollider(shard);
                shard.transform.SetParent(orbitRing.transform, false);
                shard.transform.localPosition = new Vector3(Mathf.Cos(a) * 1.9f, 0f, Mathf.Sin(a) * 1.9f);
                shard.transform.localScale = new Vector3(0.35f, 0.9f, 0.35f);
                AssignMat(shard, pipMat);
            }

            GameObject telegraphRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            telegraphRing.name = "TelegraphRing";
            CombatVfxPrimitives.DestroyCollider(telegraphRing);
            telegraphRing.transform.SetParent(bossGo.transform, false);
            telegraphRing.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            telegraphRing.transform.localScale = new Vector3(10f, 0.02f, 10f);
            Renderer telegraphRenderer = telegraphRing.GetComponent<Renderer>();
            AssignMat(telegraphRing, telegraphTransMat);

            Transform[] pips = new Transform[6];
            for (int i = 0; i < 6; i++)
            {
                float a = (i / 6f) * Mathf.PI * 2f;
                GameObject pip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                pip.name = $"MarkPip_{i + 1}";
                CombatVfxPrimitives.DestroyCollider(pip);
                pip.transform.SetParent(bossGo.transform, false);
                pip.transform.localPosition = new Vector3(Mathf.Cos(a) * 1.15f, 3.35f, Mathf.Sin(a) * 1.15f);
                pip.transform.localScale = Vector3.one * 0.24f;
                AssignMat(pip, pipMat);
                pip.SetActive(false);
                pips[i] = pip.transform;
            }

            BossHallucinationController boss = bossGo.AddComponent<BossHallucinationController>();
            boss.ConfigureForEditor(eventBus, playerTransform, coreRenderer, telegraphRenderer, orbitRing.transform, pips);
            boss.ConfigureArenaForEditor(new Vector3(0f, 14f, 56f), 14.5f, 11.0f);
            return boss;
        }

        private static GameObject CreateBlock(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            AssignMat(go, mat);
            return go;
        }

        private static GameObject CreateRamp(Transform parent, string name, Vector3 startTop, Vector3 endTop, float width, Material mat)
        {
            Vector3 diff = endTop - startTop;
            float len = diff.magnitude + 0.8f;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = (startTop + endTop) * 0.5f + Vector3.down * 0.35f;
            go.transform.rotation = Quaternion.LookRotation(diff.normalized, Vector3.up);
            go.transform.localScale = new Vector3(width, 0.7f, len);
            AssignMat(go, mat);
            return go;
        }

        private static IslandWorldInteractable CreateInteractable(
            Transform parent, string name, Vector3 pos, Vector3 scale, Material mat,
            WorldInteractableKind kind, string id, string prompt, float radius)
        {
            GameObject go = CreateBlock(parent, name, pos, scale, mat);
            IslandWorldInteractable inter = go.AddComponent<IslandWorldInteractable>();
            inter.ConfigureForEditor(kind, id, prompt, radius);
            return inter;
        }

        private static Transform CreateAnchor(Transform parent, string name, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go.transform;
        }

        private static Material CreateOrUpdateMat(string name, Color color)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateTransparentMat(string name, Color color)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            mat.SetOverrideTag("RenderType", "Transparent");
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void AssignMat(GameObject go, Material mat)
        {
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }
    }
}
