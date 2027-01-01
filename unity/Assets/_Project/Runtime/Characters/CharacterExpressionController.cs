using System;
using System.Collections.Generic;
using System.Reflection;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// M3.10c runtime expression, blink, lip-flap, character-space gaze, and DeepSeek whale-tail flare controller.
    /// Runs at execution order 11500 (strictly after Vrm10Instance at 11000) so fine-grained SkinnedMeshRenderer morphs
    /// and eye/head gaze are never wiped by VRM presets, failing safely to a clean no-op on PublicFallback rigs.
    /// </summary>
    [DefaultExecutionOrder(11500)]
    public sealed class CharacterExpressionController : MonoBehaviour
    {
        private enum Slot
        {
            Blink, Happy, HappyBrow, HappyEye, HappyMouth, Angry, AngryBrow, AngryEye, Relax, RelaxBrow, RelaxEye, RelaxMouth,
            Surp, SurpBrow, SurpEye, SurpMouth, Aa, Ih, MouthAa, MouthIh, MouthSurp, Count
        }

        private static readonly (Slot slot, string name)[] DeepSeekMap = {
            (Slot.Blink, "EA_blink"), (Slot.HappyBrow, "EA_brow_happy"), (Slot.HappyEye, "EA_happy_eye"), (Slot.HappyMouth, "EA_happy_mouth"),
            (Slot.AngryBrow, "EA_brow_angry"), (Slot.AngryEye, "EA_angry_eye"), (Slot.RelaxBrow, "EA_brow_relaxed"), (Slot.RelaxEye, "EA_relaxed_eye"),
            (Slot.RelaxMouth, "EA_relaxed_mouth"), (Slot.SurpBrow, "EA_brow_surprised"), (Slot.SurpEye, "EA_surprised_eye"), (Slot.SurpMouth, "EA_surprised_mouth"),
            (Slot.Aa, "EA_aa"), (Slot.Ih, "EA_ih")
        };
        private static readonly (Slot slot, string name)[] ClaudeMap = {
            (Slot.Blink, "blink"), (Slot.Happy, "happy"), (Slot.Angry, "angry"), (Slot.Relax, "relaxed"), (Slot.Surp, "surprised"), (Slot.Aa, "aa"), (Slot.Ih, "ih")
        };
        private struct TailJointBinding { public Component Joint; public Transform Bone; public FieldInfo DirField, PowerField; public PropertyInfo BlittableProp; public Vector3 OrigDir; public float OrigPower; }

        [SerializeField] private CombatEventBus _eventBus;

        private readonly int[] _m = new int[(int)Slot.Count];
        private readonly List<TailJointBinding> _tailJoints = new List<TailJointBinding>();
        private GameObject _avatarRoot;
        private string _boundCharacterId = string.Empty;
        private bool _isDeepSeekMorphs, _whaleTailFlared, _hasLookWorldPoint, _isBusSubscribed;
        private SkinnedMeshRenderer _faceRenderer, _mouthRenderer;
        private Transform _spineBone, _chestBone, _upperChestBone, _neckBone, _headBone, _leftEyeBone, _rightEyeBone, _tailRootBone, _lookTarget;
        private Component _vrmInstance; private object _springBoneRuntime; private MethodInfo _setJointLevelMethod;
        private Vector3 _lastTailGravityDir, _lookWorldPoint;
        private CharacterEmotion _baseMood = CharacterEmotion.Neutral, _overrideEmotion = CharacterEmotion.Neutral;
        private float _overrideEmotionRemaining, _speechRemaining, _speechPhase, _targetGazeWeight, _currentGazeWeight, _smoothedYaw, _smoothedPitch;
        private float _biasPitch, _biasRoll, _biasYaw, _smoothedBiasPitch, _smoothedBiasRoll, _smoothedBiasYaw, _blinkTimer = 2.6f, _blinkProgress = -1f;
        private float _bodyLeanPitch, _bodyLeanRoll, _bodyLeanYaw, _smoothedBodyLeanPitch, _smoothedBodyLeanRoll, _smoothedBodyLeanYaw;
        private float _currentBlinkWeight, _currentSmileWeight, _currentMouthWeight, _wSmile, _wFocus, _wRelax, _wSurprise;

        public bool HasExpressionRig { get; private set; }
        public string BoundCharacterId => _boundCharacterId;
        public CharacterEmotion ActiveEmotion => _overrideEmotionRemaining > 0f ? _overrideEmotion : _baseMood;
        public float RemainingSpeechSeconds => _speechRemaining;
        public float RemainingOverrideEmotionSeconds => _overrideEmotionRemaining;
        public float CurrentBlinkWeight => _currentBlinkWeight; public float CurrentSmileWeight => _currentSmileWeight;
        public float CurrentMouthWeight => _currentMouthWeight; public float CurrentGazeWeight => _currentGazeWeight;
        public bool IsWhaleTailFlared => _whaleTailFlared;
        public event Action PostGazeApplied;

#if UNITY_EDITOR
        public void ConfigureEventBusForEditor(CombatEventBus eventBus) => _eventBus = eventBus;
#endif
        public void BindEventBus(CombatEventBus eventBus)
        {
            if (ReferenceEquals(_eventBus, eventBus)) { if (isActiveAndEnabled && _eventBus != null && !_isBusSubscribed) SubscribeEventBus(); return; }
            UnsubscribeEventBus(); _eventBus = eventBus;
            if (isActiveAndEnabled && _eventBus != null) SubscribeEventBus();
        }
        private void OnEnable() { if (_eventBus != null) SubscribeEventBus(); }
        private void OnDisable() => UnsubscribeEventBus();
        private void OnDestroy() => UnsubscribeEventBus();
        private void SubscribeEventBus() { if (_eventBus == null || _isBusSubscribed) return; _eventBus.DialogueLineRequested += HandleDialogueLineRequested; _isBusSubscribed = true; }
        private void UnsubscribeEventBus() { if (_eventBus != null && _isBusSubscribed) _eventBus.DialogueLineRequested -= HandleDialogueLineRequested; _isBusSubscribed = false; }

        private void HandleDialogueLineRequested(DialogueLine line)
        {
            if (line == null || string.IsNullOrEmpty(_boundCharacterId)) return;
            if (!string.Equals(line.SpeakerId, _boundCharacterId, StringComparison.OrdinalIgnoreCase)) return;
            float duration = Mathf.Max(0.5f, line.DisplaySeconds);
            if (line.Emotion != CharacterEmotion.Neutral) SetEmotion(line.Emotion, duration);
            TriggerSpeechPulse(duration);
        }

        public void BindAvatar(GameObject avatarRoot, string characterId)
        {
            string nextId = characterId ?? string.Empty;
            bool characterChanged = !string.IsNullOrEmpty(_boundCharacterId) && !string.Equals(_boundCharacterId, nextId, StringComparison.OrdinalIgnoreCase);
            ClearBindings();
            if (characterChanged)
            {
                _speechRemaining = 0f; _speechPhase = 0f; _currentMouthWeight = 0f;
                _overrideEmotionRemaining = 0f; _overrideEmotion = CharacterEmotion.Neutral;
            }
            _avatarRoot = avatarRoot; _boundCharacterId = nextId;
            if (_avatarRoot == null) return;
            DiscoverBlendShapes(_avatarRoot); DiscoverBonesAndTail(_avatarRoot);
            HasExpressionRig = _faceRenderer != null && (_m[(int)Slot.Blink] >= 0 || _m[(int)Slot.Happy] >= 0 || _m[(int)Slot.HappyMouth] >= 0);
            _blinkTimer = string.Equals(_boundCharacterId, CharacterIds.Claude, StringComparison.Ordinal) ? 3.4f : 2.8f;
            _blinkProgress = -1f;
            if (_whaleTailFlared) ApplySpringBoneTailBias(force: true);
        }

        public void SetBaseMood(CharacterEmotion emotion) => _baseMood = emotion;
        public void SetEmotion(CharacterEmotion emotion, float holdSeconds = 0f) { if (holdSeconds > 0f) { _overrideEmotion = emotion; _overrideEmotionRemaining = holdSeconds; } else { _baseMood = emotion; _overrideEmotionRemaining = 0f; } }
        public void SetLookTarget(Transform target, float weight = 1f) { _lookTarget = target; _hasLookWorldPoint = false; _targetGazeWeight = target != null ? Mathf.Clamp01(weight) : 0f; }
        public void SetLookWorldPoint(Vector3 worldPoint, float weight = 1f) { _lookTarget = null; _hasLookWorldPoint = true; _lookWorldPoint = worldPoint; _targetGazeWeight = Mathf.Clamp01(weight); }
        public void ClearLookTarget() { _lookTarget = null; _hasLookWorldPoint = false; _targetGazeWeight = 0f; }
        public void SetHeadBias(float pitchDegrees, float rollDegrees, float yawDegrees = 0f) { _biasPitch = Mathf.Clamp(pitchDegrees, -25f, 28f); _biasRoll = Mathf.Clamp(rollDegrees, -20f, 20f); _biasYaw = Mathf.Clamp(yawDegrees, -35f, 35f); }
        public void SetBodyLeanBias(float pitchDegrees, float rollDegrees, float yawDegrees = 0f) { _bodyLeanPitch = Mathf.Clamp(pitchDegrees, -12f, 26f); _bodyLeanRoll = Mathf.Clamp(rollDegrees, -18f, 18f); _bodyLeanYaw = Mathf.Clamp(yawDegrees, -30f, 30f); }
        public void TriggerSpeechPulse(float durationSeconds) => _speechRemaining = Mathf.Max(_speechRemaining, Mathf.Max(0f, durationSeconds));
        public void ClearSpeechAndTempEmotion() { _speechRemaining = 0f; _speechPhase = 0f; _currentMouthWeight = 0f; _overrideEmotionRemaining = 0f; _overrideEmotion = CharacterEmotion.Neutral; }
        public void SetWhaleTailFlare(bool enabled) { _whaleTailFlared = enabled; ApplySpringBoneTailBias(force: true); }

        private void LateUpdate()
        {
            if (_avatarRoot == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) dt = 1f / 60f;
            if (_overrideEmotionRemaining > 0f) _overrideEmotionRemaining = Mathf.Max(0f, _overrideEmotionRemaining - dt);
            if (_speechRemaining > 0f) { _speechRemaining = Mathf.Max(0f, _speechRemaining - dt); _speechPhase += dt * 11.5f; }
            UpdateBlink(dt); UpdateExpressions(dt); UpdateGazeAndHead(dt); UpdateWhaleTail();
            PostGazeApplied?.Invoke();
        }

        private void UpdateBlink(float dt)
        {
            if (_blinkProgress >= 0f)
            {
                _blinkProgress += dt / 0.14f;
                if (_blinkProgress < 1f) { _currentBlinkWeight = Mathf.Sin(_blinkProgress * Mathf.PI); return; }
                _blinkProgress = -1f; _currentBlinkWeight = 0f;
                _blinkTimer = (string.Equals(_boundCharacterId, CharacterIds.Claude, StringComparison.Ordinal) ? 3.8f : 3.4f) + Mathf.Repeat(Time.time * 1.37f, 1.6f);
                return;
            }
            _currentBlinkWeight = 0f;
            if ((_blinkTimer -= dt) <= 0f) _blinkProgress = 0f;
        }

        private void UpdateExpressions(float dt)
        {
            CharacterEmotion emo = ActiveEmotion;
            float b = 1f - Mathf.Exp(-9f * dt);
            _wSmile = Mathf.Lerp(_wSmile, (emo == CharacterEmotion.Happy || emo == CharacterEmotion.Proud || emo == CharacterEmotion.Teasing) ? 1f : 0f, b);
            _wFocus = Mathf.Lerp(_wFocus, emo == CharacterEmotion.Focused ? 1f : 0f, b);
            _wRelax = Mathf.Lerp(_wRelax, (emo == CharacterEmotion.Relaxed || emo == CharacterEmotion.Neutral) ? 1f : 0f, b);
            _wSurprise = Mathf.Lerp(_wSurprise, emo == CharacterEmotion.Surprised ? 1f : 0f, b);
            float env = _speechRemaining > 0f ? Mathf.Clamp01(_speechRemaining * 4f) : 0f;
            float aa = env * (_isDeepSeekMorphs ? (0.20f + 0.18f * Mathf.Abs(Mathf.Sin(_speechPhase))) : (0.09f + 0.10f * Mathf.Abs(Mathf.Sin(_speechPhase))));
            float ih = env * (_isDeepSeekMorphs ? (0.12f + 0.14f * Mathf.Abs(Mathf.Cos(_speechPhase * 0.72f + 0.6f))) : (0.06f + 0.08f * Mathf.Abs(Mathf.Cos(_speechPhase * 0.72f + 0.6f))));
            _currentSmileWeight = Mathf.Clamp01(_wSmile * (emo == CharacterEmotion.Proud ? 0.75f : 1f));
            _currentMouthWeight = Mathf.Clamp01(Mathf.Max(aa, _isDeepSeekMorphs ? _wSmile * 0.26f : 0f));
            if (!HasExpressionRig) return;
            if (_isDeepSeekMorphs)
            {
                float happyEye = _wSmile * 0.16f;
                SetMorph(_faceRenderer, Slot.Blink, _currentBlinkWeight * (1f - happyEye) * 100f);
                SetMorph(_faceRenderer, Slot.HappyBrow, _wSmile * 83f); SetMorph(_faceRenderer, Slot.HappyEye, happyEye * 100f); SetMorph(_faceRenderer, Slot.HappyMouth, _wSmile * 74f);
                SetMorph(_faceRenderer, Slot.AngryBrow, _wFocus * 28f); SetMorph(_faceRenderer, Slot.AngryEye, _wFocus * 18f);
                SetMorph(_faceRenderer, Slot.RelaxBrow, _wRelax * 18f); SetMorph(_faceRenderer, Slot.RelaxEye, _wRelax * 8f); SetMorph(_faceRenderer, Slot.RelaxMouth, _wRelax * 18f);
                SetMorph(_faceRenderer, Slot.SurpBrow, _wSurprise * 62f); SetMorph(_faceRenderer, Slot.SurpEye, _wSurprise * 45f); SetMorph(_faceRenderer, Slot.SurpMouth, _wSurprise * 38f);
                SetMorph(_faceRenderer, Slot.Aa, Mathf.Max(_wSmile * 26f, aa * 100f)); SetMorph(_faceRenderer, Slot.Ih, ih * 100f);
                return;
            }
            float smileScale = emo == CharacterEmotion.Teasing ? 54f : (emo == CharacterEmotion.Proud ? 50f : 66f);
            SetMorph(_faceRenderer, Slot.Blink, _currentBlinkWeight * 100f); SetMorph(_faceRenderer, Slot.Happy, _wSmile * smileScale);
            SetMorph(_faceRenderer, Slot.Angry, _wFocus * 38f); SetMorph(_faceRenderer, Slot.Relax, Mathf.Max(_wFocus * 16f, _wRelax * 14f));
            SetMorph(_faceRenderer, Slot.Surp, _wSurprise * 52f); SetMorph(_faceRenderer, Slot.Aa, aa * 100f); SetMorph(_faceRenderer, Slot.Ih, ih * 100f);
            SetMorph(_mouthRenderer, Slot.MouthAa, aa * 100f); SetMorph(_mouthRenderer, Slot.MouthIh, ih * 100f); SetMorph(_mouthRenderer, Slot.MouthSurp, _wSurprise * 52f);
        }

        private void UpdateGazeAndHead(float dt)
        {
            float b = 1f - Mathf.Exp(-7.5f * dt);
            _currentGazeWeight = Mathf.Lerp(_currentGazeWeight, _targetGazeWeight, b);
            _smoothedBiasPitch = Mathf.Lerp(_smoothedBiasPitch, _biasPitch, b); _smoothedBiasRoll = Mathf.Lerp(_smoothedBiasRoll, _biasRoll, b); _smoothedBiasYaw = Mathf.Lerp(_smoothedBiasYaw, _biasYaw, b);
            _smoothedBodyLeanPitch = Mathf.Lerp(_smoothedBodyLeanPitch, _bodyLeanPitch, b); _smoothedBodyLeanRoll = Mathf.Lerp(_smoothedBodyLeanRoll, _bodyLeanRoll, b); _smoothedBodyLeanYaw = Mathf.Lerp(_smoothedBodyLeanYaw, _bodyLeanYaw, b);
            Transform root = _avatarRoot.transform;
            if (Mathf.Abs(_smoothedBodyLeanPitch) > 0.01f || Mathf.Abs(_smoothedBodyLeanRoll) > 0.01f || Mathf.Abs(_smoothedBodyLeanYaw) > 0.01f)
            {
                ApplyWorldDelta(_spineBone, root.up, _smoothedBodyLeanYaw * 0.45f); ApplyWorldDelta(_spineBone, root.right, _smoothedBodyLeanPitch * 0.45f); ApplyWorldDelta(_spineBone, -root.forward, _smoothedBodyLeanRoll * 0.45f);
                ApplyWorldDelta(_chestBone, root.up, _smoothedBodyLeanYaw * 0.55f); ApplyWorldDelta(_chestBone, root.right, _smoothedBodyLeanPitch * 0.55f); ApplyWorldDelta(_chestBone, -root.forward, _smoothedBodyLeanRoll * 0.55f);
            }
            float targetYaw = 0f, targetPitch = 0f;
            if (_currentGazeWeight > 0.005f && _headBone != null && (_lookTarget != null || _hasLookWorldPoint))
            {
                Vector3 localDir = _avatarRoot.transform.InverseTransformDirection((_lookTarget != null ? _lookTarget.position : _lookWorldPoint) - _headBone.position);
                if (localDir.sqrMagnitude > 0.0001f)
                {
                    localDir.Normalize();
                    targetYaw = Mathf.Clamp(Mathf.Atan2(localDir.x, Mathf.Max(0.15f, localDir.z)) * Mathf.Rad2Deg, -35f, 35f);
                    targetPitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(localDir.y, -0.95f, 0.95f)) * Mathf.Rad2Deg, -18f, 22f);
                }
            }
            _smoothedYaw = Mathf.Lerp(_smoothedYaw, targetYaw, b); _smoothedPitch = Mathf.Lerp(_smoothedPitch, targetPitch, b);
            float yaw = _smoothedYaw * _currentGazeWeight + _smoothedBiasYaw, pitch = _smoothedPitch * _currentGazeWeight + _smoothedBiasPitch;
            if (_leftEyeBone != null && _rightEyeBone != null)
            {
                ApplyWorldDelta(_neckBone, root.up, yaw * 0.35f); ApplyWorldDelta(_neckBone, root.right, pitch * 0.35f);
                ApplyWorldDelta(_headBone, root.up, yaw * 0.65f); ApplyWorldDelta(_headBone, root.right, pitch * 0.65f);
                ApplyWorldDelta(_headBone, -root.forward, _smoothedBiasRoll);
                float eY = Mathf.Clamp(_smoothedYaw * _currentGazeWeight * 0.42f, -10f, 10f), eP = Mathf.Clamp(_smoothedPitch * _currentGazeWeight * 0.38f, -6f, 6f);
                ApplyWorldDelta(_leftEyeBone, root.up, eY); ApplyWorldDelta(_leftEyeBone, root.right, eP);
                ApplyWorldDelta(_rightEyeBone, root.up, eY); ApplyWorldDelta(_rightEyeBone, root.right, eP);
            }
            else
            {
                ApplyWorldDelta(_upperChestBone, root.up, yaw * 0.15f); ApplyWorldDelta(_upperChestBone, root.right, pitch * 0.12f);
                ApplyWorldDelta(_neckBone, root.up, yaw * 0.35f); ApplyWorldDelta(_neckBone, root.right, pitch * 0.35f);
                ApplyWorldDelta(_headBone, root.up, yaw * 0.50f); ApplyWorldDelta(_headBone, root.right, pitch * 0.53f);
                ApplyWorldDelta(_headBone, -root.forward, _smoothedBiasRoll);
            }
        }

        private void UpdateWhaleTail()
        {
            if (!_whaleTailFlared || _avatarRoot == null) return;
            ApplySpringBoneTailBias(force: false);
            if (_tailRootBone == null) return;
            Transform root = _avatarRoot.transform;
            ApplyWorldDelta(_tailRootBone, root.up, 18f); ApplyWorldDelta(_tailRootBone, root.right, 10f);
        }

        private void ApplySpringBoneTailBias(bool force)
        {
            if (_tailJoints.Count == 0 || _avatarRoot == null) return;
            if (_springBoneRuntime == null && _vrmInstance != null)
            {
                object rt = _vrmInstance.GetType().GetProperty("Runtime")?.GetValue(_vrmInstance, null);
                _springBoneRuntime = rt?.GetType().GetProperty("SpringBone")?.GetValue(rt, null);
                _setJointLevelMethod = _springBoneRuntime?.GetType().GetMethod("SetJointLevel");
            }
            Transform root = _avatarRoot.transform;
            Vector3 dir = _whaleTailFlared ? (-root.right * 0.62f - root.forward * 0.54f + root.up * 0.57f).normalized : Vector3.down;
            if (!force && Vector3.Dot(_lastTailGravityDir, dir) > 0.996f) return;
            _lastTailGravityDir = dir;
            for (int i = 0; i < _tailJoints.Count; i++)
            {
                TailJointBinding b = _tailJoints[i]; if (b.Joint == null) continue;
                try
                {
                    b.DirField?.SetValue(b.Joint, _whaleTailFlared ? dir : b.OrigDir);
                    b.PowerField?.SetValue(b.Joint, _whaleTailFlared ? 0.24f : b.OrigPower);
                    if (_springBoneRuntime != null && _setJointLevelMethod != null && b.BlittableProp != null)
                        _setJointLevelMethod.Invoke(_springBoneRuntime, new[] { b.Bone, b.BlittableProp.GetValue(b.Joint, null) });
                }
                catch { }
            }
        }

        private void DiscoverBlendShapes(GameObject root)
        {
            SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < smrs.Length; i++)
            {
                Mesh mesh = smrs[i].sharedMesh; if (mesh == null || mesh.blendShapeCount == 0) continue;
                if (mesh.GetBlendShapeIndex("EA_blink") >= 0) { _faceRenderer = smrs[i]; _isDeepSeekMorphs = true; BindMap(mesh, DeepSeekMap); return; }
                if (mesh.GetBlendShapeIndex("blink") >= 0 && mesh.GetBlendShapeIndex("happy") >= 0) { _faceRenderer = smrs[i]; _isDeepSeekMorphs = false; BindMap(mesh, ClaudeMap); }
            }
            if (_faceRenderer == null || _isDeepSeekMorphs) return;
            for (int i = 0; i < smrs.Length; i++)
            {
                if (smrs[i] == _faceRenderer || smrs[i].sharedMesh == null || smrs[i].sharedMesh.GetBlendShapeIndex("aa") < 0) continue;
                _mouthRenderer = smrs[i];
                _m[(int)Slot.MouthAa] = smrs[i].sharedMesh.GetBlendShapeIndex("aa"); _m[(int)Slot.MouthIh] = smrs[i].sharedMesh.GetBlendShapeIndex("ih"); _m[(int)Slot.MouthSurp] = smrs[i].sharedMesh.GetBlendShapeIndex("surprised");
                break;
            }
        }

        private void DiscoverBonesAndTail(GameObject root)
        {
            Animator anim = root.GetComponentInChildren<Animator>(true);
            if (anim != null && anim.isHuman)
            {
                _spineBone = anim.GetBoneTransform(HumanBodyBones.Spine); _chestBone = anim.GetBoneTransform(HumanBodyBones.Chest);
                _upperChestBone = anim.GetBoneTransform(HumanBodyBones.UpperChest); _neckBone = anim.GetBoneTransform(HumanBodyBones.Neck);
                _headBone = anim.GetBoneTransform(HumanBodyBones.Head); _leftEyeBone = anim.GetBoneTransform(HumanBodyBones.LeftEye); _rightEyeBone = anim.GetBoneTransform(HumanBodyBones.RightEye);
            }
            Component[] all = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < all.Length; i++)
            {
                Component c = all[i]; if (c == null) continue;
                string typeName = c.GetType().Name;
                if (typeName == "Vrm10Instance") _vrmInstance = c;
                else if (typeName == "VRM10SpringBoneJoint" && c.gameObject.name.IndexOf("DS_whale_tail", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    Type t = c.GetType(); FieldInfo dirF = t.GetField("m_gravityDir"); FieldInfo powF = t.GetField("m_gravityPower");
                    _tailJoints.Add(new TailJointBinding { Joint = c, Bone = c.transform, DirField = dirF, PowerField = powF, BlittableProp = t.GetProperty("Blittable"), OrigDir = dirF != null ? (Vector3)dirF.GetValue(c) : Vector3.down, OrigPower = powF != null ? (float)powF.GetValue(c) : 0.05f });
                }
            }
            Transform[] trs = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < trs.Length; i++) if (string.Equals(trs[i].name, "DS_whale_tail_01", StringComparison.OrdinalIgnoreCase)) { _tailRootBone = trs[i]; break; }
        }

        private void ClearBindings()
        {
            _avatarRoot = null; _faceRenderer = _mouthRenderer = null; _vrmInstance = null;
            _spineBone = _chestBone = _upperChestBone = _neckBone = _headBone = _leftEyeBone = _rightEyeBone = _tailRootBone = null;
            _tailJoints.Clear(); _springBoneRuntime = null; _setJointLevelMethod = null; _lastTailGravityDir = Vector3.zero;
            HasExpressionRig = false; for (int i = 0; i < _m.Length; i++) _m[i] = -1;
        }

        private void BindMap(Mesh mesh, (Slot slot, string name)[] map) { for (int i = 0; i < map.Length; i++) _m[(int)map[i].slot] = mesh.GetBlendShapeIndex(map[i].name); }
        private void SetMorph(SkinnedMeshRenderer smr, Slot slot, float w) { int idx = _m[(int)slot]; if (smr != null && idx >= 0) smr.SetBlendShapeWeight(idx, Mathf.Clamp(w, 0f, 100f)); }
        private static void ApplyWorldDelta(Transform bone, Vector3 axis, float deg) { if (bone != null && Mathf.Abs(deg) >= 0.001f && axis.sqrMagnitude >= 0.0001f) bone.rotation = Quaternion.AngleAxis(deg, axis.normalized) * bone.rotation; }
    }
}
