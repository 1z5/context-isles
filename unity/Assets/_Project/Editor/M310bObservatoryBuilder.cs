using System;
using System.IO;
using ContextIsles.Runtime.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ContextIsles.Editor
{
    /// <summary>
    /// M3.10b Stage 1 ("Whale-Tide Observatory") public-only visual shell & composition builder:
    /// wraps existing MainIsland collision platforms/ramps (zero collider changes) with asymmetric sunlit limestone cliffs,
    /// carved ramp road curbs & curving flagstones, the Whale-Tide Observatory Porch & telescope, cozy Quaternius CC0
    /// camp props & perimeter nature, drifting anime cloud banks, and the iconic Broken Observatory Ring sky landmark.
    /// Strictly uses AssetsFree/ (MIT + CC0) with zero AssetsRestricted dependencies.
    /// </summary>
    public static class M310bObservatoryBuilder
    {
        private const float RampSlopePitchDeg = 26.565f; // atan(8m / 16m) matching Ramp_CampToMeadow

        private struct ObservatoryMats
        {
            public Material CloudBank;
            public Material PorchTimber;
            public Material PorchRoof;
            public Material BrassGold;
            public Material BrokenRingGold;
            public Material ObservatoryStone;
            public Material Parchment;
            public Material Flagstone;
            public Material EarthTrail;
            public Material EarthTrailSoft;
            public Material Bark;
            public Material LeavesEmerald;
            public Material LeavesSakura;
            public Material LeavesPine;
            public Material LeavesTwisted;
            public Material LeavesGeneric;
            public Material Flowers;
            public Material Grass;
            public Material Rocks;
            public Material PathRocks;
            public Material PropFurniture;
            public Material PropMetal;
            public Material PropVertex;
        }

        public static void BuildObservatoryWorld(Transform decoRoot, M3IslandEnvironmentBuilder.Palette pal)
        {
            ObservatoryMats mats = EnsureMaterials(pal);
            var obsRoot = new GameObject("M310b_WhaleTideObservatory");
            obsRoot.transform.SetParent(decoRoot, false);

            BuildAsymmetricIslandCliffs(obsRoot.transform, pal, mats);
            BuildRampRoadAndCurbs(obsRoot.transform, pal, mats);
            BuildObservatoryPorchAndCamp(obsRoot.transform, pal, mats);
            BuildBrokenObservatoryLandmark(obsRoot.transform, pal, mats);
            BuildLayeredCloudBanks(obsRoot.transform, mats);
            BuildMeadowAndCampFlora(obsRoot.transform, mats);
        }

        private static void BuildAsymmetricIslandCliffs(Transform parent, M3IslandEnvironmentBuilder.Palette pal, ObservatoryMats mats)
        {
            var root = new GameObject("IslandCliffsAndButtresses");
            root.transform.SetParent(parent, false);

            // 1. Replace dark inverted cones with shallower, warm sunlit asymmetric limestone underbellies.
            PlaceUnderbelly(root.transform, "CampUnderbelly", new Vector3(0f, 7.05f, -34f), new Vector3(25.2f, 6.4f, 23.2f), 12f, pal.CliffRock);
            PlaceUnderbelly(root.transform, "MeadowUnderbelly", new Vector3(-0.75f, -0.95f, -2f), new Vector3(38.4f, 6.8f, 27.4f), -18f, pal.CliffRock);
            PlaceUnderbelly(root.transform, "RuinsUnderbelly", new Vector3(-25.25f, 3.05f, 16f), new Vector3(24.4f, 6.2f, 22.8f), 28f, pal.CliffRock);
            PlaceUnderbelly(root.transform, "TowerUnderbelly", new Vector3(0f, 8.05f, 22f), new Vector3(17.2f, 5.2f, 17.2f), -32f, pal.CliffRock);
            PlaceUnderbelly(root.transform, "SummitUnderbelly", new Vector3(0f, 13.05f, 56f), new Vector3(32.8f, 8.2f, 32.8f), 15f, pal.CliffRock);

            // 2. Camp Plateau North bluff facing Meadow (world_04 lookback) + East/West edges (varied organic strata scale).
            float[] campNorthXs = { -9.2f, -3.8f, 1.6f };
            float[] campNorthScaleY = { 1.04f, 1.24f, 0.96f };
            float[] campNorthScaleZ = { 0.94f, 1.12f, 1.02f };
            for (int i = 0; i < campNorthXs.Length; i++)
            {
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"CampCliffN_{i}",
                    new Vector3(campNorthXs[i], 8.0f - (i % 2) * 0.06f, -23.15f), Quaternion.identity,
                    new Vector3(1.06f + (i == 1 ? 0.06f : 0f), campNorthScaleY[i], campNorthScaleZ[i]), pal.CliffRock);
            }
            PlaceButtress(root.transform, "CampButtress_NW", new Vector3(-11.4f, 8.0f, -23.4f), 22f, new Vector3(1.1f, 1.35f, 1.0f), pal.CliffRock);
            PlaceButtress(root.transform, "CampButtress_Mid", new Vector3(-4.2f, 8.0f, -23.3f), -14f, new Vector3(1.15f, 1.45f, 1.05f), pal.CliffRock);
            // Keep Gate flank buttresses strictly outside x in [6.0, 12.0] (CliffRock_Buttress half-width = 1.61m).
            PlaceButtress(root.transform, "CampButtress_GateW", new Vector3(4.25f, 7.85f, -23.6f), 0f, new Vector3(0.95f, 1.45f, 0.85f), pal.CliffRock);
            PlaceButtress(root.transform, "CampButtress_GateE", new Vector3(13.75f, 7.85f, -23.6f), 0f, new Vector3(0.95f, 1.45f, 0.85f), pal.CliffRock);

            float[] campSideZs = { -27f, -33f, -39f };
            for (int i = 0; i < campSideZs.Length; i++)
            {
                float sy = 0.96f + (i % 3) * 0.11f;
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"CampCliffE_{i}",
                    new Vector3(11.9f, 8.0f, campSideZs[i]), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.12f, sy, 0.95f), pal.CliffRock);
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"CampCliffW_{i}",
                    new Vector3(-11.9f, 8.0f, campSideZs[i]), Quaternion.Euler(0f, -90f, 0f), new Vector3(1.12f, 1.16f - (i % 2) * 0.14f, 0.95f), pal.CliffRock);
            }

            // 3. Meadow Perimeter stratified cliff edges (North/East/South/West) — varied depth/height, keeping sky-gaps open.
            float[] meadowNorthXs = { -15.2f, -9.8f, -4.4f, 1.0f, 6.4f, 11.8f, 15.6f };
            for (int i = 0; i < meadowNorthXs.Length; i++)
            {
                float sy = 0.94f + (i % 3) * 0.12f;
                float sz = 0.90f + ((i + 1) % 3) * 0.08f;
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"MeadowCliffN_{i}",
                    new Vector3(meadowNorthXs[i], -(i % 2) * 0.05f, 10.9f), Quaternion.identity, new Vector3(1.05f, sy, sz), pal.CliffRock);
            }
            float[] meadowSideZs = { -11.4f, -5.8f, -0.2f, 5.4f, 8.8f };
            for (int i = 0; i < meadowSideZs.Length; i++)
            {
                float sy = 0.92f + (i % 3) * 0.12f;
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"MeadowCliffE_{i}",
                    new Vector3(17.9f, 0.0f, meadowSideZs[i]), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.06f, sy, 0.95f), pal.CliffRock);
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"MeadowCliffW_{i}",
                    new Vector3(-19.4f, 0.0f, meadowSideZs[i]), Quaternion.Euler(0f, -90f, 0f), new Vector3(1.06f, 1.14f - (i % 3) * 0.09f, 0.95f), pal.CliffRock);
            }
            PlaceButtress(root.transform, "MeadowCornerNE", new Vector3(17.2f, 0.0f, 10.4f), 42f, new Vector3(1.15f, 1.15f, 1.1f), pal.CliffRock);
            PlaceButtress(root.transform, "MeadowCornerNW", new Vector3(-18.6f, 0.0f, 10.4f), -36f, new Vector3(1.15f, 1.15f, 1.1f), pal.CliffRock);

            // 4. DataRuinsPlateau & TowerShrinePlaza exposed edges visible in world_02 & world_03 (varied organic cliff strata).
            float[] ruinsSouthXs = { -33.5f, -27.8f, -22.2f };
            for (int i = 0; i < ruinsSouthXs.Length; i++)
            {
                float sy = 0.92f + (i % 3) * 0.12f;
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"RuinsCliffS_{i}",
                    new Vector3(ruinsSouthXs[i], 4.0f - (i % 2) * 0.05f, 5.15f), Quaternion.Euler(0f, 180f, 0f), new Vector3(1.06f, sy, 0.95f), pal.CliffRock);
            }
            float[] ruinsEastZs = { 8.4f, 14.0f, 19.6f, 24.4f };
            for (int i = 0; i < ruinsEastZs.Length; i++)
            {
                float sy = 0.90f + ((i + 1) % 3) * 0.11f;
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"RuinsCliffE_{i}",
                    new Vector3(-13.6f, 4.0f, ruinsEastZs[i]), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.05f, sy, 0.95f), pal.CliffRock);
            }
            PlaceButtress(root.transform, "RuinsCornerSE", new Vector3(-13.8f, 4.0f, 5.5f), 32f, new Vector3(1.0f, 1.15f, 1.0f), pal.CliffRock);
            PlaceButtress(root.transform, "RuinsRampFlankW", new Vector3(-19.5f, 2.2f, 0.2f), 14f, new Vector3(0.85f, 0.95f, 0.85f), pal.CliffRock);
            PlaceButtress(root.transform, "RuinsRampFlankE", new Vector3(-13.5f, 2.2f, 0.2f), -18f, new Vector3(0.85f, 0.95f, 0.85f), pal.CliffRock);

            float[] towerSouthXs = { -5.2f, 0.0f, 5.2f };
            float[] towerSouthScaleY = { 0.88f, 1.08f, 0.94f };
            for (int i = 0; i < towerSouthXs.Length; i++)
            {
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", $"TowerCliffS_{i}",
                    new Vector3(towerSouthXs[i], 9.0f - (i == 1 ? 0.06f : 0f), 14.15f), Quaternion.Euler(0f, 180f, 0f),
                    new Vector3(1.02f, towerSouthScaleY[i], 0.88f + (i % 2) * 0.12f), pal.CliffRock);
            }
            M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", "TowerCliffE_0",
                new Vector3(7.9f, 9.0f, 18.8f), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.1f, 0.96f, 0.90f), pal.CliffRock);
            M39StylizedAssetBinder.CreateM310bProp(root.transform, "CliffSkirt_EdgeLedge.fbx", "TowerCliffE_1",
                new Vector3(7.9f, 8.95f, 25.0f), Quaternion.Euler(0f, 90f, 0f), new Vector3(1.1f, 1.08f, 0.96f), pal.CliffRock);
        }

        private static void BuildRampRoadAndCurbs(Transform parent, M3IslandEnvironmentBuilder.Palette pal, ObservatoryMats mats)
        {
            var root = new GameObject("RampRoadAndCurbs");
            root.transform.SetParent(parent, false);

            // 1. Stepped retaining rock buttresses tucked snugly under Ramp_CampToMeadow flanks (strictly outside x in [6.0, 12.0]).
            float[] buttressZs = { -20.8f, -16.0f, -11.2f };
            for (int i = 0; i < buttressZs.Length; i++)
            {
                float z = buttressZs[i];
                float ry = RampSurfaceY(z);
                float hScale = Mathf.Clamp((ry + 0.55f) / 3.8f, 0.45f, 1.75f);
                // CliffRock_Buttress half-width 1.61 * 0.66 = 1.06m -> maxX=5.96 < 6.0 and minX=12.04 > 12.0.
                PlaceButtress(root.transform, $"RampRetainingButtress_L_{i}", new Vector3(4.90f, ry - 0.30f, z), 0f, new Vector3(0.66f, hScale, 0.80f), pal.CliffRock);
                PlaceButtress(root.transform, $"RampRetainingButtress_R_{i}", new Vector3(13.10f, ry - 0.30f, z), 0f, new Vector3(0.66f, hScale, 0.80f), pal.CliffRock);
            }

            // 2. Low carved stone curbs running down BOTH edges of Ramp_CampToMeadow (outside x in [6.4, 11.6], y <= rampY+0.57m).
            Quaternion slopeRot = Quaternion.Euler(RampSlopePitchDeg, 0f, 0f);
            float[] curbTs = { 0.14f, 0.38f, 0.62f, 0.86f };
            for (int i = 0; i < curbTs.Length; i++)
            {
                float z = Mathf.Lerp(-23.0f, -7.0f, curbTs[i]);
                float ry = RampSurfaceY(z);
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "Ramp_SideCurb.fbx", $"RampCurb_L_{i}",
                    new Vector3(5.88f, ry - 0.02f, z), slopeRot, new Vector3(1.0f, 1.0f, 1.05f), mats.ObservatoryStone);
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "Ramp_SideCurb.fbx", $"RampCurb_R_{i}",
                    new Vector3(12.12f, ry - 0.02f, z), slopeRot, new Vector3(1.0f, 1.0f, 1.05f), mats.ObservatoryStone);
            }

            // Stepped warm trail lanterns mounted OUTSIDE the curbs (x=5.32 & 12.68) so world_02 clearly reads the descending road.
            float[] lanternZs = { -19.2f, -13.2f };
            for (int i = 0; i < lanternZs.Length; i++)
            {
                float z = lanternZs[i];
                float ry = RampSurfaceY(z);
                BuildTrailLantern(root.transform, $"RampTrailLantern_L_{i}", new Vector3(5.32f, ry - 0.15f, z), pal);
                BuildTrailLantern(root.transform, $"RampTrailLantern_R_{i}", new Vector3(12.68f, ry - 0.15f, z), pal);
            }

            // 3. Lead-in flagstones inside Camp Gate (staying strictly on flat CampPlateau z <= -23.0) + sloped ramp flagstones (<= 0.06m tall).
            M39StylizedAssetBinder.CreateM310bProp(root.transform, "StonePath_CurvedSlab.fbx", "CampGateFlagstones_0",
                new Vector3(8.9f, 8.005f, -28.0f), Quaternion.Euler(0f, 5f, 0f), new Vector3(1.12f, 1.0f, 0.75f), mats.Flagstone);
            M39StylizedAssetBinder.CreateM310bProp(root.transform, "StonePath_CurvedSlab.fbx", "CampGateFlagstones_1",
                new Vector3(9.1f, 8.005f, -24.8f), Quaternion.Euler(0f, -3f, 0f), new Vector3(1.12f, 1.0f, 0.72f), mats.Flagstone);

            float[] slabZs = { -20.2f, -15.2f, -10.2f };
            float[] slabXs = { 8.85f, 9.20f, 8.80f };
            for (int i = 0; i < slabZs.Length; i++)
            {
                float ry = RampSurfaceY(slabZs[i]);
                // Inlaid flush into the ramp deck (+0.010m, scaleY 0.80 -> top ~+0.055m << +0.15m clearance) for natural contact shading.
                M39StylizedAssetBinder.CreateM310bProp(root.transform, "StonePath_CurvedSlab.fbx", $"RampFlagstones_{i}",
                    new Vector3(slabXs[i], ry + 0.010f, slabZs[i]),
                    slopeRot * Quaternion.Euler(0f, i == 1 ? 180f : 0f, 0f),
                    new Vector3(1.04f, 0.80f, 1.06f), mats.Flagstone);
            }

            // 4. Feathered warm sandy-earth trail bridging ramp foot -> sunlit Meadow grass, fading cleanly BEFORE the central combat zone.
            PlaceEarthTrailPatch(root.transform, "EarthTrail_RampFoot", new Vector3(9.0f, 0.014f, -6.70f), 0f, new Vector2(7.2f, 3.8f), mats.EarthTrail);
            PlaceEarthTrailPatch(root.transform, "EarthTrail_CurveA", new Vector3(7.2f, 0.016f, -5.55f), -26f, new Vector2(5.4f, 3.4f), mats.EarthTrail);
            PlaceEarthTrailPatch(root.transform, "EarthTrail_CurveB", new Vector3(5.0f, 0.018f, -4.65f), -16f, new Vector2(4.5f, 2.9f), mats.EarthTrail);
            PlaceEarthTrailPatch(root.transform, "EarthTrail_FadeEdge", new Vector3(3.1f, 0.020f, -4.25f), -8f, new Vector2(3.5f, 2.3f), mats.EarthTrailSoft);
            // Matching quiet earth-trail entry at the far West Meadow edge onto Ramp_MeadowToRuins.
            PlaceEarthTrailPatch(root.transform, "EarthTrail_RuinsLeadA", new Vector3(-10.4f, 0.014f, -5.05f), 6f, new Vector2(4.8f, 2.6f), mats.EarthTrailSoft);
            PlaceEarthTrailPatch(root.transform, "EarthTrail_RuinsLeadB", new Vector3(-14.6f, 0.016f, -5.20f), 2f, new Vector2(5.6f, 3.1f), mats.EarthTrail);

            // 5. Warm pale stepping stones & small pebbles pressed organically into the earth trail (replacing dark isolated blocks).
            (string fbx, Vector3 pos, float yaw, float scale)[] trailStones =
            {
                ("RockPath_Round_Small_1.fbx", new Vector3(8.85f, -0.020f, -6.55f), 14f, 0.96f),
                ("Pebble_Round_1.fbx", new Vector3(9.85f, -0.010f, -6.20f), 42f, 1.15f),
                ("RockPath_Round_Small_1.fbx", new Vector3(7.45f, -0.022f, -5.75f), -28f, 0.92f),
                ("Pebble_Round_1.fbx", new Vector3(6.45f, -0.012f, -6.05f), 78f, 1.05f),
                ("RockPath_Round_Small_1.fbx", new Vector3(5.80f, -0.024f, -4.95f), 32f, 0.84f),
                ("Pebble_Round_1.fbx", new Vector3(4.55f, -0.012f, -4.60f), -18f, 0.95f),
                ("Pebble_Round_1.fbx", new Vector3(3.75f, -0.014f, -4.35f), 55f, 0.80f),
                ("RockPath_Round_Small_1.fbx", new Vector3(-10.8f, -0.022f, -5.05f), 18f, 0.92f),
                ("RockPath_Round_Small_1.fbx", new Vector3(-13.8f, -0.020f, -5.20f), -12f, 0.98f),
                ("Pebble_Round_1.fbx", new Vector3(-15.2f, -0.010f, -5.35f), 64f, 1.10f)
            };
            for (int i = 0; i < trailStones.Length; i++)
            {
                InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusNatureDir,
                    trailStones[i].fbx, $"MeadowPathRock_{i}", trailStones[i].pos,
                    Quaternion.Euler(0f, trailStones[i].yaw, 0f), Vector3.one * trailStones[i].scale, mats);
            }

            // 6. Varied rock & low-grass flanking clusters hiding the ramp-foot side cut-offs & side buttress bases
            // (all strictly outside x in [6.0, 12.0] for z <= -7.0 so ramp clearance corridor stays 100% open).
            BuildRampFlankConcealment(root.transform, mats);
        }

        private static void BuildRampFlankConcealment(Transform parent, ObservatoryMats mats)
        {
            string nat = M39StylizedAssetBinder.QuaterniusNatureDir;
            // West ramp-foot corner & buttress base concealment (maxX < 5.95 < 6.0).
            InstantiateQuaternius(parent, nat, "Rock_Medium_2.fbx", "RampFootRock_W0", new Vector3(4.85f, -0.08f, -7.25f), Quaternion.Euler(0f, 24f, 0f), Vector3.one * 0.56f, mats);
            InstantiateQuaternius(parent, nat, "Rock_Medium_1.fbx", "RampFootRock_W1", new Vector3(5.15f, -0.06f, -6.15f), Quaternion.Euler(0f, -38f, 0f), Vector3.one * 0.36f, mats);
            InstantiateQuaternius(parent, nat, "Rock_Medium_2.fbx", "RampSideRock_WBase", new Vector3(4.35f, -0.12f, -10.8f), Quaternion.Euler(0f, 65f, 0f), Vector3.one * 0.70f, mats);
            InstantiateQuaternius(parent, nat, "Grass_Common_Short.fbx", "RampFootGrass_W0", new Vector3(5.35f, 0f, -6.75f), Quaternion.Euler(0f, 18f, 0f), Vector3.one * 0.25f, mats);
            InstantiateQuaternius(parent, nat, "Grass_Wispy_Tall.fbx", "RampFootGrass_W1", new Vector3(4.40f, 0f, -6.30f), Quaternion.Euler(0f, 72f, 0f), Vector3.one * 0.26f, mats);
            InstantiateQuaternius(parent, nat, "Fern_1.fbx", "RampFootFern_W", new Vector3(4.60f, 0f, -8.50f), Quaternion.Euler(0f, 44f, 0f), Vector3.one * 0.13f, mats);
            InstantiateQuaternius(parent, nat, "Flower_3_Group.fbx", "RampFootFlower_W", new Vector3(5.10f, 0f, -5.55f), Quaternion.Euler(0f, -20f, 0f), Vector3.one * 0.22f, mats);

            // East ramp-foot corner & side buttress concealment (minX > 12.15 > 12.0; hides rectangular side seams in day-14side).
            InstantiateQuaternius(parent, nat, "Rock_Medium_1.fbx", "RampFootRock_E0", new Vector3(13.45f, -0.10f, -7.65f), Quaternion.Euler(0f, -28f, 0f), Vector3.one * 0.64f, mats);
            InstantiateQuaternius(parent, nat, "Rock_Medium_2.fbx", "RampFootRock_E1", new Vector3(13.05f, -0.06f, -6.15f), Quaternion.Euler(0f, 52f, 0f), Vector3.one * 0.44f, mats);
            InstantiateQuaternius(parent, nat, "Rock_Medium_2.fbx", "RampSideRock_EBase0", new Vector3(13.85f, -0.12f, -10.8f), Quaternion.Euler(0f, 112f, 0f), Vector3.one * 0.78f, mats);
            InstantiateQuaternius(parent, nat, "Rock_Medium_1.fbx", "RampSideRock_EBase1", new Vector3(14.15f, -0.14f, -13.2f), Quaternion.Euler(0f, -64f, 0f), Vector3.one * 0.68f, mats);
            InstantiateQuaternius(parent, nat, "Bush_Common.fbx", "RampSideBush_E", new Vector3(14.25f, 0f, -8.90f), Quaternion.Euler(0f, 34f, 0f), Vector3.one * 0.64f, mats);
            InstantiateQuaternius(parent, nat, "Grass_Common_Short.fbx", "RampFootGrass_E0", new Vector3(12.55f, 0f, -6.70f), Quaternion.Euler(0f, -40f, 0f), Vector3.one * 0.25f, mats);
            InstantiateQuaternius(parent, nat, "Grass_Wispy_Tall.fbx", "RampFootGrass_E1", new Vector3(13.10f, 0f, -5.45f), Quaternion.Euler(0f, 16f, 0f), Vector3.one * 0.27f, mats);
            InstantiateQuaternius(parent, nat, "Fern_1.fbx", "RampFootFern_E", new Vector3(13.20f, 0f, -9.20f), Quaternion.Euler(0f, -52f, 0f), Vector3.one * 0.14f, mats);
            InstantiateQuaternius(parent, nat, "Flower_4_Group.fbx", "RampFootFlower_E", new Vector3(12.40f, 0f, -5.75f), Quaternion.Euler(0f, 62f, 0f), Vector3.one * 0.22f, mats);

            // Low trailside grass wisps hugging the earth-path margins (strictly outside Meadow center combat circle).
            Vector3[] trailGrass =
            {
                new Vector3(10.6f, 0f, -5.3f), new Vector3(8.5f, 0f, -4.3f),
                new Vector3(6.2f, 0f, -6.9f), new Vector3(4.2f, 0f, -3.4f)
            };
            for (int i = 0; i < trailGrass.Length; i++)
            {
                InstantiateQuaternius(parent, nat, i % 2 == 0 ? "Grass_Common_Short.fbx" : "Clover_1.fbx",
                    $"TrailEdgeTuft_{i}", trailGrass[i], Quaternion.Euler(0f, i * 63f + 15f, 0f), Vector3.one * 0.22f, mats);
            }
        }

        private static void BuildObservatoryPorchAndCamp(Transform parent, M3IslandEnvironmentBuilder.Palette pal, ObservatoryMats mats)
        {
            var root = new GameObject("WhaleTideObservatoryPorch");
            root.transform.SetParent(parent, false);

            // 1. Hero Whale-Tide Observatory Porch framing Camp Gate at (9, 8, -24.1):
            // PorchFrame maxZ = -22.63 <= -22.5 (100% clear of ramp corridor); PorchRoof lowest eave = 11.26m > RampStartY+3.2m (11.20m).
            var porch = new GameObject("ObservatoryGatePorch");
            porch.transform.SetParent(root.transform, false);
            porch.transform.localPosition = new Vector3(9.0f, 8.0f, -24.1f);
            Vector3 porchScale = new Vector3(1.0f, 0.86f, 1.0f);
            M39StylizedAssetBinder.CreateM310bProp(porch.transform, "Observatory_PorchFrame.fbx", "PorchTimberFrame",
                Vector3.zero, Quaternion.identity, porchScale, mats.PorchTimber);
            M39StylizedAssetBinder.CreateM310bProp(porch.transform, "Observatory_PorchRoof.fbx", "PorchEaveRoof",
                Vector3.zero, Quaternion.identity, porchScale, mats.PorchRoof);

            // Warm glowing hanging lanterns under cantilevered porch arms (world z = -22.74 <= -22.5).
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 armTip = new Vector3(s * 2.68f, 3.46f * 0.86f - 0.24f, 1.36f);
                GameObject lantern = M39StylizedAssetBinder.CreateStylizedProp(
                    porch.transform, "StylizedLantern_Core.fbx", s < 0 ? "PorchLantern_L" : "PorchLantern_R",
                    armTip, Quaternion.identity, Vector3.one * 1.18f, pal.LanternWarm, PrimitiveType.Sphere, Vector3.one * 0.34f);
                lantern.AddComponent<FloatingAccentMotion>().Configure(18f, 0.03f, 1.6f);
            }

            // Warm golden eave glow light so Porch eaves stay rich and inviting in daytime lookback (world_04).
            var porchLightGo = new GameObject("PorchWarmEaveLight");
            porchLightGo.transform.SetParent(porch.transform, false);
            porchLightGo.transform.localPosition = new Vector3(0f, 2.95f, 0.4f);
            Light porchLight = porchLightGo.AddComponent<Light>();
            porchLight.type = LightType.Point;
            porchLight.color = new Color(1.0f, 0.78f, 0.44f, 1f);
            porchLight.intensity = 4.2f;
            porchLight.range = 10.5f;

            // 2. Cohesive Camp Observatory foreground vignette beside Porch West flank (Lectern + Telescope + Journal Desk):
            // Telescope sits on the scenic West cliff overlook so CampPartnerNpc at (3.55, 8.05, -27.25) has 100% open blue sky
            // + Observatory Porch eaves behind her head from every approach/portrait angle, with zero overlap & open walk lanes.
            M39StylizedAssetBinder.CreateM310bProp(root.transform, "Observatory_Telescope.fbx", "ObservatoryTelescope",
                new Vector3(1.55f, 8.0f, -23.90f), Quaternion.Euler(0f, 22f, 0f), Vector3.one * 1.08f, mats.BrassGold);

            var desk = new GameObject("ObservatoryJournalStation");
            desk.transform.SetParent(root.transform, false);
            desk.transform.localPosition = new Vector3(2.65f, 8.0f, -25.35f);
            desk.transform.localRotation = Quaternion.Euler(0f, 164f, 0f);
            M39StylizedAssetBinder.CreateM310bProp(desk.transform, "Observatory_JournalDesk.fbx", "JournalDesk",
                Vector3.zero, Quaternion.identity, Vector3.one, mats.PorchTimber);
            M39StylizedAssetBinder.CreateM310bProp(desk.transform, "Observatory_OpenBook.fbx", "OpenStarJournal",
                new Vector3(-0.18f, 0.84f, 0.02f), Quaternion.Euler(0f, 8f, 0f), Vector3.one, mats.Parchment);
            InstantiateQuaternius(desk.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "CandleStick.fbx", "DeskCandle",
                new Vector3(0.58f, 0.84f, -0.14f), Quaternion.identity, Vector3.one, mats);
            InstantiateQuaternius(desk.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Mug.fbx", "DeskMug",
                new Vector3(0.42f, 0.84f, 0.22f), Quaternion.Euler(0f, 35f, 0f), Vector3.one, mats);
            InstantiateQuaternius(desk.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Scroll_1.fbx", "DeskScroll",
                new Vector3(-0.62f, 0.84f, 0.20f), Quaternion.Euler(0f, -24f, 0f), Vector3.one, mats);
            InstantiateQuaternius(desk.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Book_Stack_1.fbx", "DeskBookStack",
                new Vector3(-0.64f, 0.84f, -0.18f), Quaternion.Euler(0f, 18f, 0f), Vector3.one, mats);
            InstantiateQuaternius(desk.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Chair_1.fbx", "DeskChair",
                new Vector3(0.22f, 0.0f, 0.68f), Quaternion.Euler(0f, 168f, 0f), Vector3.one, mats);

            // 3. Observatory Lectern tucked cleanly on the Desk West flank (unified work corner) + Courtyard Furnishings.
            InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "BookStand.fbx", "ObservatoryLectern",
                new Vector3(0.75f, 8.0f, -25.25f), Quaternion.Euler(0f, 148f, 0f), Vector3.one, mats);
            InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Bench.fbx", "CampCourtyardBench",
                new Vector3(-4.2f, 8.0f, -36.8f), Quaternion.Euler(0f, 36f, 0f), Vector3.one * 0.92f, mats);

            var pavTable = new GameObject("PavilionStudyCluster");
            pavTable.transform.SetParent(root.transform, false);
            pavTable.transform.localPosition = new Vector3(6.8f, 8.0f, -40.8f);
            pavTable.transform.localRotation = Quaternion.Euler(0f, -24f, 0f);
            InstantiateQuaternius(pavTable.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Table_Large.fbx", "StudyTable",
                Vector3.zero, Quaternion.identity, Vector3.one * 0.90f, mats);
            InstantiateQuaternius(pavTable.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "BookGroup_Medium_1.fbx", "StudyBooks",
                new Vector3(-0.45f, 0.73f, 0.08f), Quaternion.Euler(0f, 12f, 0f), Vector3.one * 0.95f, mats);
            InstantiateQuaternius(pavTable.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Book_Stack_2.fbx", "StudyStack",
                new Vector3(0.55f, 0.73f, -0.10f), Quaternion.Euler(0f, -28f, 0f), Vector3.one, mats);
            InstantiateQuaternius(pavTable.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Stool.fbx", "StudyStool",
                new Vector3(0.45f, 0.0f, 0.88f), Quaternion.identity, Vector3.one, mats);

            InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Barrel.fbx", "CampBarrel_E",
                new Vector3(10.2f, 8.0f, -35.8f), Quaternion.Euler(0f, 18f, 0f), Vector3.one, mats);
            InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Crate_Wooden.fbx", "CampCrate_E",
                new Vector3(10.0f, 8.0f, -34.7f), Quaternion.Euler(0f, -15f, 0f), Vector3.one, mats);
            InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusPropsDir, "Book_Stack_1.fbx", "CrateBooks",
                new Vector3(10.0f, 0.93f + 8.0f, -34.7f), Quaternion.Euler(0f, 25f, 0f), Vector3.one, mats);
        }

        private static void BuildBrokenObservatoryLandmark(Transform parent, M3IslandEnvironmentBuilder.Palette pal, ObservatoryMats mats)
        {
            // Dramatic Broken Whale-Tide Observatory Ring on East-North sky shoulder of Tower (x=+18.4, z=+35.5):
            // Subtle warm golden emission keeps the ring crisp against night Compute Tide sky, and y=5.5 clears the top HUD strip.
            var root = new GameObject("WhaleTideBrokenObservatoryLandmark");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(18.4f, 5.5f, 35.5f);

            PlaceUnderbelly(root.transform, "LandmarkOutcropCliff", Vector3.zero, new Vector3(10.4f, 4.6f, 10.4f), 24f, pal.CliffRock);
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cap.name = "LandmarkOutcropCap";
            UnityEngine.Object.DestroyImmediate(cap.GetComponent<Collider>());
            cap.transform.SetParent(root.transform, false);
            cap.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            cap.transform.localScale = new Vector3(9.0f, 0.28f, 9.0f);
            cap.GetComponent<Renderer>().sharedMaterial = pal.MeadowGrass;

            M39StylizedAssetBinder.CreateM310bProp(root.transform, "Observatory_TowerBase.fbx", "ObservatoryTowerSpire",
                new Vector3(0f, 0.20f, 0f), Quaternion.Euler(0f, -18f, 0f), Vector3.one * 0.76f, mats.ObservatoryStone);

            M39StylizedAssetBinder.CreateM310bProp(root.transform, "Observatory_BrokenRing.fbx", "ObservatoryBrokenAstrolabeRing",
                new Vector3(0f, 6.85f, 0f), Quaternion.Euler(8f, -20f, -10f), Vector3.one * 0.71f, mats.BrokenRingGold);
        }

        private static void BuildLayeredCloudBanks(Transform parent, ObservatoryMats mats)
        {
            var root = new GameObject("AnimeCloudSeaBanks");
            root.transform.SetParent(parent, false);

            // Soft sculpted cloud banks separating Meadow from distant Tower/Observatory and cushioning Camp bluff underside.
            (Vector3 pos, float yaw, Vector3 scale)[] clouds =
            {
                (new Vector3(-7.5f, 0.2f, 16.5f), 14f, new Vector3(1.45f, 0.95f, 1.25f)),
                (new Vector3(11.5f, 1.4f, 19.5f), -12f, new Vector3(1.55f, 1.00f, 1.20f)),
                (new Vector3(23.0f, 3.8f, 29.0f), -22f, new Vector3(1.85f, 1.15f, 1.35f)),
                (new Vector3(-11.5f, 0.4f, -29.5f), 20f, new Vector3(1.35f, 0.88f, 1.15f)),
                (new Vector3(14.5f, 1.2f, -31.5f), -18f, new Vector3(1.30f, 0.85f, 1.10f)),
                (new Vector3(-1.5f, -2.2f, -32.5f), 5f, new Vector3(1.75f, 0.95f, 1.30f)),
                (new Vector3(-35.0f, 6.8f, 35.0f), 26f, new Vector3(2.20f, 1.25f, 1.60f)),
                (new Vector3(34.0f, 10.5f, 44.0f), -28f, new Vector3(2.40f, 1.35f, 1.70f)),
                (new Vector3(28.5f, 2.6f, -5.0f), 78f, new Vector3(1.70f, 0.95f, 1.25f))
            };

            for (int i = 0; i < clouds.Length; i++)
            {
                GameObject go = M39StylizedAssetBinder.CreateM310bProp(
                    root.transform, "AnimeCloudBank.fbx", $"AnimeCloudBank_{i}",
                    clouds[i].pos, Quaternion.Euler(0f, clouds[i].yaw, 0f), clouds[i].scale, mats.CloudBank,
                    PrimitiveType.Sphere, clouds[i].scale * 5f);
                Renderer r = go.GetComponent<Renderer>();
                if (r != null)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }
        }

        private static void BuildMeadowAndCampFlora(Transform parent, ObservatoryMats mats)
        {
            var root = new GameObject("QuaterniusStylizedFlora");
            root.transform.SetParent(parent, false);

            // 1. Stylized Trees — strictly OUTSIDE Ramp_CampToMeadow clearance corridor (accounting for full R~2.4m canopy!)
            // and OUTSIDE Meadow center battle clearing (radius 7.8m around (0,0,-2)).
            (string fbx, Vector3 pos, float scale, bool sakura)[] trees =
            {
                // Meadow East rim pulled inland so coastal cliff promenade (x=15.5..18.0) keeps clear camera sightlines.
                ("CommonTree_1.fbx", new Vector3(14.8f, 0f, -10.8f), 0.88f, false),
                ("Pine_1.fbx", new Vector3(12.2f, 0f, 5.4f), 0.86f, false),
                ("CommonTree_5.fbx", new Vector3(13.8f, 0f, 6.6f), 0.88f, true),
                ("CommonTree_3.fbx", new Vector3(12.2f, 0f, 8.8f), 0.84f, false),
                // Meadow North & West rim
                ("CommonTree_1.fbx", new Vector3(-10.2f, 0f, 8.8f), 0.86f, true),
                ("CommonTree_3.fbx", new Vector3(-14.4f, 0f, 7.6f), 0.92f, false),
                ("Pine_3.fbx", new Vector3(-16.4f, 0f, -11.4f), 0.95f, false),
                ("CommonTree_5.fbx", new Vector3(-13.8f, 0f, -13.0f), 0.86f, false),
                // Meadow South-West framing left of ramp in world_04 lookback (x=1.8, R=2.0 -> maxX=3.8 << 6.0!)
                ("CommonTree_1.fbx", new Vector3(1.8f, 0f, -12.8f), 0.86f, false),
                // Camp perimeter trees (all clear of ramp & walk route)
                ("CommonTree_1.fbx", new Vector3(-9.8f, 8f, -42.2f), 0.92f, true),
                ("CommonTree_3.fbx", new Vector3(9.6f, 8f, -42.0f), 0.88f, false),
                ("Pine_3.fbx", new Vector3(-10.2f, 8f, -29.2f), 0.84f, false),
                ("CommonTree_5.fbx", new Vector3(10.6f, 8f, -32.2f), 0.82f, true),
                ("CommonTree_1.fbx", new Vector3(-8.6f, 8f, -25.2f), 0.82f, true)
            };

            for (int i = 0; i < trees.Length; i++)
            {
                InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusNatureDir, trees[i].fbx,
                    $"QTree_{i}", trees[i].pos, Quaternion.Euler(0f, i * 67f + 15f, 0f),
                    Vector3.one * trees[i].scale, mats, sakuraOverride: trees[i].sakura);
            }

            // 2. Clustered Natural Rocks, Bushes & Wildflowers along Meadow outer rim ONLY (battle center stays crisp & open!).
            (Vector3 pos, float rockScale, bool hasBush)[] clusters =
            {
                (new Vector3(13.8f, 0f, -1.6f), 0.78f, true),
                (new Vector3(14.0f, 0f, 4.4f), 0.86f, true),
                (new Vector3(9.4f, 0f, 8.2f), 0.82f, true),
                (new Vector3(3.4f, 0f, 8.6f), 0.74f, false),
                (new Vector3(-3.8f, 0f, 8.4f), 0.88f, true),
                (new Vector3(-8.4f, 0f, 6.4f), 0.76f, true),
                (new Vector3(-12.2f, 0f, -1.8f), 0.82f, true),
                (new Vector3(-11.4f, 0f, -9.8f), 0.92f, true),
                (new Vector3(-4.2f, 0f, -12.4f), 0.78f, true),
                (new Vector3(2.8f, 0f, -11.4f), 0.72f, true)
            };

            string[] rockFbxs = { "Rock_Medium_1.fbx", "Rock_Medium_2.fbx", "Rock_Medium_3.fbx" };
            for (int i = 0; i < clusters.Length; i++)
            {
                Vector3 c = clusters[i].pos;
                InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusNatureDir, rockFbxs[i % rockFbxs.Length],
                    $"QRock_{i}", c, Quaternion.Euler(0f, i * 53f, 0f), Vector3.one * clusters[i].rockScale, mats);

                if (clusters[i].hasBush)
                {
                    InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusNatureDir,
                        "Bush_Common.fbx",
                        $"QBush_{i}", c + new Vector3(i % 2 == 0 ? 1.15f : -1.10f, 0f, 0.55f),
                        Quaternion.Euler(0f, i * 71f, 0f), Vector3.one * 0.72f, mats);
                }

                // Scaled-down flowers, grass & clover clustered around rocks/bushes (strictly 0.22..0.28 per raw meter check!).
                InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusNatureDir,
                    i % 2 == 0 ? "Flower_3_Group.fbx" : "Flower_4_Group.fbx",
                    $"QFlower_{i}", c + new Vector3(-0.75f, 0f, -0.65f), Quaternion.Euler(0f, i * 43f, 0f), Vector3.one * 0.24f, mats);
                InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusNatureDir,
                    i % 2 == 0 ? "Grass_Common_Short.fbx" : "Grass_Wispy_Tall.fbx",
                    $"QGrass_{i}", c + new Vector3(0.65f, 0f, -0.75f), Quaternion.Euler(0f, i * 89f, 0f), Vector3.one * 0.25f, mats);
                InstantiateQuaternius(root.transform, M39StylizedAssetBinder.QuaterniusNatureDir,
                    i % 3 == 0 ? "Fern_1.fbx" : "Clover_1.fbx",
                    $"QAccent_{i}", c + new Vector3(0.25f, 0f, 0.95f), Quaternion.Euler(0f, i * 37f, 0f),
                    Vector3.one * (i % 3 == 0 ? 0.14f : 0.24f), mats);
            }
        }

        private static void PlaceEarthTrailPatch(
            Transform parent, string name, Vector3 pos, float yawDeg, Vector2 size, Material mat)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Collider col = quad.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = pos;
            quad.transform.localRotation = Quaternion.Euler(90f, yawDeg, 0f);
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            Renderer r = quad.GetComponent<Renderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = true;
            }
        }

        private static void PlaceUnderbelly(Transform parent, string name, Vector3 topCenter, Vector3 scale, float yawDeg, Material mat)
        {
            M39StylizedAssetBinder.CreateM310bProp(parent, "CliffUnderbelly_Asymmetric.fbx", name,
                topCenter, Quaternion.Euler(0f, yawDeg, 0f), scale, mat, PrimitiveType.Cube, scale * 0.7f);
        }

        private static void PlaceButtress(Transform parent, string name, Vector3 topPos, float yawDeg, Vector3 scale, Material mat)
        {
            M39StylizedAssetBinder.CreateM310bProp(parent, "CliffRock_Buttress.fbx", name,
                topPos, Quaternion.Euler(0f, yawDeg, 0f), scale, mat);
        }

        private static void BuildTrailLantern(Transform parent, string name, Vector3 basePos, M3IslandEnvironmentBuilder.Palette pal)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = basePos;
            M39StylizedAssetBinder.CreateStylizedProp(root.transform, "StylizedLantern_Stone.fbx", "Post",
                Vector3.zero, Quaternion.identity, Vector3.one * 0.88f, pal.TrimStone);
            M39StylizedAssetBinder.CreateStylizedProp(root.transform, "StylizedLantern_Core.fbx", "Lamp",
                Vector3.zero, Quaternion.identity, Vector3.one * 0.88f, pal.LanternWarm);
        }

        private static float RampSurfaceY(float z)
            => Mathf.Lerp(8.0f, 0.0f, Mathf.InverseLerp(-23.0f, -7.0f, z));

        private static void InstantiateQuaternius(
            Transform parent,
            string folder,
            string fbxName,
            string instanceName,
            Vector3 localPos,
            Quaternion localRot,
            Vector3 localScale,
            ObservatoryMats mats,
            bool sakuraOverride = false)
        {
            string path = $"{folder}/{fbxName}";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) return;

            // Wrap instantiated FBX in a clean holder so Unity's imported root rotation (-90 X on Z-up Props)
            // and root scale (e.g. Crate_Wooden 0.78) are always preserved verbatim.
            var holder = new GameObject(instanceName);
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = localPos;
            holder.transform.localRotation = localRot;
            holder.transform.localScale = localScale;

            GameObject inst = (GameObject)UnityEngine.Object.Instantiate(prefab, holder.transform);
            inst.name = prefab.name;
            inst.transform.localPosition = Vector3.zero;

            Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++) UnityEngine.Object.DestroyImmediate(cols[i]);

            Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] src = renderers[r].sharedMaterials;
                if (src == null || src.Length == 0) continue;
                Material[] dst = new Material[src.Length];
                for (int m = 0; m < src.Length; m++)
                {
                    string slotName = src[m] != null ? src[m].name : string.Empty;
                    dst[m] = ResolveQuaterniusMaterial(slotName, mats, sakuraOverride);
                }

                renderers[r].sharedMaterials = dst;
            }
        }

        private static Material ResolveQuaterniusMaterial(string slotName, ObservatoryMats mats, bool sakuraOverride)
        {
            if (slotName.IndexOf("Bark", StringComparison.OrdinalIgnoreCase) >= 0) return mats.Bark;
            if (slotName.IndexOf("Leaves_Pine", StringComparison.OrdinalIgnoreCase) >= 0) return mats.LeavesPine;
            if (slotName.IndexOf("Leaves_Twisted", StringComparison.OrdinalIgnoreCase) >= 0) return mats.LeavesTwisted;
            if (slotName.IndexOf("Leaves_Normal", StringComparison.OrdinalIgnoreCase) >= 0)
                return sakuraOverride ? mats.LeavesSakura : mats.LeavesEmerald;
            if (slotName.IndexOf("Flowers", StringComparison.OrdinalIgnoreCase) >= 0) return mats.Flowers;
            if (slotName.IndexOf("Grass", StringComparison.OrdinalIgnoreCase) >= 0) return mats.Grass;
            if (slotName.IndexOf("Leaves", StringComparison.OrdinalIgnoreCase) >= 0) return mats.LeavesGeneric;
            if (slotName.IndexOf("PathRocks", StringComparison.OrdinalIgnoreCase) >= 0) return mats.PathRocks;
            if (slotName.IndexOf("Rocks", StringComparison.OrdinalIgnoreCase) >= 0) return mats.Rocks;
            if (slotName.IndexOf("MI_Trim_Metal", StringComparison.OrdinalIgnoreCase) >= 0) return mats.PropMetal;
            if (slotName.IndexOf("MI_Trim_Props", StringComparison.OrdinalIgnoreCase) >= 0) return mats.PropVertex;
            if (slotName.IndexOf("MI_Page", StringComparison.OrdinalIgnoreCase) >= 0) return mats.Parchment;
            if (slotName.IndexOf("MI_Trim_Furniture", StringComparison.OrdinalIgnoreCase) >= 0) return mats.PropFurniture;
            return mats.LeavesTwisted;
        }

        private static ObservatoryMats EnsureMaterials(M3IslandEnvironmentBuilder.Palette pal)
        {
            string natTex = M39StylizedAssetBinder.QuaterniusNatureDir + "/Textures/";
            string propTex = M39StylizedAssetBinder.QuaterniusPropsDir + "/Textures/";
            Texture2D earthPatch = EnsureEarthTrailTexture();

            return new ObservatoryMats
            {
                CloudBank = EnsureCustomShaderMat("M310b_CloudBank", "ContextIsles/StylizedCloudBank", m =>
                {
                    m.SetColor("_TopColor", new Color(1.00f, 0.98f, 0.94f, 0.94f));
                    m.SetColor("_MidColor", new Color(0.84f, 0.92f, 1.00f, 0.88f));
                    m.SetColor("_ShadowColor", new Color(0.56f, 0.72f, 0.94f, 0.82f));
                    m.SetColor("_RimColor", new Color(1.12f, 1.08f, 0.98f, 1.0f));
                    m.SetFloat("_RimStrength", 0.45f);
                    m.SetFloat("_SoftFade", 0.72f);
                    m.SetFloat("_SwaySpeed", 0.40f);
                    m.SetFloat("_SwayAmp", 0.14f);
                }),
                PorchTimber = EnsureUrpTexturedMat("M310b_PorchTimber", null, new Color(0.58f, 0.37f, 0.22f, 1f), 0.18f, false),
                PorchRoof = EnsureUrpTexturedMat("M310b_PorchRoof", null, new Color(0.24f, 0.36f, 0.56f, 1f), 0.28f, false),
                BrassGold = EnsureUrpTexturedMat("M310b_BrassGold", null, new Color(0.92f, 0.75f, 0.38f, 1f), 0.62f, false, metallic: 0.55f),
                BrokenRingGold = EnsureEmissiveGoldMat("M310b_BrokenRingGold", new Color(0.95f, 0.79f, 0.42f, 1f), new Color(0.42f, 0.29f, 0.08f, 1f)),
                ObservatoryStone = pal.TrimStone,
                Parchment = EnsureUrpTexturedMat("M310b_Parchment", null, new Color(0.96f, 0.92f, 0.82f, 1f), 0.12f, false),
                // Untextured warm weathered sandstone/limestone so StonePath_CurvedSlab never samples green UV corners.
                Flagstone = EnsureUrpTexturedMat("M310b_Flagstone", null, new Color(0.78f, 0.72f, 0.63f, 1f), 0.12f, false),
                EarthTrail = EnsureEarthTrailMat("M310b_EarthTrail", earthPatch, new Color(1.0f, 1.0f, 1.0f, 0.92f)),
                EarthTrailSoft = EnsureEarthTrailMat("M310b_EarthTrailSoft", earthPatch, new Color(1.0f, 1.0f, 1.0f, 0.56f)),
                Bark = EnsureUrpTexturedMat("M310b_QBark", natTex + "Bark_NormalTree.png", new Color(0.96f, 0.90f, 0.84f, 1f), 0.10f, false),
                LeavesEmerald = EnsureUrpTexturedMat("M310b_QLeavesEmerald", natTex + "Leaves_NormalTree_C.png", new Color(0.98f, 1.04f, 0.92f, 1f), 0.12f, true),
                LeavesSakura = EnsureUrpTexturedMat("M310b_QLeavesSakura", natTex + "Leaves_NormalTree.png", new Color(1.00f, 0.76f, 0.86f, 1f), 0.14f, true),
                LeavesPine = EnsureUrpTexturedMat("M310b_QLeavesPine", natTex + "Leaf_Pine_C.png", new Color(0.96f, 1.04f, 0.96f, 1f), 0.12f, true),
                LeavesTwisted = EnsureUrpTexturedMat("M310b_QLeavesTwisted", natTex + "Leaves_TwistedTree_C.png", new Color(0.96f, 1.05f, 0.92f, 1f), 0.12f, true),
                LeavesGeneric = EnsureUrpTexturedMat("M310b_QLeavesGeneric", natTex + "Leaves.png", new Color(0.96f, 1.04f, 0.90f, 1f), 0.12f, true),
                Flowers = EnsureUrpTexturedMat("M310b_QFlowers", natTex + "Flowers.png", new Color(0.96f, 0.92f, 0.95f, 1f), 0.14f, true),
                Grass = EnsureUrpTexturedMat("M310b_QGrass", natTex + "Grass.png", new Color(0.96f, 1.06f, 0.90f, 1f), 0.10f, true),
                Rocks = EnsureUrpTexturedMat("M310b_QRocks", natTex + "Rocks_Diffuse.png", new Color(1.18f, 1.14f, 1.06f, 1f), 0.14f, false),
                // Warm sunlit sandstone matching ramp flagstones (PathRocks_Diffuse.png is dark moss-grey RGB 0.30/0.35/0.23).
                PathRocks = EnsureUrpTexturedMat("M310b_QPathRocks", null, new Color(0.81f, 0.75f, 0.66f, 1f), 0.14f, false),
                PropFurniture = EnsureUrpTexturedMat("M310b_QPropFurniture", propTex + "T_Trim_Furniture_BaseColor.png", Color.white, 0.22f, false),
                PropMetal = EnsureUrpTexturedMat("M310b_QPropMetal", propTex + "T_Trim_Metal_BaseColor.png", Color.white, 0.55f, false, metallic: 0.45f),
                PropVertex = EnsureUrpTexturedMat("M310b_QPropProps", propTex + "T_Trim_Props_BaseColor.png", Color.white, 0.20f, false)
            };
        }

        private static Material EnsureUrpTexturedMat(
            string matName, string texAssetPath, Color baseColor, float smoothness, bool alphaClip, float metallic = 0f)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;

            Texture2D tex = !string.IsNullOrEmpty(texAssetPath) ? AssetDatabase.LoadAssetAtPath<Texture2D>(texAssetPath) : null;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            else mat.color = baseColor;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

            if (alphaClip)
            {
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
                if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.45f);
                if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else
            {
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
                if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 2f);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)RenderQueue.Geometry;
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material EnsureEmissiveGoldMat(string matName, Color baseColor, Color emissionColor)
        {
            Material mat = EnsureUrpTexturedMat(matName, null, baseColor, 0.64f, false, metallic: 0.52f);
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emissionColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D EnsureEarthTrailTexture()
        {
            string assetPath = $"{M0SceneSetupTool.MaterialsDir}/M310b_EarthTrailPatch.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (existing != null) return existing;

            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y / (float)(size - 1)) * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float u = (x / (float)(size - 1)) * 2f - 1f;
                    float nLow = ValueNoise2D(u * 3.2f + 11.4f, v * 3.2f + 7.2f);
                    float nMid = ValueNoise2D(u * 8.5f + 23.1f, v * 8.5f + 19.7f);
                    float nFine = ValueNoise2D(u * 26.0f + 5.3f, v * 26.0f + 31.8f);
                    float dist = Mathf.Sqrt((u * u) / 0.82f + (v * v) / 0.78f);
                    float noisyEdge = dist + (nLow - 0.5f) * 0.28f + (nMid - 0.5f) * 0.14f;
                    float alpha = 1f - SmoothStep(0.42f, 0.94f, noisyEdge);
                    // Force clean 0-alpha perimeter to prevent any clamp-border line.
                    float borderMask = 1f - SmoothStep(0.86f, 0.98f, Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)));
                    alpha *= borderMask;

                    Color baseSand = new Color(0.76f, 0.69f, 0.56f, 1f);
                    Color warmOchre = new Color(0.67f, 0.59f, 0.45f, 1f);
                    Color gravelSpeck = new Color(0.87f, 0.82f, 0.72f, 1f);
                    Color c = Color.Lerp(warmOchre, baseSand, nLow * 0.65f + nMid * 0.35f);
                    float pebble = SmoothStep(0.74f, 0.88f, nFine);
                    c = Color.Lerp(c, gravelSpeck, pebble * 0.55f);
                    pixels[y * size + x] = new Color(c.r, c.g, c.b, Mathf.Clamp01(alpha));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetPath));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);

            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material EnsureEarthTrailMat(string matName, Texture2D patchTex, Color tint)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;

            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", patchTex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", tint);
            else mat.color = tint;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.06f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
            if (mat.HasProperty("_ReceiveShadows")) mat.SetFloat("_ReceiveShadows", 1f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            // Draw below ContactShadow (2950) & danger telegraphs (3000) so feet shadows & red circles always read clearly on top.
            mat.renderQueue = (int)RenderQueue.Transparent - 60;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static float ValueNoise2D(float x, float y)
        {
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float xf = x - xi;
            float yf = y - yi;
            xf = xf * xf * (3f - 2f * xf);
            yf = yf * yf * (3f - 2f * yf);
            float a = Hash2(xi, yi);
            float b = Hash2(xi + 1, yi);
            float c = Hash2(xi, yi + 1);
            float d = Hash2(xi + 1, yi + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, xf), Mathf.Lerp(c, d, xf), yf);
        }

        private static float Hash2(int x, int y)
        {
            uint h = unchecked((uint)x * 374761393u + (uint)y * 668265263u);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0x00FFFFFFu) / 16777215f;
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static Material EnsureCustomShaderMat(string matName, string shaderName, Action<Material> configure)
        {
            string path = $"{M0SceneSetupTool.MaterialsDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            configure?.Invoke(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
