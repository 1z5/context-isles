using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Companion;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.Photo;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Attaches Phase C1a independent daily residents (DeepSeek + Claude) and companion systems
    /// to MainIsland.unity without creating a duplicate CampPartnerNpc entity.
    /// </summary>
    public static class M4CompanionSceneSetupTool
    {
        public static readonly Vector3 DeepSeekCampPosition = new Vector3(0f, 8.08f, -37.0f);
        public const float DeepSeekCampYaw = 0f;
        public static readonly Vector3 ClaudeDeskPosition = new Vector3(3.55f, 8.05f, -27.25f);
        public const float ClaudeDeskYaw = -155f;

        public static void AttachToScene(
            GameObject systems,
            Camera cam,
            SimpleOrbitCameraRig orbitRig,
            CombatEventBus eventBus,
            CombatHudController combatHud,
            MainIslandExpeditionController expedition,
            PartyCharacterSwitcher combatSwitcher,
            CharacterBaseSO deepSeekSo,
            CharacterBaseSO claudeSo,
            StylizedVisualLibrarySO visualLibrary,
            IslandAtmosphereController atmosphere = null,
            IslandAudioDirector audioDirector = null)
        {
            var residentsRoot = new GameObject("DailyResidents");

            IslandResidentRegistry registry = systems.AddComponent<IslandResidentRegistry>();
            DailyModeCoordinator dailyCoordinator = systems.AddComponent<DailyModeCoordinator>();
            DailyPossessionController possession = systems.AddComponent<DailyPossessionController>();
            DailyCompanionHudOverlay dailyHud = systems.AddComponent<DailyCompanionHudOverlay>();
            CampReadingInteractionDirector readingDirector = systems.AddComponent<CampReadingInteractionDirector>();
            FreeObservePhotoController photoController = systems.AddComponent<FreeObservePhotoController>();

            IslandCharacterActor deepSeekActor = CreateResident(
                residentsRoot.transform,
                "Resident_DeepSeek",
                deepSeekSo,
                DeepSeekCampPosition,
                DeepSeekCampYaw,
                supportsDeskReading: false,
                cam.transform,
                eventBus,
                visualLibrary,
                possession,
                dailyCoordinator,
                audioDirector,
                walkOverrideClip: null);

            AnimationClip formalWalkClip = AssetDatabase.LoadAllAssetsAtPath(
                QuaterniusDailyAnimSetupTool.AnimationsDir + "/UAL_Walk_Formal_Loop.fbx") is Object[] objs
                ? FindFirstRealClip(objs)
                : null;

            IslandCharacterActor claudeActor = CreateResident(
                residentsRoot.transform,
                "Resident_Claude",
                claudeSo,
                ClaudeDeskPosition,
                ClaudeDeskYaw,
                supportsDeskReading: true,
                cam.transform,
                eventBus,
                visualLibrary,
                possession,
                dailyCoordinator,
                audioDirector,
                walkOverrideClip: formalWalkClip);

            registry.Register(deepSeekActor);
            registry.Register(claudeActor);

            possession.ConfigureForSetup(
                registry,
                dailyCoordinator,
                orbitRig,
                combatHud,
                eventBus,
                CharacterIds.DeepSeek,
                expedition);

            readingDirector.ConfigureForSetup(registry, possession, dailyCoordinator, expedition, audioDirector, orbitRig);
            photoController.ConfigureForSetup(possession, dailyCoordinator, expedition, orbitRig, cam, atmosphere, audioDirector);
            readingDirector.SetFreeObserveActiveQuery(() => photoController.IsActive);

            dailyHud.ConfigureForSetup(expedition, possession, combatHud, readingDirector, photoController);
            combatHud.SetExpeditionForEditor(expedition);
            expedition.SetDailyCoordinatorForTest(dailyCoordinator);
            expedition.SetCombatSwitcherForTest(combatSwitcher);
            expedition.SetFreeObservePhotoController(photoController);

            // Start the camera framing on the initial possessed daily resident.
            orbitRig.SetTargetForEditor(deepSeekActor.transform, 0f, 17f, 5.0f);
        }

        private static IslandCharacterActor CreateResident(
            Transform parent,
            string goName,
            CharacterBaseSO characterData,
            Vector3 worldPos,
            float yawDegrees,
            bool supportsDeskReading,
            Transform camTransform,
            CombatEventBus eventBus,
            StylizedVisualLibrarySO visualLibrary,
            DailyPossessionController possession,
            DailyModeCoordinator dailyCoordinator,
            IslandAudioDirector audioDirector,
            AnimationClip walkOverrideClip)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDegrees, 0f));

            CharacterController cc = go.AddComponent<CharacterController>();
            cc.height = characterData.TargetHeightMeters;
            cc.radius = 0.28f;
            cc.center = new Vector3(0f, characterData.TargetHeightMeters * 0.5f, 0f);
            cc.slopeLimit = 50f;
            cc.stepOffset = 0.45f;
            cc.skinWidth = 0.02f;

            var visualAnchor = new GameObject("VisualAnchor");
            visualAnchor.transform.SetParent(go.transform, false);
            visualAnchor.transform.localPosition = new Vector3(0f, -0.02f, 0f);

            CharacterAvatarSpawner spawner = go.AddComponent<CharacterAvatarSpawner>();
            spawner.ConfigureForEditor(characterData, visualAnchor.transform, true);

            ThirdPersonMover mover = go.AddComponent<ThirdPersonMover>();
            mover.SetCameraTransformForEditor(camTransform);

            CharacterLocomotionAnimator loco = go.AddComponent<CharacterLocomotionAnimator>();
            if (walkOverrideClip != null) loco.SetWalkStyleOverrideForEditor(walkOverrideClip);
            CharacterExpressionController expr = go.AddComponent<CharacterExpressionController>();
            expr.ConfigureEventBusForEditor(eventBus);

            CampPartnerPerformanceDirector perf = go.AddComponent<CampPartnerPerformanceDirector>();
            perf.Configure(expr, null, visualLibrary, audioDirector);

            IslandWorldInteractable interactable = go.AddComponent<IslandWorldInteractable>();
            interactable.ConfigureForEditor(
                WorldInteractableKind.CampPartnerNpc,
                "partner_" + characterData.CharacterId,
                $"[F] 与 {characterData.DisplayName} 交谈",
                3.6f);

            IslandCharacterActor actor = go.AddComponent<IslandCharacterActor>();
            actor.ConfigureForSetup(
                characterData,
                spawner,
                mover,
                loco,
                expr,
                perf,
                interactable,
                eventBus,
                visualLibrary,
                supportsDeskReading,
                worldPos,
                yawDegrees);

            CompanionActorBrain brain = go.AddComponent<CompanionActorBrain>();
            brain.ConfigurePossession(possession);
            DailyFootstepAudioDriver footsteps = go.AddComponent<DailyFootstepAudioDriver>();
            footsteps.ConfigureForSetup(audioDirector, dailyCoordinator, actor);
            return actor;
        }

        private static AnimationClip FindFirstRealClip(Object[] assets)
        {
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", System.StringComparison.Ordinal))
                {
                    return clip;
                }
            }

            return null;
        }
    }
}
