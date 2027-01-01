using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Configures C1b daily-life CC0/MIT assets under Assets/AssetsFree/:
    /// - 15 curated Quaternius UAL 1 & 2 Humanoid FBX clips (with explicit Unreal->Unity HumanDescription fallback)
    /// - Curated Kenney RpgAudio & ImpactSounds Ogg Vorbis foley clips (mono, DecompressOnLoad)
    /// - Procedural MIT stereo breeze ambience loop (CompressedInMemory, Vorbis)
    /// Safe and self-contained for clean-clone public builds (zero AssetsRestricted references).
    /// </summary>
    public static class QuaterniusDailyAnimSetupTool
    {
        public const string AnimationsDir = "Assets/AssetsFree/ThirdParty/Quaternius/Animations";
        public const string RpgAudioDir = "Assets/AssetsFree/ThirdParty/Kenney/RpgAudio";
        public const string ImpactSoundsDir = "Assets/AssetsFree/ThirdParty/Kenney/ImpactSounds";
        public const string AmbientAudioPath = "Assets/AssetsFree/Audio/Ambient/amb_observatory_breeze.wav";

        public readonly struct AnimClipSpec
        {
            public readonly string FileName;
            public readonly string ClipName;
            public readonly bool Loop;

            public AnimClipSpec(string fileName, string clipName, bool loop)
            {
                FileName = fileName;
                ClipName = clipName;
                Loop = loop;
            }
        }

        public static readonly AnimClipSpec[] DailyClips =
        {
            new AnimClipSpec("UAL_Idle_Loop.fbx", "UAL_Idle_Loop", loop: true),
            new AnimClipSpec("UAL_Walk_Loop.fbx", "UAL_Walk_Loop", loop: true),
            new AnimClipSpec("UAL_Walk_Formal_Loop.fbx", "UAL_Walk_Formal_Loop", loop: true),
            new AnimClipSpec("UAL_Idle_LookAround_Loop.fbx", "UAL_Idle_LookAround_Loop", loop: true),
            new AnimClipSpec("UAL_Idle_Talking_Loop.fbx", "UAL_Idle_Talking_Loop", loop: true),
            new AnimClipSpec("UAL_Sitting_Idle_Loop.fbx", "UAL_Sitting_Idle_Loop", loop: true),
            new AnimClipSpec("UAL_Sitting_Nodding_Loop.fbx", "UAL_Sitting_Nodding_Loop", loop: true),
            new AnimClipSpec("UAL_Sitting_Talking_Loop.fbx", "UAL_Sitting_Talking_Loop", loop: true),
            new AnimClipSpec("UAL_Turn90_L.fbx", "UAL_Turn90_L", loop: false),
            new AnimClipSpec("UAL_Turn90_R.fbx", "UAL_Turn90_R", loop: false),
            new AnimClipSpec("UAL_Idle_Rail_Loop.fbx", "UAL_Idle_Rail_Loop", loop: true),
            new AnimClipSpec("UAL_Idle_Rail_Call.fbx", "UAL_Idle_Rail_Call", loop: false),
            new AnimClipSpec("UAL_Idle_FoldArms_Loop.fbx", "UAL_Idle_FoldArms_Loop", loop: true),
            new AnimClipSpec("UAL_Surprise.fbx", "UAL_Surprise", loop: false),
            new AnimClipSpec("UAL_Yes.fbx", "UAL_Yes", loop: false),
        };

        private static readonly (HumanBodyBones Human, string SourceBone)[] UnrealHumanoidMap =
        {
            (HumanBodyBones.Hips, "pelvis"),
            (HumanBodyBones.Spine, "spine_01"),
            (HumanBodyBones.Chest, "spine_02"),
            (HumanBodyBones.UpperChest, "spine_03"),
            (HumanBodyBones.Neck, "neck_01"),
            (HumanBodyBones.Head, "Head"),
            (HumanBodyBones.LeftShoulder, "clavicle_l"),
            (HumanBodyBones.LeftUpperArm, "upperarm_l"),
            (HumanBodyBones.LeftLowerArm, "lowerarm_l"),
            (HumanBodyBones.LeftHand, "hand_l"),
            (HumanBodyBones.RightShoulder, "clavicle_r"),
            (HumanBodyBones.RightUpperArm, "upperarm_r"),
            (HumanBodyBones.RightLowerArm, "lowerarm_r"),
            (HumanBodyBones.RightHand, "hand_r"),
            (HumanBodyBones.LeftUpperLeg, "thigh_l"),
            (HumanBodyBones.LeftLowerLeg, "calf_l"),
            (HumanBodyBones.LeftFoot, "foot_l"),
            (HumanBodyBones.LeftToes, "ball_l"),
            (HumanBodyBones.RightUpperLeg, "thigh_r"),
            (HumanBodyBones.RightLowerLeg, "calf_r"),
            (HumanBodyBones.RightFoot, "foot_r"),
            (HumanBodyBones.RightToes, "ball_r"),
            // Fingers (30 bones)
            (HumanBodyBones.LeftThumbProximal, "thumb_01_l"),
            (HumanBodyBones.LeftThumbIntermediate, "thumb_02_l"),
            (HumanBodyBones.LeftThumbDistal, "thumb_03_l"),
            (HumanBodyBones.LeftIndexProximal, "index_01_l"),
            (HumanBodyBones.LeftIndexIntermediate, "index_02_l"),
            (HumanBodyBones.LeftIndexDistal, "index_03_l"),
            (HumanBodyBones.LeftMiddleProximal, "middle_01_l"),
            (HumanBodyBones.LeftMiddleIntermediate, "middle_02_l"),
            (HumanBodyBones.LeftMiddleDistal, "middle_03_l"),
            (HumanBodyBones.LeftRingProximal, "ring_01_l"),
            (HumanBodyBones.LeftRingIntermediate, "ring_02_l"),
            (HumanBodyBones.LeftRingDistal, "ring_03_l"),
            (HumanBodyBones.LeftLittleProximal, "pinky_01_l"),
            (HumanBodyBones.LeftLittleIntermediate, "pinky_02_l"),
            (HumanBodyBones.LeftLittleDistal, "pinky_03_l"),
            (HumanBodyBones.RightThumbProximal, "thumb_01_r"),
            (HumanBodyBones.RightThumbIntermediate, "thumb_02_r"),
            (HumanBodyBones.RightThumbDistal, "thumb_03_r"),
            (HumanBodyBones.RightIndexProximal, "index_01_r"),
            (HumanBodyBones.RightIndexIntermediate, "index_02_r"),
            (HumanBodyBones.RightIndexDistal, "index_03_r"),
            (HumanBodyBones.RightMiddleProximal, "middle_01_r"),
            (HumanBodyBones.RightMiddleIntermediate, "middle_02_r"),
            (HumanBodyBones.RightMiddleDistal, "middle_03_r"),
            (HumanBodyBones.RightRingProximal, "ring_01_r"),
            (HumanBodyBones.RightRingIntermediate, "ring_02_r"),
            (HumanBodyBones.RightRingDistal, "ring_03_r"),
            (HumanBodyBones.RightLittleProximal, "pinky_01_r"),
            (HumanBodyBones.RightLittleIntermediate, "pinky_02_r"),
            (HumanBodyBones.RightLittleDistal, "pinky_03_r"),
        };

        [MenuItem("ContextIsles/C1b/Configure Quaternius Daily Animations & CC0 Audio")]
        public static void ConfigureAllDailyAssetsBatch()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            for (int i = 0; i < DailyClips.Length; i++)
            {
                ConfigureAndValidateAnimation(DailyClips[i]);
            }

            int foleyCount = 0;
            foleyCount += ConfigureFoleyFolder(RpgAudioDir);
            foleyCount += ConfigureFoleyFolder(ImpactSoundsDir);
            ConfigureAmbientClip(AmbientAudioPath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log(
                $"[ContextIsles C1b] Configured {DailyClips.Length} Humanoid daily animations, " +
                $"{foleyCount} foley OGG clips, and '{AmbientAudioPath}'.");
        }

        private static void ConfigureAndValidateAnimation(AnimClipSpec spec)
        {
            string assetPath = AnimationsDir + "/" + spec.FileName;
            if (!File.Exists(assetPath))
            {
                throw new FileNotFoundException($"Missing Quaternius animation FBX at '{assetPath}'.", assetPath);
            }

            ModelImporter importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"Asset at '{assetPath}' is not imported via ModelImporter.");
            }

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;

            ApplyClipSettings(importer, spec);
            importer.SaveAndReimport();

            Avatar avatar = LoadAvatar(assetPath);
            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
                ApplyExplicitHumanDescription(importer);
                ApplyClipSettings(importer, spec);
                importer.SaveAndReimport();
                avatar = LoadAvatar(assetPath);
            }

            if (avatar == null || !avatar.isValid || !avatar.isHuman)
            {
                throw new InvalidOperationException(
                    $"Avatar for '{assetPath}' failed Humanoid validation (avatar={(avatar != null ? avatar.name : "null")}, valid={avatar != null && avatar.isValid}, human={avatar != null && avatar.isHuman}).");
            }

            AnimationClip clip = LoadPrimaryClip(assetPath);
            if (clip == null)
            {
                throw new InvalidOperationException($"No AnimationClip extracted from '{assetPath}'.");
            }

            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
            if (!clip.isHumanMotion || clip.length <= 0.2f || bindings.Length < 20)
            {
                throw new InvalidOperationException(
                    $"Clip '{assetPath}' failed validation (isHumanMotion={clip.isHumanMotion}, length={clip.length:F2}s, curves={bindings.Length}).");
            }

            Debug.Log(
                $"[ContextIsles C1b] Validated '{spec.ClipName}': length={clip.length:F2}s, " +
                $"loop={clip.isLooping}, curves={bindings.Length}, isHumanMotion={clip.isHumanMotion}.");
        }

        private static void ApplyClipSettings(ModelImporter importer, AnimClipSpec spec)
        {
            ModelImporterClipAnimation[] defaults = importer.defaultClipAnimations;
            if (defaults == null || defaults.Length == 0)
            {
                importer.SaveAndReimport();
                defaults = importer.defaultClipAnimations;
            }

            if (defaults == null || defaults.Length == 0)
            {
                throw new InvalidOperationException($"No animation take found in '{importer.assetPath}'.");
            }

            ModelImporterClipAnimation[] configured = new ModelImporterClipAnimation[defaults.Length];
            for (int i = 0; i < defaults.Length; i++)
            {
                ModelImporterClipAnimation c = defaults[i];
                if (defaults.Length == 1) c.name = spec.ClipName;
                c.loopTime = spec.Loop;
                c.loopPose = spec.Loop;
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.lockRootPositionXZ = true;
                c.keepOriginalPositionXZ = true;
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = false;
                c.heightFromFeet = true;
                configured[i] = c;
            }

            importer.clipAnimations = configured;
        }

        private static void ApplyExplicitHumanDescription(ModelImporter importer)
        {
            HumanDescription desc = importer.humanDescription;
            var available = new HashSet<string>(StringComparer.Ordinal);
            if (desc.skeleton != null)
            {
                for (int i = 0; i < desc.skeleton.Length; i++)
                {
                    if (!string.IsNullOrEmpty(desc.skeleton[i].name))
                    {
                        available.Add(desc.skeleton[i].name);
                    }
                }
            }

            var mapped = new List<HumanBone>(UnrealHumanoidMap.Length);
            for (int i = 0; i < UnrealHumanoidMap.Length; i++)
            {
                string sourceBone = UnrealHumanoidMap[i].SourceBone;
                if (available.Count > 0 && !available.Contains(sourceBone)) continue;

                mapped.Add(new HumanBone
                {
                    humanName = HumanTrait.BoneName[(int)UnrealHumanoidMap[i].Human],
                    boneName = sourceBone,
                    limit = new HumanLimit { useDefaultValues = true }
                });
            }

            desc.human = mapped.ToArray();
            importer.humanDescription = desc;
            Debug.Log($"[ContextIsles C1b] Applied explicit HumanDescription ({mapped.Count} bones) to '{importer.assetPath}'.");
        }

        private static Avatar LoadAvatar(string assetPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Avatar avatar) return avatar;
            }

            return null;
        }

        private static AnimationClip LoadPrimaryClip(string assetPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    return clip;
                }
            }

            return null;
        }

        private static int ConfigureFoleyFolder(string assetFolder)
        {
            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { assetFolder });
            int count = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;

                importer.forceToMono = true;
                importer.loadInBackground = false;
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.85f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
                count++;
            }

            return count;
        }

        private static void ConfigureAmbientClip(string assetPath)
        {
            AudioImporter importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"Missing AudioImporter for ambient clip '{assetPath}'.");
            }

            importer.forceToMono = false;
            importer.loadInBackground = true;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.85f;
            settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }
    }
}
