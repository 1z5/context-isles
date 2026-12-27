using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ContextIsles.Editor
{
    /// <summary>
    /// Adds optional per-character combat states (Claude melee 1/2/3, DeepSeek cast attack / cast skill) to the
    /// shared local locomotion controller. Mixamo clips are 2-3s long with long wind-ups, so instead of re-importing
    /// trimmed takes we detect each clip's strike moment (peak hand speed relative to hips), then enter the state
    /// via transition offset shortly before the strike, speed it up so the strike lands ~0.1-0.2s after input,
    /// and exit shortly after. Movement input cancels the recovery tail. Skips cleanly if any clip is missing.
    /// </summary>
    internal static class MixamoCombatLayerBuilder
    {
        private readonly struct CombatStateSpec
        {
            public readonly string FileName;
            public readonly string StateName;
            public readonly float LeadSeconds;
            public readonly float TailSeconds;
            public readonly float StrikeLatencySeconds;

            public CombatStateSpec(string fileName, string stateName, float lead, float tail, float strikeLatency)
            {
                FileName = fileName;
                StateName = stateName;
                LeadSeconds = lead;
                TailSeconds = tail;
                StrikeLatencySeconds = strikeLatency;
            }
        }

        private const int MeleeStyle = 1;
        private const int CasterStyle = 0;

        private static readonly CombatStateSpec[] Specs =
        {
            new CombatStateSpec("Claude_Attack1.fbx", "MeleeAttack1", 0.25f, 0.45f, 0.11f),
            new CombatStateSpec("Claude_Attack2.fbx", "MeleeAttack2", 0.25f, 0.45f, 0.11f),
            new CombatStateSpec("Claude_Attack3.fbx", "MeleeAttack3", 0.30f, 0.55f, 0.14f),
            new CombatStateSpec("DeepSeek_Attack.fbx", "CastAttack", 0.25f, 0.45f, 0.12f),
            new CombatStateSpec("DeepSeek_Cast.fbx", "CastSkill", 0.35f, 0.55f, 0.18f)
        };

        public static bool TryAddCombatStates(AnimatorController controller)
        {
            for (int i = 0; i < Specs.Length; i++)
            {
                string path = MixamoLocomotionSetupTool.MixamoDir + "/" + Specs[i].FileName;
                if (!File.Exists(path))
                {
                    Debug.Log($"[ContextIsles Mixamo] Combat clip '{path}' missing; controller keeps locomotion-only states.");
                    return false;
                }
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState locomotion = FindState(sm, "Locomotion");
            if (locomotion == null)
            {
                Debug.LogError("[ContextIsles Mixamo] Locomotion state not found; cannot attach combat states.");
                return false;
            }

            controller.AddParameter("AttackTrigger", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("SkillTrigger", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("ComboStep", AnimatorControllerParameterType.Int);
            controller.AddParameter("CombatStyle", AnimatorControllerParameterType.Int);

            var states = new AnimatorState[Specs.Length];
            var startNorms = new float[Specs.Length];
            for (int i = 0; i < Specs.Length; i++)
            {
                states[i] = BuildCombatState(sm, locomotion, Specs[i], i, out startNorms[i]);
                if (states[i] == null) return false;
            }

            for (int step = 1; step <= 3; step++)
            {
                AddAnyStateEntry(sm, states[step - 1], startNorms[step - 1], "AttackTrigger", MeleeStyle, step);
            }

            AddAnyStateEntry(sm, states[3], startNorms[3], "AttackTrigger", CasterStyle, 0);
            AddAnyStateEntry(sm, states[4], startNorms[4], "SkillTrigger", CasterStyle, 0);
            AddAnyStateEntry(sm, states[2], startNorms[2], "SkillTrigger", MeleeStyle, 0);

            EditorUtility.SetDirty(controller);
            return true;
        }

        private static AnimatorState BuildCombatState(
            AnimatorStateMachine sm, AnimatorState locomotion, CombatStateSpec spec, int index, out float startNorm)
        {
            startNorm = 0f;
            string path = MixamoLocomotionSetupTool.MixamoDir + "/" + spec.FileName;
            MixamoLocomotionSetupTool.ConfigureFbxImporter(
                path, new MixamoLocomotionSetupTool.ClipSpec(spec.FileName, spec.StateName, loop: false, keepOriginalPositionY: false));
            AnimationClip clip = MixamoLocomotionSetupTool.ExtractPrimaryClip(path);
            if (clip == null || clip.length < 0.1f)
            {
                Debug.LogError($"[ContextIsles Mixamo] Failed to extract combat clip from '{path}'.");
                return null;
            }

            float length = clip.length;
            float peak = FindStrikePeakSeconds(path, clip);
            float start = Mathf.Max(0f, peak - spec.LeadSeconds);
            float end = Mathf.Min(length, peak + spec.TailSeconds);
            float speed = Mathf.Clamp((peak - start) / spec.StrikeLatencySeconds, 1.2f, 3.5f);
            startNorm = start / length;
            float endNorm = Mathf.Max(startNorm + 0.05f, end / length);
            float cancelNorm = Mathf.Min(endNorm, (peak + 0.12f) / length);

            AnimatorState state = sm.AddState(spec.StateName, new Vector3(620f, -120f + index * 80f, 0f));
            state.motion = clip;
            state.speed = speed;

            AnimatorStateTransition natural = state.AddTransition(locomotion);
            natural.hasExitTime = true;
            natural.exitTime = endNorm;
            natural.hasFixedDuration = true;
            natural.duration = 0.12f;

            AnimatorStateTransition moveCancel = state.AddTransition(locomotion);
            moveCancel.hasExitTime = true;
            moveCancel.exitTime = cancelNorm;
            moveCancel.hasFixedDuration = true;
            moveCancel.duration = 0.10f;
            moveCancel.AddCondition(AnimatorConditionMode.Greater, 0.35f, "Speed");

            Debug.Log($"[ContextIsles Mixamo] Combat state '{spec.StateName}': clip {length:F2}s, strike@{peak:F2}s, " +
                      $"window {start:F2}-{end:F2}s, speed {speed:F2}x, strike latency {(peak - start) / speed:F2}s, " +
                      $"real duration {(end - start) / speed:F2}s.");
            return state;
        }

        private static void AddAnyStateEntry(AnimatorStateMachine sm, AnimatorState target, float startNorm, string trigger, int style, int comboStep)
        {
            AnimatorStateTransition t = sm.AddAnyStateTransition(target);
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = 0.05f;
            t.offset = startNorm;
            t.canTransitionToSelf = true;
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            t.AddCondition(AnimatorConditionMode.Equals, style, "CombatStyle");
            if (comboStep > 0) t.AddCondition(AnimatorConditionMode.Equals, comboStep, "ComboStep");
        }

        /// <summary>Peak hand speed (either hand, measured relative to hips) approximates the strike / release frame.</summary>
        private static float FindStrikePeakSeconds(string assetPath, AnimationClip clip)
        {
            float fallback = clip.length * 0.4f;
            GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (modelPrefab == null) return fallback;

            Scene previewScene = EditorSceneManager.NewPreviewScene();
            GameObject instance = Object.Instantiate(modelPrefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(instance, previewScene);
            try
            {
                Animator animator = instance.GetComponentInChildren<Animator>();
                if (animator == null || !animator.isHuman) return fallback;

                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                if (hips == null || rightHand == null || leftHand == null) return fallback;

                const float step = 1f / 60f;
                float bestTime = fallback;
                float bestSpeed = 0f;
                Vector3 prevR = Vector3.zero;
                Vector3 prevL = Vector3.zero;
                bool hasPrev = false;
                for (float t = 0f; t <= clip.length; t += step)
                {
                    clip.SampleAnimation(instance, t);
                    Vector3 r = rightHand.position - hips.position;
                    Vector3 l = leftHand.position - hips.position;
                    if (hasPrev)
                    {
                        float speed = Mathf.Max((r - prevR).magnitude, (l - prevL).magnitude) / step;
                        if (speed > bestSpeed)
                        {
                            bestSpeed = speed;
                            bestTime = t;
                        }
                    }

                    prevR = r;
                    prevL = l;
                    hasPrev = true;
                }

                if (bestSpeed < 0.05f)
                {
                    Debug.LogWarning($"[ContextIsles Mixamo] Strike detection found no hand motion in '{assetPath}'; using 40% fallback.");
                    return fallback;
                }

                return bestTime;
            }
            finally
            {
                Object.DestroyImmediate(instance);
                EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }

        private static AnimatorState FindState(AnimatorStateMachine sm, string name)
        {
            ChildAnimatorState[] children = sm.states;
            for (int i = 0; i < children.Length; i++)
            {
                if (children[i].state != null && children[i].state.name == name) return children[i].state;
            }

            return null;
        }
    }
}
