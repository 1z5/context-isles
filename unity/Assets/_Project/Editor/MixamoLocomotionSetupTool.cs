using System;
using System.IO;
using ContextIsles.Runtime.Characters;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ContextIsles.Editor
{
    public static class MixamoLocomotionSetupTool
    {
        public const string MixamoDir = "Assets/AssetsRestricted/FreeLicensed/Mixamo";
        public const string ControllerPath = MixamoDir + "/Locomotion_Local.controller";

        internal struct ClipSpec
        {
            public readonly string FileName;
            public readonly string ClipName;
            public readonly bool Loop;
            public readonly bool KeepOriginalPositionY;

            public ClipSpec(string fileName, string clipName, bool loop, bool keepOriginalPositionY)
            {
                FileName = fileName;
                ClipName = clipName;
                Loop = loop;
                KeepOriginalPositionY = keepOriginalPositionY;
            }
        }

        private static readonly ClipSpec[] RequiredClips =
        {
            new ClipSpec("Idle.fbx", "Idle", loop: true, keepOriginalPositionY: false),
            new ClipSpec("Run.fbx", "Run", loop: true, keepOriginalPositionY: false),
            new ClipSpec("Jump.fbx", "Jump", loop: false, keepOriginalPositionY: true),
            new ClipSpec("Fall.fbx", "Fall", loop: true, keepOriginalPositionY: false),
            new ClipSpec("Dodge.fbx", "Dodge", loop: false, keepOriginalPositionY: false)
        };

        [MenuItem("ContextIsles/M0/Configure Mixamo Clips & Build Locomotion Controller")]
        public static void ConfigureAllIfPresent()
        {
            bool allPresent = true;
            for (int i = 0; i < RequiredClips.Length; i++)
            {
                string path = MixamoDir + "/" + RequiredClips[i].FileName;
                if (!File.Exists(path))
                {
                    Debug.Log($"[ContextIsles Mixamo] Missing clip '{path}'. Skipping controller generation (clean-clone safe).");
                    allPresent = false;
                }
            }

            if (!allPresent)
            {
                return;
            }

            AssetDatabase.Refresh();

            AnimationClip[] clips = new AnimationClip[RequiredClips.Length];
            for (int i = 0; i < RequiredClips.Length; i++)
            {
                ClipSpec spec = RequiredClips[i];
                string assetPath = MixamoDir + "/" + spec.FileName;
                ConfigureFbxImporter(assetPath, spec);
                clips[i] = ExtractPrimaryClip(assetPath);
                if (clips[i] == null)
                {
                    throw new InvalidOperationException($"Failed to extract AnimationClip from '{assetPath}'.");
                }

                Debug.Log($"[ContextIsles Mixamo] Configured '{spec.ClipName}' ({clips[i].length:F2}s, loop={spec.Loop}) from '{assetPath}'.");
            }

            AnimatorController controller = BuildController(clips[0], clips[1], clips[2], clips[3], clips[4]);
            MixamoCombatLayerBuilder.TryAddCombatStates(controller);
            BindControllerToLocalRegistry(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ContextIsles Mixamo] Built and bound '{ControllerPath}'.");
        }

        public static void ConfigureAllAndRebuildM0()
        {
            // Ensure local VRM is healthy first (recovers cleanly from cold-cache Shader import race).
            bool vrmOk = LocalVrmIntegrityGuard.EnsureLocalVrmHealthy(allowAutoReimport: true);
            if (!vrmOk)
            {
                throw new InvalidOperationException("Local VRM integrity check failed before M0 rebuild.");
            }

            ConfigureAllIfPresent();
            M0SceneSetupTool.BuildM0AssetsAndScenes();
        }

        internal static void ConfigureFbxImporter(string assetPath, ClipSpec spec)
        {
            ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"Asset at '{assetPath}' is not imported via ModelImporter.");
            }

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            // Force re-read of default clips so clipAnimations is populated accurately.
            ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
            if (defaults == null || defaults.Length == 0)
            {
                importer.SaveAndReimport();
                importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                defaults = importer != null ? importer.defaultClipAnimations : null;
            }

            if (defaults == null || defaults.Length == 0)
            {
                throw new InvalidOperationException($"No animation take found in '{assetPath}'. Make sure it is an FBX animation export.");
            }

            ModelImporterClipAnimation[] configured = new ModelImporterClipAnimation[defaults.Length];
            for (int i = 0; i < defaults.Length; i++)
            {
                ModelImporterClipAnimation clip = defaults[i];
                if (defaults.Length == 1)
                {
                    clip.name = spec.ClipName;
                }

                clip.loopTime = spec.Loop;
                clip.loopPose = spec.Loop;
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalPositionXZ = true;
                clip.lockRootHeightY = true;
                clip.keepOriginalPositionY = spec.KeepOriginalPositionY;
                clip.heightFromFeet = !spec.KeepOriginalPositionY;
                configured[i] = clip;
            }

            importer.clipAnimations = configured;
            importer.SaveAndReimport();
        }

        internal static AnimationClip ExtractPrimaryClip(string assetPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                AnimationClip clip = assets[i] as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    return clip;
                }
            }

            return null;
        }

        private static AnimatorController BuildController(
            AnimationClip idleClip,
            AnimationClip runClip,
            AnimationClip jumpClip,
            AnimationClip fallClip,
            AnimationClip dodgeClip)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            {
                AssetDatabase.DeleteAsset(ControllerPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsGrounded",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = true
            });
            controller.AddParameter("VerticalVelocity", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsDodging", AnimatorControllerParameterType.Bool);
            controller.AddParameter("JumpTrigger", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("DodgeTrigger", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            BlendTree blendTree;
            AnimatorState locomotionState = controller.CreateBlendTreeInController("Locomotion", out blendTree, 0);
            blendTree.name = "LocomotionBlendTree";
            blendTree.blendType = BlendTreeType.Simple1D;
            blendTree.blendParameter = "Speed";
            blendTree.useAutomaticThresholds = false;
            blendTree.AddChild(idleClip, 0f);
            string walkFbxPath = QuaterniusDailyAnimSetupTool.AnimationsDir + "/UAL_Walk_Loop.fbx";
            AnimationClip walkClip = File.Exists(walkFbxPath) ? ExtractPrimaryClip(walkFbxPath) : null;
            if (walkClip != null)
            {
                blendTree.AddChild(walkClip, 0.29f);
                ChildMotion[] children = blendTree.children;
                children[1].timeScale = 1.35f;
                blendTree.children = children;
                Debug.Log($"[ContextIsles Mixamo] Added 3-point walk clip '{walkClip.name}' ({walkClip.length:F2}s) at threshold 0.29 (timeScale=1.35).");
            }
            blendTree.AddChild(runClip, 1f);
            sm.defaultState = locomotionState;

            AnimatorState jumpState = sm.AddState("Jump", new Vector3(320f, -60f, 0f));
            jumpState.motion = jumpClip;

            AnimatorState fallState = sm.AddState("Fall", new Vector3(320f, 60f, 0f));
            fallState.motion = fallClip;

            AnimatorState dodgeState = sm.AddState("Dodge", new Vector3(320f, 180f, 0f));
            dodgeState.motion = dodgeClip;
            // Play 1.167s roll at 2.4x (~0.486s, exit ~0.41s) so consecutive dodges (0.60s cooldown)
            // complete cleanly before re-triggering and never leave a delayed phantom roll.
            dodgeState.speed = 2.4f;

            // AnyState -> Dodge
            AnimatorStateTransition anyToDodge = sm.AddAnyStateTransition(dodgeState);
            anyToDodge.hasExitTime = false;
            anyToDodge.duration = 0.05f;
            anyToDodge.canTransitionToSelf = true;
            anyToDodge.AddCondition(AnimatorConditionMode.If, 0f, "DodgeTrigger");

            // AnyState -> Jump
            AnimatorStateTransition anyToJump = sm.AddAnyStateTransition(jumpState);
            anyToJump.hasExitTime = false;
            anyToJump.duration = 0.05f;
            anyToJump.canTransitionToSelf = false;
            anyToJump.AddCondition(AnimatorConditionMode.If, 0f, "JumpTrigger");

            // Locomotion -> Fall
            AnimatorStateTransition locoToFall = locomotionState.AddTransition(fallState);
            locoToFall.hasExitTime = false;
            locoToFall.duration = 0.10f;
            locoToFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            locoToFall.AddCondition(AnimatorConditionMode.Less, -0.5f, "VerticalVelocity");

            // Jump -> Fall (after takeoff arc)
            AnimatorStateTransition jumpToFall = jumpState.AddTransition(fallState);
            jumpToFall.hasExitTime = true;
            jumpToFall.exitTime = 0.72f;
            jumpToFall.duration = 0.10f;

            // Jump -> Locomotion (quick land onto platform)
            AnimatorStateTransition jumpToLoco = jumpState.AddTransition(locomotionState);
            jumpToLoco.hasExitTime = false;
            jumpToLoco.duration = 0.08f;
            jumpToLoco.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            jumpToLoco.AddCondition(AnimatorConditionMode.Less, 0.1f, "VerticalVelocity");

            // Fall -> Locomotion
            AnimatorStateTransition fallToLoco = fallState.AddTransition(locomotionState);
            fallToLoco.hasExitTime = false;
            fallToLoco.duration = 0.08f;
            fallToLoco.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            // Dodge -> Locomotion
            AnimatorStateTransition dodgeToLoco = dodgeState.AddTransition(locomotionState);
            dodgeToLoco.hasExitTime = true;
            dodgeToLoco.exitTime = 0.85f;
            dodgeToLoco.duration = 0.08f;

            // Dodge -> Fall if rolling off a ledge
            AnimatorStateTransition dodgeToFall = dodgeState.AddTransition(fallState);
            dodgeToFall.hasExitTime = false;
            dodgeToFall.duration = 0.08f;
            dodgeToFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            dodgeToFall.AddCondition(AnimatorConditionMode.Less, -1.0f, "VerticalVelocity");

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void BindControllerToLocalRegistry(AnimatorController controller)
        {
            CharacterOverrideRegistrySO registry = AssetDatabase.LoadAssetAtPath<CharacterOverrideRegistrySO>(
                CharacterAvatarSpawner.LocalOverridesAssetPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<CharacterOverrideRegistrySO>();
                AssetDatabase.CreateAsset(registry, CharacterAvatarSpawner.LocalOverridesAssetPath);
            }

            registry.SetDefaultLocomotionControllerForEditor(controller);
            EditorUtility.SetDirty(registry);
        }
    }
}
