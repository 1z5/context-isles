using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Cinematics;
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

        public static void BuildMainIslandSceneBatch() => BuildMainIslandScene();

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

            M3IslandEnvironmentBuilder.Palette pal = M3IslandEnvironmentBuilder.EnsurePalette();
            Material campStoneMat = pal.CampStone;
            Material meadowMat = pal.MeadowGrass;
            Material ruinsMat = pal.DataRuins;
            Material summitMat = pal.SummitAltar;
            Material bridgeGlowMat = pal.HoloCyan;
            Material accentGoldMat = pal.HoloGold;
            Material telegraphTransMat = pal.TelegraphTransparent;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.84f, 1.00f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.82f, 0.86f, 0.90f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.44f, 0.50f, 0.54f, 1f);

            GameObject lightGo = new GameObject("Directional Light");
            Light sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.32f;
            sun.color = new Color(1.0f, 0.95f, 0.86f);
            sun.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(44f, -34f, 0f);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 360f;
            camGo.AddComponent<AudioListener>();
            M3IslandEnvironmentBuilder.ConfigureCameraAndPostProcess(cam, pal);

            // === Floating Island Multi-Elevation Terrain (all ramps <= 26.6 deg for smooth walking) ===
            GameObject world = new GameObject("FloatingIslandGeometry");
            // 1. Camp Plateau (+8m)
            CreateBlock(world.transform, "CampPlateau", new Vector3(0f, 7.5f, -34f), new Vector3(24f, 1f, 22f), campStoneMat);
            // 2. Meadow Clearing (0m, extended west to -19.5 so all lanes of Ramp_MeadowToRuins start cleanly)
            CreateBlock(world.transform, "MeadowClearing", new Vector3(-0.75f, -0.5f, -2f), new Vector3(37.5f, 1f, 26f), meadowMat);
            // Ramp: Camp (+8m, z=-23) down to Meadow (0m, z=-7) -> 26.6 deg
            CreateRamp(world.transform, "Ramp_CampToMeadow", new Vector3(9f, 8.0f, -23f), new Vector3(9f, 0.0f, -7f), 5.6f, campStoneMat);

            // 3. Data Ruins (+4m, extended east to -13.5 so all lanes ±2m of Ramp_MeadowToRuins land flush with zero overhang)
            CreateBlock(world.transform, "DataRuinsPlateau", new Vector3(-25.25f, 3.5f, 16f), new Vector3(23.5f, 1f, 22f), ruinsMat);
            CreateBlock(world.transform, "RuinsPillar_A", new Vector3(-32f, 6.5f, 12f), new Vector3(2.2f, 5f, 2.2f), ruinsMat);
            CreateBlock(world.transform, "RuinsPillar_B", new Vector3(-20f, 6.5f, 20f), new Vector3(2.2f, 5f, 2.2f), ruinsMat);
            // Ramp: Meadow (0m, z=-5.25) to Ruins (+4m, z=4.95) -> flush with DataRuins south edge z=5.0
            CreateRamp(world.transform, "Ramp_MeadowToRuins", new Vector3(-16.5f, 0.0f, -5.25f), new Vector3(-16.5f, 4.0f, 4.95f), 5.6f, ruinsMat);

            // 4. Tower Shrine Plaza (+9m)
            CreateBlock(world.transform, "TowerShrinePlaza", new Vector3(0f, 8.5f, 22f), new Vector3(16f, 1f, 16f), campStoneMat);
            // Ramp: Ruins (+4m, x=-17) to Tower (+9m, x=-8.1) -> flush with Tower west edge x=-8.0
            CreateRamp(world.transform, "Ramp_RuinsToTower", new Vector3(-17f, 4.0f, 22f), new Vector3(-8.1f, 9.0f, 22f), 5.6f, ruinsMat);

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

            // 5. Summit Boss Altar (+14m, 32m x 32m with 2 sculpted CombatCover pillars)
            CreateBlock(world.transform, "SummitBossPlaza", new Vector3(0f, 13.5f, 56f), new Vector3(32f, 1f, 32f), summitMat);
            // Ramp: Tower (+9m, z=29.5) to Summit (+14m, z=39.9) -> flush with Summit south edge z=40.0
            CreateRamp(world.transform, "Ramp_TowerToSummit", new Vector3(0f, 9.0f, 29.5f), new Vector3(0f, 14.0f, 39.9f), 6.2f, summitMat);
            M3IslandEnvironmentBuilder.BuildSculptedCoverPillar(world.transform, "SummitCover_Left", new Vector3(-7.5f, 15.8f, 53f), pal);
            M3IslandEnvironmentBuilder.BuildSculptedCoverPillar(world.transform, "SummitCover_Right", new Vector3(7.5f, 15.8f, 53f), pal);

            // === M3a Floating-Island Environment Details (underspires, sky-sea, trees, wildflowers, ruins, sky motes) ===
            M3IslandEnvironmentBuilder.DecorateFloatingIslandWorld(world.transform, pal);

            // === Camp Landmarks & Interactables ===
            M3IslandEnvironmentBuilder.BuildCampfireTerminal(world.transform, new Vector3(0f, 8.0f, -33f), pal);

            GameObject tideAnchorGo = M3IslandEnvironmentBuilder.BuildGlowingObelisk(world.transform, "TideAnchor", new Vector3(-4.5f, 8.0f, -30f), bridgeGlowMat, pal.TrimStone);
            IslandWorldInteractable tideAnchor = tideAnchorGo.AddComponent<IslandWorldInteractable>();
            tideAnchor.ConfigureForEditor(WorldInteractableKind.TideAnchor, "tide_anchor", "[F] 开启算力潮汐冒险（可选）", 3.8f);

            GameObject towerShrineGo = M3IslandEnvironmentBuilder.BuildGlowingObelisk(world.transform, "TowerModShrine", new Vector3(0f, 9.0f, 22f), accentGoldMat, pal.TrimStone);
            IslandWorldInteractable towerShrine = towerShrineGo.AddComponent<IslandWorldInteractable>();
            towerShrine.ConfigureForEditor(WorldInteractableKind.TowerModShrine, "tower_shrine", "[F] 领取塔前保底插件（三选一）", 3.8f);
            towerShrine.gameObject.SetActive(false);

            IslandWorldInteractable shard1 = CreateInteractable(
                world.transform, "Shard_MeadowOverlook", new Vector3(-13f, 1.1f, -10f), new Vector3(0.6f, 1.2f, 0.6f),
                bridgeGlowMat, WorldInteractableKind.ComputeShard, "shard_meadow_01", "[F] 收集隐藏算力碎片 (+15 结晶)", 3.2f);
            shard1.gameObject.AddComponent<FloatingAccentMotion>().Configure(55f, 0.22f, 2.2f);
            IslandWorldInteractable shard2 = CreateInteractable(
                world.transform, "Shard_RuinsArch", new Vector3(-32f, 5.1f, 22f), new Vector3(0.6f, 1.2f, 0.6f),
                bridgeGlowMat, WorldInteractableKind.ComputeShard, "shard_ruins_01", "[F] 收集隐藏算力碎片 (+15 结晶)", 3.2f);
            shard2.gameObject.AddComponent<FloatingAccentMotion>().Configure(55f, 0.22f, 2.2f);

            GameObject victoryMonument = M3IslandEnvironmentBuilder.BuildGlowingObelisk(world.transform, "OOMVictoryMonument", new Vector3(5.5f, 8.0f, -35.5f), accentGoldMat, pal.TrimStone);
            victoryMonument.transform.localScale = Vector3.one * 1.35f;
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
            StylizedVisualLibrarySO visLib = M39StylizedAssetBinder.EnsureVisualLibrary();

            CharacterLocomotionAnimator loco = player.AddComponent<CharacterLocomotionAnimator>();
            player.AddComponent<CharacterWeaponRig>();
            CharacterExpressionController playerExpression = player.AddComponent<CharacterExpressionController>();

            // Legacy CampPartnerNpc GameObject removed in Phase C1a (replaced by DailyResidents/Resident_DeepSeek & Resident_Claude).
            // CampPartnerNpc.cs itself stays intact so frozen diagnostics keep compiling cleanly.

            // === Systems + Boss + Controllers ===
            GameObject systems = new GameObject("Systems");
            TimeScaleManager timeScale = systems.AddComponent<TimeScaleManager>();
            CombatEventBus eventBus = systems.AddComponent<CombatEventBus>();
            playerExpression.ConfigureEventBusForEditor(eventBus);
            systems.AddComponent<DevSceneHotSwap>();
            systems.AddComponent<MainIslandVerificationHarness>();
            CombatAudioCuePlayer audioCues = systems.AddComponent<CombatAudioCuePlayer>();
            IslandAtmosphereController atmosphere = systems.AddComponent<IslandAtmosphereController>();
            atmosphere.ConfigureForEditor(pal.SkyboxAurora, sun, cam);
            IslandAudioDirector audioDirector = systems.AddComponent<IslandAudioDirector>();
            ConfigureDailyAudioAssets(audioDirector);

            BossHallucinationController boss = CreateSummitBoss(eventBus, player.transform, accentGoldMat, telegraphTransMat, bridgeGlowMat);

            SimpleOrbitCameraRig orbitRig = camGo.AddComponent<SimpleOrbitCameraRig>();
            orbitRig.SetTargetForEditor(player.transform, 0f, 17f, 5.0f);
            orbitRig.ConfigureCombatCameraForEditor(boss.transform, lockCursorOnLeftClick: false, lockCursorOnStart: true);

            BurstCinematicDirector burstCinematic = M3bBurstCinematicSetupTool.AttachToScene(systems, cam, orbitRig, timeScale);

            CombatEncounterController encounter = systems.AddComponent<CombatEncounterController>();
            encounter.ConfigureForEditor(eventBus, timeScale, mover, switcher, spawner, loco, orbitRig, boss, sandboxAutoResetOnStart: false, burstCinematic: burstCinematic, visualLibrary: visLib);
            audioCues.ConfigureForEditor(eventBus, encounter);

            CombatHudController combatHud = systems.AddComponent<CombatHudController>();
            combatHud.ConfigureForEditor(eventBus, encounter);

            MainIslandExpeditionController expedition = systems.AddComponent<MainIslandExpeditionController>();
            expedition.ConfigureForEditor(
                encounter, eventBus, combatHud, timeScale, mover, orbitRig, cam, sun, boss, null,
                brokenBridge, repairedBridge, victoryMonument,
                tideAnchor, null, towerShrine, new[] { shard1, shard2 },
                campSpawn, meadowSpawn, ruinsSpawn, atmosphere, audioDirector);

            ExpeditionHudOverlay expeditionHud = systems.AddComponent<ExpeditionHudOverlay>();
            expeditionHud.ConfigureForEditor(expedition, player.transform);

            M4CompanionSceneSetupTool.AttachToScene(
                systems, cam, orbitRig, eventBus, combatHud, expedition, switcher, deepSeekSo, claudeSo, visLib, atmosphere, audioDirector);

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
            CombatEventBus eventBus, Transform playerTransform, Material pipMat, Material telegraphTransMat, Material haloMat)
        {
            GameObject bossGo = new GameObject("Boss_OOMConstruct");
            bossGo.transform.position = new Vector3(0f, 14.0f, 60f);

            GameObject core = M39StylizedAssetBinder.CreateStylizedProp(
                bossGo.transform, "Boss_OOMConstruct_Core.fbx", "BossCore", new Vector3(0f, 2.10f, 0f), Quaternion.identity, Vector3.one * 1.18f, null, PrimitiveType.Cube, new Vector3(1.65f, 1.65f, 1.65f));
            BoxCollider coreCol = core.AddComponent<BoxCollider>();
            coreCol.size = new Vector3(1.6f, 2.2f, 1.6f);
            Renderer coreRenderer = core.GetComponent<Renderer>();

            GameObject halo = M39StylizedAssetBinder.CreateStylizedProp(
                bossGo.transform, "Boss_OOMConstruct_Ring.fbx", "BossCrownHalo", new Vector3(0f, 3.65f, 0f), Quaternion.Euler(14f, 0f, 0f), Vector3.one * 1.10f, haloMat, PrimitiveType.Cylinder, new Vector3(2.8f, 0.06f, 2.8f));
            halo.AddComponent<FloatingAccentMotion>().Configure(38f, 0.08f, 1.8f);

            GameObject orbitRing = new GameObject("OrbitRing");
            orbitRing.transform.SetParent(bossGo.transform, false);
            orbitRing.transform.localPosition = new Vector3(0f, 2.10f, 0f);
            M39StylizedAssetBinder.CreateStylizedProp(
                orbitRing.transform, "Boss_OOMConstruct_Ring.fbx", "BossArmillaryInner", Vector3.zero, Quaternion.Euler(58f, 0f, 24f), Vector3.one * 1.25f, pipMat);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                M39StylizedAssetBinder.CreateStylizedProp(
                    orbitRing.transform,
                    "Boss_OOMConstruct_Shard.fbx",
                    $"OrbitShard_{i}",
                    new Vector3(Mathf.Cos(a) * 2.45f, (i % 2 == 0 ? 0.28f : -0.28f), Mathf.Sin(a) * 2.45f),
                    Quaternion.Euler(18f, i * 60f, 14f),
                    Vector3.one * 1.20f,
                    i % 2 == 0 ? pipMat : haloMat,
                    PrimitiveType.Cube,
                    new Vector3(0.36f, 1.25f, 0.36f));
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
            boss.ConfigureStatsForEditor(5400, 260f);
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

        private static void AssignMat(GameObject go, Material mat)
        {
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private static void ConfigureDailyAudioAssets(IslandAudioDirector audioDirector)
        {
            if (audioDirector == null) return;
            const string rpg = QuaterniusDailyAnimSetupTool.RpgAudioDir;
            const string imp = QuaterniusDailyAnimSetupTool.ImpactSoundsDir;
            const string ui = "Assets/AssetsFree/ThirdParty/Kenney/InterfaceSounds";

            AudioClip breeze = AssetDatabase.LoadAssetAtPath<AudioClip>(QuaterniusDailyAnimSetupTool.AmbientAudioPath);
            AudioClip bookOpen = AssetDatabase.LoadAssetAtPath<AudioClip>(rpg + "/bookOpen.ogg");
            AudioClip bookClose = AssetDatabase.LoadAssetAtPath<AudioClip>(rpg + "/bookClose.ogg");
            AudioClip[] bookFlips = LoadClips(rpg + "/bookFlip1.ogg", rpg + "/bookFlip2.ogg", rpg + "/bookFlip3.ogg");
            AudioClip[] cloth = LoadClips(rpg + "/cloth1.ogg", rpg + "/cloth2.ogg", rpg + "/cloth3.ogg");
            AudioClip[] grassSteps = LoadClips(
                imp + "/footstep_grass_000.ogg", imp + "/footstep_grass_001.ogg",
                imp + "/footstep_grass_002.ogg", imp + "/footstep_grass_003.ogg", imp + "/footstep_grass_004.ogg");
            AudioClip[] stoneSteps = LoadClips(
                imp + "/footstep_concrete_000.ogg", imp + "/footstep_concrete_001.ogg",
                imp + "/footstep_concrete_002.ogg", imp + "/footstep_concrete_003.ogg", imp + "/footstep_concrete_004.ogg");
            AudioClip shutterA = AssetDatabase.LoadAssetAtPath<AudioClip>(ui + "/click_002.wav");
            AudioClip shutterB = AssetDatabase.LoadAssetAtPath<AudioClip>(ui + "/switch_001.wav");
            AudioClip softTick = AssetDatabase.LoadAssetAtPath<AudioClip>(ui + "/tick_001.wav");

            audioDirector.ConfigureDailyAudioForEditor(
                breeze, bookOpen, bookClose, bookFlips, cloth, grassSteps, stoneSteps, shutterA, shutterB, softTick);
        }

        private static AudioClip[] LoadClips(params string[] paths)
        {
            var list = new System.Collections.Generic.List<AudioClip>(paths.Length);
            for (int i = 0; i < paths.Length; i++)
            {
                AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
                if (c != null) list.Add(c);
            }

            return list.ToArray();
        }
    }
}
