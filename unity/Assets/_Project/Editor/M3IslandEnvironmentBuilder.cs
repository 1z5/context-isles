using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ContextIsles.Editor
{
    /// <summary>
    /// M3a de-grayboxing environment builder for MainIsland:
    /// creates stylized anime URP materials (skybox+aurora, world-space grass/stone/cliff, water, hologram runes),
    /// floating-island rock underspires, sky-sea water, stylized anime trees, wildflowers, ruins arches,
    /// lanterns, sculpted cover pillars, glowing landmarks, and HDR Bloom + ACES post-processing volume.
    /// All assets live in public Assets/_Project/ (zero restricted dependencies).
    /// </summary>
    public static class M3IslandEnvironmentBuilder
    {
        public struct Palette
        {
            public Material SkyboxAurora;
            public Material CampStone;
            public Material MeadowGrass;
            public Material DataRuins;
            public Material SummitAltar;
            public Material CliffRock;
            public Material TrimStone;
            public Material TreeTrunk;
            public Material FoliageEmerald;
            public Material FoliageMint;
            public Material FoliageSakura;
            public Material CloudSeaWater;
            public Material CampPoolWater;
            public Material HoloCyan;
            public Material HoloGold;
            public Material LanternWarm;
            public Material TelegraphTransparent;
        }

        public static Palette EnsurePalette()
        {
            var p = new Palette
            {
                SkyboxAurora = CreateOrUpdateCustomMat("M3_AnimeSkyAurora", "ContextIsles/AnimeSkyAurora", m =>
                {
                    m.SetColor("_ZenithColor", new Color(0.15f, 0.45f, 0.90f, 1f));
                    m.SetColor("_HorizonColor", new Color(0.72f, 0.90f, 1.00f, 1f));
                    m.SetColor("_GroundColor", new Color(0.46f, 0.70f, 0.92f, 1f));
                    m.SetColor("_AuroraColorA", new Color(0.15f, 1.35f, 1.25f, 1f));
                    m.SetColor("_AuroraColorB", new Color(0.75f, 0.38f, 1.45f, 1f));
                    m.SetFloat("_AuroraIntensity", 0.14f);
                }),
                CampStone = CreateOrUpdateGroundMat("M3_CampStone",
                    new Color(0.84f, 0.79f, 0.70f, 1f), new Color(0.66f, 0.63f, 0.57f, 1f),
                    new Color(0.48f, 0.47f, 0.50f, 1f), new Color(0.30f, 0.31f, 0.36f, 1f),
                    tileStrength: 0.74f, tileScale: 0.52f, rimStrength: 0.22f),
                MeadowGrass = CreateOrUpdateGroundMat("M3_MeadowGrass",
                    new Color(0.52f, 0.78f, 0.30f, 1f), new Color(0.21f, 0.50f, 0.28f, 1f),
                    new Color(0.48f, 0.44f, 0.40f, 1f), new Color(0.29f, 0.28f, 0.32f, 1f),
                    tileStrength: 0.0f, tileScale: 0.5f, rimStrength: 0.26f),
                DataRuins = CreateOrUpdateGroundMat("M3_DataRuins",
                    new Color(0.56f, 0.60f, 0.68f, 1f), new Color(0.42f, 0.48f, 0.58f, 1f),
                    new Color(0.38f, 0.40f, 0.46f, 1f), new Color(0.24f, 0.26f, 0.32f, 1f),
                    tileStrength: 0.55f, tileScale: 0.35f, rimStrength: 0.26f),
                SummitAltar = CreateOrUpdateGroundMat("M3_SummitAltar",
                    new Color(0.36f, 0.40f, 0.56f, 1f), new Color(0.24f, 0.28f, 0.42f, 1f),
                    new Color(0.28f, 0.30f, 0.40f, 1f), new Color(0.16f, 0.18f, 0.28f, 1f),
                    tileStrength: 0.60f, tileScale: 0.32f, rimStrength: 0.32f),
                CliffRock = CreateOrUpdateGroundMat("M3_CliffRock",
                    new Color(0.52f, 0.50f, 0.48f, 1f), new Color(0.38f, 0.37f, 0.39f, 1f),
                    new Color(0.46f, 0.45f, 0.46f, 1f), new Color(0.28f, 0.29f, 0.34f, 1f),
                    tileStrength: 0.0f, tileScale: 0.5f, rimStrength: 0.16f),
                TrimStone = CreateOrUpdateGroundMat("M3_TrimStone",
                    new Color(0.76f, 0.74f, 0.70f, 1f), new Color(0.64f, 0.63f, 0.62f, 1f),
                    new Color(0.56f, 0.55f, 0.56f, 1f), new Color(0.40f, 0.40f, 0.44f, 1f),
                    tileStrength: 0.25f, tileScale: 0.8f, rimStrength: 0.22f),
                TreeTrunk = CreateOrUpdateLitMat("M3_TreeTrunk", new Color(0.42f, 0.28f, 0.19f, 1f), Color.black),
                FoliageEmerald = CreateOrUpdateGroundMat("M3_FoliageEmerald",
                    new Color(0.34f, 0.78f, 0.46f, 1f), new Color(0.18f, 0.58f, 0.38f, 1f),
                    new Color(0.20f, 0.56f, 0.36f, 1f), new Color(0.12f, 0.42f, 0.30f, 1f),
                    tileStrength: 0.0f, tileScale: 0.5f, rimStrength: 0.35f),
                FoliageMint = CreateOrUpdateGroundMat("M3_FoliageMint",
                    new Color(0.46f, 0.88f, 0.62f, 1f), new Color(0.26f, 0.70f, 0.52f, 1f),
                    new Color(0.28f, 0.68f, 0.50f, 1f), new Color(0.18f, 0.52f, 0.42f, 1f),
                    tileStrength: 0.0f, tileScale: 0.5f, rimStrength: 0.38f),
                FoliageSakura = CreateOrUpdateGroundMat("M3_FoliageSakura",
                    new Color(1.00f, 0.74f, 0.84f, 1f), new Color(0.94f, 0.54f, 0.70f, 1f),
                    new Color(0.92f, 0.56f, 0.72f, 1f), new Color(0.76f, 0.40f, 0.58f, 1f),
                    tileStrength: 0.0f, tileScale: 0.5f, rimStrength: 0.40f),
                CloudSeaWater = CreateOrUpdateCustomMat("M3_CloudSeaWater", "ContextIsles/StylizedWater", m =>
                {
                    m.SetColor("_ShallowColor", new Color(0.44f, 0.80f, 0.98f, 0.72f));
                    m.SetColor("_DeepColor", new Color(0.16f, 0.42f, 0.78f, 0.88f));
                    m.SetColor("_FoamColor", new Color(0.96f, 0.99f, 1.15f, 1f));
                    m.SetFloat("_WaveScale", 0.08f);
                    m.SetFloat("_WaveSpeed", 0.25f);
                }),
                CampPoolWater = CreateOrUpdateCustomMat("M3_CampPoolWater", "ContextIsles/StylizedWater", m =>
                {
                    m.SetColor("_ShallowColor", new Color(0.28f, 0.88f, 0.98f, 0.82f));
                    m.SetColor("_DeepColor", new Color(0.12f, 0.52f, 0.82f, 0.92f));
                    m.SetColor("_FoamColor", new Color(1.05f, 1.15f, 1.25f, 1f));
                    m.SetFloat("_WaveScale", 0.55f);
                    m.SetFloat("_WaveSpeed", 0.60f);
                }),
                HoloCyan = CreateOrUpdateCustomMat("M3_HoloCyan", "ContextIsles/HologramRunes", m =>
                {
                    m.SetColor("_BaseColor", new Color(0.20f, 1.30f, 1.85f, 0.82f));
                    m.SetColor("_RimColor", new Color(0.55f, 1.95f, 2.40f, 1f));
                    m.SetFloat("_ScanDensity", 6.0f);
                    m.SetFloat("_ScrollSpeed", 1.8f);
                }),
                HoloGold = CreateOrUpdateCustomMat("M3_HoloGold", "ContextIsles/HologramRunes", m =>
                {
                    m.SetColor("_BaseColor", new Color(1.75f, 1.18f, 0.22f, 0.88f));
                    m.SetColor("_RimColor", new Color(2.30f, 1.80f, 0.48f, 1f));
                    m.SetFloat("_ScanDensity", 7.0f);
                    m.SetFloat("_ScrollSpeed", 1.5f);
                }),
                LanternWarm = CreateOrUpdateLitMat("M3_LanternWarm", new Color(1.0f, 0.88f, 0.60f, 1f), new Color(2.2f, 1.55f, 0.65f, 1f)),
                TelegraphTransparent = CreateOrUpdateTransparentMat("M2_TelegraphTransparent", new Color(1.0f, 0.78f, 0.10f, 0.20f))
            };
            return p;
        }

        public static void ConfigureCameraAndPostProcess(Camera cam, Palette pal)
        {
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;
            cam.allowMSAA = true;

            UniversalAdditionalCameraData camData = cam.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.Medium;
            camData.stopNaN = true;

            RenderSettings.skybox = pal.SkyboxAurora;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0044f;

            string profilePath = M0SceneSetupTool.MaterialsDir + "/M3_MainIslandVolumeProfile.asset";
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, profilePath);
            }

            profile.components.Clear();

            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.06f);
            bloom.intensity.Override(0.34f);
            bloom.scatter.Override(0.62f);

            Tonemapping tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.Override(TonemappingMode.ACES);

            ColorAdjustments colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.Override(-0.04f);
            colorAdj.contrast.Override(10f);
            colorAdj.saturation.Override(16f);

            Vignette vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.14f);
            vig.smoothness.Override(0.48f);

            EditorUtility.SetDirty(profile);

            var volGo = new GameObject("GlobalPostProcessVolume");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = profile;
        }

        public static void DecorateFloatingIslandWorld(Transform worldRoot, Palette pal)
        {
            GameObject deco = new GameObject("M3_EnvironmentDetails");
            deco.transform.SetParent(worldRoot, false);

            // 1. Shimmering Sky-Sea far below the floating islands.
            GameObject sea = CreateNoCollider(deco.transform, PrimitiveType.Plane, "SkyCloudSea",
                new Vector3(0f, -18f, 12f), new Vector3(45f, 1f, 45f), pal.CloudSeaWater);
            sea.transform.rotation = Quaternion.identity;

            // 2. Tapered rocky under-spires beneath all 5 floating plateaus.
            BuildUnderSpire(deco.transform, "CampUnderSpire", new Vector3(0f, 7.0f, -34f), 22f, 20f, 11f, pal.CliffRock);
            BuildUnderSpire(deco.transform, "MeadowUnderSpire", new Vector3(0f, -1.0f, -2f), 34f, 24f, 12f, pal.CliffRock);
            BuildUnderSpire(deco.transform, "RuinsUnderSpire", new Vector3(-26f, 3.0f, 16f), 20f, 20f, 10f, pal.CliffRock);
            BuildUnderSpire(deco.transform, "TowerUnderSpire", new Vector3(0f, 8.0f, 22f), 14f, 14f, 11f, pal.CliffRock);
            BuildUnderSpire(deco.transform, "SummitUnderSpire", new Vector3(0f, 13.0f, 56f), 30f, 30f, 15f, pal.CliffRock);

            // 3. Distant floating decorative sky-islets framing the horizon cleanly.
            BuildSkyIslet(deco.transform, "SkyIslet_NW", new Vector3(-48f, 16f, 44f), 7f, pal);
            BuildSkyIslet(deco.transform, "SkyIslet_NE", new Vector3(40f, 20f, 38f), 8.5f, pal);
            BuildSkyIslet(deco.transform, "SkyIslet_E", new Vector3(44f, 8f, -10f), 6.5f, pal);
            BuildSkyIslet(deco.transform, "SkyIslet_W", new Vector3(-46f, 10f, -22f), 6.0f, pal);
            BuildSkyIslet(deco.transform, "SkyIslet_FarNorth", new Vector3(12f, 22f, 96f), 11f, pal);
            BuildSkyIslet(deco.transform, "SkyIslet_SouthWest", new Vector3(-30f, 13f, -54f), 5.5f, pal);

            // 4. Camp Plateau Architecture: perimeter trim, lanterns, crystal spring pool, anime sakura & emerald trees.
            BuildCampArchitecture(deco.transform, pal);

            // 5. Meadow Clearing: stepping stones, wildflowers, grass tufts, perimeter trees & rocks (keeping center open!).
            BuildMeadowScenery(deco.transform, pal);

            // 6. Data Ruins: ancient stone arch, fluted glowing pillars, floating rune crystals.
            BuildRuinsScenery(deco.transform, pal);

            // 7. Tower & Summit: corner glowing obelisks, altar trim pillars, ambient sky motes.
            BuildTowerAndSummitScenery(deco.transform, pal);
            CreateAmbientSkyMotes(deco.transform);
        }

        public static void BuildCampfireTerminal(Transform parent, Vector3 groundPos, Palette pal)
        {
            var root = new GameObject("CampfireTerminal");
            root.transform.SetParent(parent, false);
            root.transform.position = groundPos;

            CreateSolid(root.transform, PrimitiveType.Cylinder, "HearthBase", new Vector3(0f, 0.22f, 0f), new Vector3(2.3f, 0.22f, 2.3f), pal.TrimStone);
            CreateNoCollider(root.transform, PrimitiveType.Cylinder, "HearthInner", new Vector3(0f, 0.45f, 0f), new Vector3(1.5f, 0.14f, 1.5f), pal.SummitAltar);

            GameObject crystal = CreateNoCollider(root.transform, PrimitiveType.Cube, "CoreCrystal", new Vector3(0f, 1.38f, 0f), new Vector3(0.55f, 0.85f, 0.55f), pal.HoloGold);
            crystal.transform.localRotation = Quaternion.Euler(35f, 45f, 20f);
            crystal.AddComponent<FloatingAccentMotion>().Configure(48f, 0.14f, 2.0f);

            GameObject ring = CreateNoCollider(root.transform, PrimitiveType.Cylinder, "HoloHalo", new Vector3(0f, 1.35f, 0f), new Vector3(1.65f, 0.04f, 1.65f), pal.HoloCyan);
            ring.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            ring.AddComponent<FloatingAccentMotion>().Configure(-36f, 0.08f, 1.6f);

            GameObject lightGo = new GameObject("CampfireWarmLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.9f, 0f);
            Light pt = lightGo.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(1.0f, 0.78f, 0.42f, 1f);
            pt.intensity = 5.5f;
            pt.range = 13f;
        }

        public static GameObject BuildGlowingObelisk(Transform parent, string name, Vector3 groundPos, Material coreMat, Material stoneMat)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = groundPos;

            CreateSolid(root.transform, PrimitiveType.Cylinder, "Pedestal", new Vector3(0f, 0.25f, 0f), new Vector3(1.8f, 0.25f, 1.8f), stoneMat);
            GameObject spire = CreateNoCollider(root.transform, PrimitiveType.Cube, "CrystalSpire", new Vector3(0f, 1.75f, 0f), new Vector3(0.68f, 2.1f, 0.68f), coreMat);
            spire.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            spire.AddComponent<FloatingAccentMotion>().Configure(26f, 0.18f, 1.8f);

            GameObject halo = CreateNoCollider(root.transform, PrimitiveType.Cylinder, "OrbitRing", new Vector3(0f, 1.65f, 0f), new Vector3(1.8f, 0.05f, 1.8f), coreMat);
            halo.transform.localRotation = Quaternion.Euler(18f, 0f, -12f);
            halo.AddComponent<FloatingAccentMotion>().Configure(-52f, 0.06f, 2.2f);
            return root;
        }

        public static GameObject BuildSculptedCoverPillar(Transform parent, string name, Vector3 pos, Palette pal)
        {
            GameObject colliderHost = CreateSolid(parent, PrimitiveType.Cube, name, pos, new Vector3(2.4f, 3.6f, 2.4f), pal.TrimStone);
            colliderHost.AddComponent<CombatCover>();
            CreateNoCollider(colliderHost.transform, PrimitiveType.Cube, "BasePlinth", new Vector3(0f, -0.44f, 0f), new Vector3(1.18f, 0.14f, 1.18f), pal.SummitAltar);
            CreateNoCollider(colliderHost.transform, PrimitiveType.Cube, "TopCapital", new Vector3(0f, 0.45f, 0f), new Vector3(1.18f, 0.12f, 1.18f), pal.SummitAltar);
            CreateNoCollider(colliderHost.transform, PrimitiveType.Cube, "RuneBand", new Vector3(0f, 0.22f, 0f), new Vector3(1.06f, 0.08f, 1.06f), pal.HoloCyan);
            return colliderHost;
        }

        private static void BuildCampArchitecture(Transform parent, Palette pal)
        {
            // Perimeter stone curbs + glowing lanterns on Camp (+8m, z=-34, 24x22).
            CreateNoCollider(parent, PrimitiveType.Cube, "CampTrim_West", new Vector3(-11.7f, 8.22f, -34f), new Vector3(0.6f, 0.45f, 22f), pal.TrimStone);
            CreateNoCollider(parent, PrimitiveType.Cube, "CampTrim_South", new Vector3(0f, 8.22f, -44.7f), new Vector3(24f, 0.45f, 0.6f), pal.TrimStone);
            CreateNoCollider(parent, PrimitiveType.Cube, "CampTrim_East", new Vector3(11.7f, 8.22f, -34f), new Vector3(0.6f, 0.45f, 22f), pal.TrimStone);

            BuildLanternPost(parent, new Vector3(-9.5f, 8.0f, -25.5f), pal);
            BuildLanternPost(parent, new Vector3(5.2f, 8.0f, -25.5f), pal);
            BuildLanternPost(parent, new Vector3(-9.5f, 8.0f, -41.5f), pal);
            BuildLanternPost(parent, new Vector3(9.5f, 8.0f, -41.5f), pal);

            // Tranquil Camp Crystal Spring Pool on West side of Camp Plateau.
            CreateNoCollider(parent, PrimitiveType.Cylinder, "CampPoolBasin", new Vector3(-8.2f, 8.08f, -36.5f), new Vector3(5.2f, 0.14f, 4.4f), pal.TrimStone);
            CreateNoCollider(parent, PrimitiveType.Cylinder, "CampPoolWater", new Vector3(-8.2f, 8.15f, -36.5f), new Vector3(4.5f, 0.06f, 3.8f), pal.CampPoolWater);

            // M3.5/M3.6 Camp Hearth Plaza Mosaic + Rest Pavilion (placed South-East so Shot 01's SW camera is 100% clear!).
            CreateNoCollider(parent, PrimitiveType.Cylinder, "CampHearthOuterRing", new Vector3(0f, 8.015f, -33f), new Vector3(7.4f, 0.03f, 7.4f), pal.TrimStone);
            CreateNoCollider(parent, PrimitiveType.Cylinder, "CampHearthRing", new Vector3(0f, 8.03f, -33f), new Vector3(5.6f, 0.04f, 5.6f), pal.SummitAltar);
            CreateNoCollider(parent, PrimitiveType.Cylinder, "CampHearthGlowTrim", new Vector3(0f, 8.045f, -33f), new Vector3(4.3f, 0.02f, 4.3f), pal.HoloCyan);
            BuildCampRestPavilion(parent, new Vector3(6.8f, 8.0f, -40.8f), Quaternion.Euler(0f, -24f, 0f), pal);

            // Layered stone flowerbeds & lush foliage planters framing the Camp courtyard (breaking up flat stone expanse).
            BuildCampFlowerPlanter(parent, "CampPlanter_NE", new Vector3(7.2f, 8.0f, -35.2f), pal, sakuraAccent: true);
            BuildCampFlowerPlanter(parent, "CampPlanter_SW", new Vector3(-6.8f, 8.0f, -41.4f), pal, sakuraAccent: false);
            BuildCampFlowerPlanter(parent, "CampPlanter_NW", new Vector3(-7.6f, 8.0f, -27.2f), pal, sakuraAccent: true);
            BuildCampFlowerPlanter(parent, "CampPlanter_N", new Vector3(2.2f, 8.0f, -25.2f), pal, sakuraAccent: false);

            // M3.5 Distinct Landmark 1: Cyan Tide Departure Arch framing TideAnchor (-4.5, 8, -30).
            BuildLandmarkArch(parent, "TideDepartureArch", new Vector3(-4.5f, 8.0f, -30f), Quaternion.Euler(0f, 18f, 0f), 4.6f, 4.4f, pal.TrimStone, pal.HoloCyan);

            // M3.5 Distinct Landmark 2: Warm Meadow Trailhead Lantern Gate framing Ramp_CampToMeadow top (9, 8, -23.5).
            BuildLandmarkArch(parent, "MeadowTrailheadGate", new Vector3(9.0f, 8.0f, -23.5f), Quaternion.identity, 6.2f, 4.6f, pal.TreeTrunk, pal.LanternWarm);

            // Anime Sakura & Emerald Trees around Camp perimeter (never blocking spawns/ramps!).
            BuildAnimeTree(parent, new Vector3(-9.6f, 8.0f, -42.5f), 1.15f, pal.TreeTrunk, pal.FoliageSakura);
            BuildAnimeTree(parent, new Vector3(9.6f, 8.0f, -42.0f), 1.25f, pal.TreeTrunk, pal.FoliageEmerald);
            BuildAnimeTree(parent, new Vector3(10.2f, 8.0f, -31.0f), 0.95f, pal.TreeTrunk, pal.FoliageSakura);
            BuildAnimeTree(parent, new Vector3(-10.2f, 8.0f, -29.0f), 1.05f, pal.TreeTrunk, pal.FoliageMint);
        }

        private static void BuildCampFlowerPlanter(Transform parent, string name, Vector3 groundPos, Palette pal, bool sakuraAccent)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = groundPos;
            CreateNoCollider(root.transform, PrimitiveType.Cube, "StoneBorder", new Vector3(0f, 0.22f, 0f), new Vector3(3.2f, 0.44f, 1.8f), pal.TrimStone);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "GrassBed", new Vector3(0f, 0.42f, 0f), new Vector3(2.75f, 0.14f, 1.35f), pal.MeadowGrass);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "ShrubL", new Vector3(-0.75f, 0.72f, 0.1f), new Vector3(1.1f, 0.65f, 0.95f), pal.FoliageEmerald);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "ShrubR", new Vector3(0.65f, 0.68f, -0.1f), new Vector3(1.0f, 0.58f, 0.90f), pal.FoliageMint);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "BlossomA", new Vector3(-0.15f, 0.88f, 0.2f), Vector3.one * 0.46f, sakuraAccent ? pal.FoliageSakura : pal.HoloGold);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "BlossomB", new Vector3(0.85f, 0.82f, 0.18f), Vector3.one * 0.34f, sakuraAccent ? pal.HoloGold : pal.FoliageSakura);
        }

        private static void BuildCampRestPavilion(Transform parent, Vector3 groundPos, Quaternion rot, Palette pal)
        {
            var root = new GameObject("CampRestPavilion");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(groundPos, rot);

            CreateNoCollider(root.transform, PrimitiveType.Cube, "Deck", new Vector3(0f, 0.08f, 0f), new Vector3(5.2f, 0.16f, 3.6f), pal.TrimStone);
            Vector3[] posts =
            {
                new Vector3(-2.3f, 1.45f, -1.5f), new Vector3(2.3f, 1.45f, -1.5f),
                new Vector3(-2.3f, 1.45f, 1.5f), new Vector3(2.3f, 1.45f, 1.5f)
            };
            for (int i = 0; i < posts.Length; i++)
            {
                CreateNoCollider(root.transform, PrimitiveType.Cylinder, $"Post_{i}", posts[i], new Vector3(0.20f, 1.45f, 0.20f), pal.TreeTrunk);
            }

            CreateNoCollider(root.transform, PrimitiveType.Cube, "RoofBeamMain", new Vector3(0f, 2.95f, 0f), new Vector3(5.8f, 0.18f, 4.1f), pal.SummitAltar);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "RoofGlowTrim", new Vector3(0f, 3.06f, 0f), new Vector3(5.9f, 0.08f, 4.2f), pal.LanternWarm);
            // Cozy bench inside pavilion.
            CreateNoCollider(root.transform, PrimitiveType.Cube, "BenchSeat", new Vector3(0f, 0.56f, -0.5f), new Vector3(2.8f, 0.14f, 0.72f), pal.TreeTrunk);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "BenchBack", new Vector3(0f, 0.96f, -0.82f), new Vector3(2.8f, 0.62f, 0.12f), pal.TreeTrunk);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "BenchLegL", new Vector3(-1.1f, 0.30f, -0.5f), new Vector3(0.18f, 0.42f, 0.60f), pal.TrimStone);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "BenchLegR", new Vector3(1.1f, 0.30f, -0.5f), new Vector3(0.18f, 0.42f, 0.60f), pal.TrimStone);
        }

        private static void BuildLandmarkArch(Transform parent, string name, Vector3 baseCenter, Quaternion rot, float span, float height, Material pillarMat, Material glowMat)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(baseCenter, rot);
            float half = span * 0.5f;
            CreateNoCollider(root.transform, PrimitiveType.Cube, "PillarL", new Vector3(-half, height * 0.5f, 0f), new Vector3(0.55f, height, 0.55f), pillarMat);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "PillarR", new Vector3(half, height * 0.5f, 0f), new Vector3(0.55f, height, 0.55f), pillarMat);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "CrossBeam", new Vector3(0f, height + 0.15f, 0f), new Vector3(span + 1.4f, 0.52f, 0.72f), pillarMat);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "BeaconStrip", new Vector3(0f, height + 0.48f, 0f), new Vector3(span + 0.6f, 0.18f, 0.42f), glowMat);
        }

        private static void BuildMeadowScenery(Transform parent, Palette pal)
        {
            // Stepping stone trail from Camp ramp bottom (9,0,-7) through Meadow toward new Ramp_MeadowToRuins base (-16.5,0,-5.25).
            Vector3[] stones =
            {
                new Vector3(8.5f, 0.03f, -6.2f), new Vector3(5.5f, 0.03f, -5.8f), new Vector3(2.2f, 0.03f, -5.4f),
                new Vector3(-5.0f, 0.03f, -5.4f), new Vector3(-9.5f, 0.03f, -5.3f), new Vector3(-13.8f, 0.03f, -5.25f)
            };
            for (int i = 0; i < stones.Length; i++)
            {
                CreateNoCollider(parent, PrimitiveType.Cylinder, $"MeadowStepStone_{i}", stones[i], new Vector3(1.8f, 0.05f, 1.4f), pal.TrimStone);
            }

            // Perimeter trees & stylized rocks framing the Meadow Clearing (keeping center radius 8.5m unobstructed!).
            BuildAnimeTree(parent, new Vector3(15.0f, 0f, -12.0f), 1.28f, pal.TreeTrunk, pal.FoliageEmerald);
            BuildAnimeTree(parent, new Vector3(15.5f, 0f, 6.5f), 1.15f, pal.TreeTrunk, pal.FoliageMint);
            BuildAnimeTree(parent, new Vector3(-15.5f, 0f, -11.5f), 1.22f, pal.TreeTrunk, pal.FoliageSakura);
            BuildAnimeTree(parent, new Vector3(12.5f, 0f, 9.2f), 1.00f, pal.TreeTrunk, pal.FoliageEmerald);
            BuildAnimeTree(parent, new Vector3(-9.8f, 0f, 8.8f), 1.08f, pal.TreeTrunk, pal.FoliageSakura);
            BuildAnimeTree(parent, new Vector3(7.6f, 0f, -12.6f), 0.92f, pal.TreeTrunk, pal.FoliageMint);

            // Weathered mossy meadow boulders & low stone ruin accent breaking up horizon silhouette (non-colliding).
            Vector3[] rocks =
            {
                new Vector3(-7.8f, 0.25f, 5.2f), new Vector3(8.6f, 0.22f, 4.4f), new Vector3(-10.5f, 0.30f, -9.2f),
                new Vector3(11.4f, 0.28f, -3.2f), new Vector3(-3.2f, 0.22f, 8.2f), new Vector3(4.2f, 0.20f, 7.6f)
            };
            for (int i = 0; i < rocks.Length; i++)
            {
                GameObject rock = CreateNoCollider(parent, PrimitiveType.Sphere, $"MeadowBoulder_{i}", rocks[i],
                    new Vector3(1.6f + (i % 3) * 0.45f, 0.72f + (i % 2) * 0.26f, 1.35f + ((i + 1) % 3) * 0.35f), pal.CliffRock);
                rock.transform.localRotation = Quaternion.Euler(0f, i * 47f, 0f);
            }

            // Broken mossy stone ruin pillar on far-left meadow edge adding anime environmental storytelling.
            CreateNoCollider(parent, PrimitiveType.Cube, "MeadowRuinBase", new Vector3(-8.2f, 0.35f, 6.4f), new Vector3(3.4f, 0.70f, 1.4f), pal.DataRuins);
            CreateNoCollider(parent, PrimitiveType.Cube, "MeadowRuinColumn", new Vector3(-9.1f, 1.85f, 6.4f), new Vector3(0.95f, 3.0f, 0.95f), pal.TrimStone);
            CreateNoCollider(parent, PrimitiveType.Cube, "MeadowRuinRune", new Vector3(-9.1f, 2.55f, 6.4f), new Vector3(1.02f, 0.16f, 1.02f), pal.HoloCyan);

            // Rich scattered non-colliding grass bushes & wildflower patches across Meadow rings.
            Vector3[] tufts =
            {
                new Vector3(11.5f, 0.15f, -9.5f), new Vector3(13.2f, 0.15f, 2.5f), new Vector3(-12.2f, 0.15f, -6.5f),
                new Vector3(-11.0f, 0.15f, 8.2f), new Vector3(6.5f, 0.15f, 8.8f), new Vector3(-4.5f, 0.15f, -12.2f),
                new Vector3(-7.4f, 0.12f, -2.0f), new Vector3(7.8f, 0.12f, -1.5f), new Vector3(-6.2f, 0.12f, 4.6f),
                new Vector3(6.8f, 0.12f, 4.8f), new Vector3(-1.8f, 0.12f, 7.2f), new Vector3(2.8f, 0.12f, 6.8f),
                new Vector3(-9.2f, 0.12f, 2.4f), new Vector3(9.8f, 0.12f, -6.8f), new Vector3(-6.5f, 0.12f, -9.4f),
                new Vector3(4.5f, 0.12f, -9.8f)
            };
            for (int i = 0; i < tufts.Length; i++)
            {
                float s = i < 6 ? 1.35f : 0.92f;
                CreateNoCollider(parent, PrimitiveType.Sphere, $"GrassBush_{i}", tufts[i], new Vector3(s * 1.1f, s * 0.46f, s), i % 2 == 0 ? pal.FoliageMint : pal.FoliageEmerald);
                CreateNoCollider(parent, PrimitiveType.Sphere, $"Wildflower_{i}", tufts[i] + new Vector3(0.32f, 0.24f, 0.18f), Vector3.one * 0.24f, i % 3 == 0 ? pal.HoloGold : pal.FoliageSakura);
                if (i % 2 == 0)
                {
                    CreateNoCollider(parent, PrimitiveType.Sphere, $"WildflowerSub_{i}", tufts[i] + new Vector3(-0.28f, 0.20f, -0.16f), Vector3.one * 0.19f, pal.TrimStone);
                }
            }
        }

        private static void BuildRuinsScenery(Transform parent, Palette pal)
        {
            // Ruined stone arch overlooking Data Ruins (+4m, center -26, 16).
            CreateNoCollider(parent, PrimitiveType.Cube, "RuinsArchLintel", new Vector3(-26f, 9.3f, 24.5f), new Vector3(8.5f, 1.1f, 1.6f), pal.TrimStone);
            CreateNoCollider(parent, PrimitiveType.Cube, "RuinsArchLeft", new Vector3(-29.5f, 6.6f, 24.5f), new Vector3(1.5f, 5.2f, 1.5f), pal.DataRuins);
            CreateNoCollider(parent, PrimitiveType.Cube, "RuinsArchRight", new Vector3(-22.5f, 6.6f, 24.5f), new Vector3(1.5f, 5.2f, 1.5f), pal.DataRuins);
            CreateNoCollider(parent, PrimitiveType.Cube, "RuinsArchRune", new Vector3(-26f, 9.3f, 23.65f), new Vector3(5.6f, 0.26f, 0.14f), pal.HoloCyan);

            GameObject shard = CreateNoCollider(parent, PrimitiveType.Cube, "RuinsFloatingMonolith", new Vector3(-34f, 9.8f, 16f), new Vector3(0.9f, 2.4f, 0.9f), pal.HoloCyan);
            shard.transform.rotation = Quaternion.Euler(12f, 45f, 10f);
            shard.AddComponent<FloatingAccentMotion>().Configure(24f, 0.35f, 1.3f);
        }

        private static void BuildTowerAndSummitScenery(Transform parent, Palette pal)
        {
            // 4 corner glowing beacons on Tower Shrine Plaza (+9m, center 0, 22).
            Vector3[] towerCorners =
            {
                new Vector3(-6.8f, 9f, 15.2f), new Vector3(6.8f, 9f, 15.2f),
                new Vector3(-6.8f, 9f, 28.8f), new Vector3(6.8f, 9f, 28.8f)
            };
            for (int i = 0; i < towerCorners.Length; i++) BuildLanternPost(parent, towerCorners[i], pal);

            // M3.5 Distinct Landmark 3: Tall Golden Tower Beacon Spire visible straight from Camp spawn.
            CreateNoCollider(parent, PrimitiveType.Cube, "TowerBeaconBase", new Vector3(0f, 11.2f, 27.6f), new Vector3(2.6f, 4.4f, 2.6f), pal.SummitAltar);
            CreateNoCollider(parent, PrimitiveType.Cube, "TowerBeaconShaft", new Vector3(0f, 17.5f, 27.6f), new Vector3(1.1f, 9.0f, 1.1f), pal.TrimStone);
            GameObject beaconCore = CreateNoCollider(parent, PrimitiveType.Cube, "TowerBeaconCore", new Vector3(0f, 22.8f, 27.6f), new Vector3(1.3f, 1.8f, 1.3f), pal.HoloGold);
            beaconCore.transform.localRotation = Quaternion.Euler(35f, 45f, 0f);
            beaconCore.AddComponent<FloatingAccentMotion>().Configure(32f, 0.25f, 1.6f);

            // Dramatic perimeter obelisk ring framing Summit Boss Altar (+14m, center 0, 56, 32x32).
            Vector3[] altarPillars =
            {
                new Vector3(-14.5f, 14f, 43f), new Vector3(14.5f, 14f, 43f),
                new Vector3(-14.5f, 14f, 68f), new Vector3(14.5f, 14f, 68f),
                new Vector3(0f, 14f, 70.5f)
            };
            for (int i = 0; i < altarPillars.Length; i++)
            {
                Vector3 pos = altarPillars[i];
                float h = i == 4 ? 7.5f : 5.2f;
                CreateNoCollider(parent, PrimitiveType.Cube, $"SummitMonolith_{i}", pos + Vector3.up * (h * 0.5f), new Vector3(1.6f, h, 1.6f), pal.SummitAltar);
                CreateNoCollider(parent, PrimitiveType.Cube, $"SummitMonolithRune_{i}", pos + Vector3.up * (h * 0.72f), new Vector3(1.72f, 0.25f, 1.72f), pal.HoloGold);
            }
        }

        private static void BuildUnderSpire(Transform parent, string name, Vector3 topCenter, float w, float d, float depth, Material rockMat)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = topCenter;
            CreateNoCollider(root.transform, PrimitiveType.Cube, "Tier1", new Vector3(0f, -depth * 0.22f, 0f), new Vector3(w * 0.86f, depth * 0.44f, d * 0.86f), rockMat);
            GameObject t2 = CreateNoCollider(root.transform, PrimitiveType.Cube, "Tier2", new Vector3(0f, -depth * 0.56f, 0f), new Vector3(w * 0.56f, depth * 0.42f, d * 0.56f), rockMat);
            t2.transform.localRotation = Quaternion.Euler(0f, 22f, 0f);
            GameObject t3 = CreateNoCollider(root.transform, PrimitiveType.Cube, "Tip", new Vector3(0f, -depth * 0.86f, 0f), new Vector3(w * 0.26f, depth * 0.36f, d * 0.26f), rockMat);
            t3.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
        }

        private static void BuildSkyIslet(Transform parent, string name, Vector3 pos, float size, Palette pal)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            CreateNoCollider(root.transform, PrimitiveType.Cylinder, "TopGrass", Vector3.zero, new Vector3(size, 0.45f, size), pal.MeadowGrass);
            BuildUnderSpire(root.transform, "Spire", Vector3.down * 0.3f, size * 0.85f, size * 0.85f, size * 1.15f, pal.CliffRock);
            BuildAnimeTree(root.transform, new Vector3(size * 0.18f, 0.4f, 0f), size * 0.11f, pal.TreeTrunk, pal.FoliageSakura);
            root.AddComponent<FloatingAccentMotion>().Configure(0f, 0.45f, 0.55f);
        }

        private static void BuildAnimeTree(Transform parent, Vector3 basePos, float scale, Material trunkMat, Material canopyMat)
        {
            var root = new GameObject("StylizedTree");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = basePos;
            CreateNoCollider(root.transform, PrimitiveType.Cylinder, "Trunk", new Vector3(0f, 1.35f * scale, 0f), new Vector3(0.40f * scale, 1.35f * scale, 0.40f * scale), trunkMat);
            CreateNoCollider(root.transform, PrimitiveType.Cylinder, "BranchA", new Vector3(0.36f * scale, 2.15f * scale, 0.18f * scale), new Vector3(0.18f * scale, 0.65f * scale, 0.18f * scale), trunkMat)
                .transform.localRotation = Quaternion.Euler(14f, 0f, -32f);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "CanopyCrown", new Vector3(0f, 3.35f * scale, 0f), new Vector3(2.65f * scale, 2.05f * scale, 2.65f * scale), canopyMat);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "CanopySideA", new Vector3(1.05f * scale, 2.75f * scale, 0.55f * scale), new Vector3(1.95f * scale, 1.55f * scale, 1.95f * scale), canopyMat);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "CanopySideB", new Vector3(-0.95f * scale, 2.90f * scale, -0.55f * scale), new Vector3(1.85f * scale, 1.50f * scale, 1.85f * scale), canopyMat);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "CanopySideC", new Vector3(-0.45f * scale, 2.55f * scale, 0.95f * scale), new Vector3(1.65f * scale, 1.35f * scale, 1.65f * scale), canopyMat);
            CreateNoCollider(root.transform, PrimitiveType.Sphere, "CanopyTop", new Vector3(0.25f * scale, 4.05f * scale, -0.20f * scale), new Vector3(1.55f * scale, 1.15f * scale, 1.55f * scale), canopyMat);
        }

        private static void BuildLanternPost(Transform parent, Vector3 basePos, Palette pal)
        {
            var root = new GameObject("StoneLantern");
            root.transform.SetParent(parent, false);
            root.transform.position = basePos;
            CreateNoCollider(root.transform, PrimitiveType.Cylinder, "Post", new Vector3(0f, 1.0f, 0f), new Vector3(0.28f, 1.0f, 0.28f), pal.TrimStone);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "LampCore", new Vector3(0f, 2.15f, 0f), new Vector3(0.42f, 0.42f, 0.42f), pal.LanternWarm);
            CreateNoCollider(root.transform, PrimitiveType.Cube, "Roof", new Vector3(0f, 2.48f, 0f), new Vector3(0.72f, 0.14f, 0.72f), pal.SummitAltar);
        }

        private static void CreateAmbientSkyMotes(Transform parent)
        {
            var go = new GameObject("AmbientSkyMotes");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(0f, 12f, 12f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 8f;
            main.startSpeed = 0.45f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.20f);
            main.maxParticles = 140;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.95f, 1.0f, 0.75f), new Color(1.0f, 0.88f, 0.55f, 0.75f));

            var emission = ps.emission;
            emission.rateOverTime = 16f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(90f, 26f, 115f);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = CreateOrUpdateTransparentMat("M3_SkyMoteMat", new Color(1.1f, 0.98f, 0.78f, 0.75f));
        }

        private static GameObject CreateSolid(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            AssignMat(go, mat);
            return go;
        }

        private static GameObject CreateNoCollider(Transform parent, PrimitiveType type, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = CreateSolid(parent, type, name, localPos, scale, mat);
            CombatVfxPrimitives.DestroyCollider(go);
            return go;
        }

        private static void AssignMat(GameObject go, Material mat)
        {
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
        }

        private static Material CreateOrUpdateGroundMat(
            string name, Color topA, Color topB, Color cliffA, Color cliffB,
            float tileStrength, float tileScale, float rimStrength)
        {
            return CreateOrUpdateCustomMat(name, "ContextIsles/StylizedGround", m =>
            {
                m.SetColor("_TopColorA", topA);
                m.SetColor("_TopColorB", topB);
                m.SetColor("_CliffColorA", cliffA);
                m.SetColor("_CliffColorB", cliffB);
                m.SetFloat("_TileStrength", tileStrength);
                m.SetFloat("_TileScale", tileScale);
                m.SetFloat("_RimStrength", rimStrength);
            });
        }

        private static Material CreateOrUpdateLitMat(string name, Color baseColor, Color emissionColor)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            else mat.color = baseColor;
            if (emissionColor.maxColorComponent > 0.01f)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emissionColor);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateCustomMat(string name, string shaderName, System.Action<Material> configure)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;

            configure?.Invoke(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateTransparentMat(string name, Color color)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;

            mat.SetOverrideTag("RenderType", "Transparent");
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
