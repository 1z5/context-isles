using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Binds a spawned Humanoid avatar's Animator to the resolved RuntimeAnimatorController
    /// and drives locomotion parameters from ThirdPersonMover (or idles cleanly when static).
    /// </summary>
    [RequireComponent(typeof(CharacterAvatarSpawner))]
    public sealed class CharacterLocomotionAnimator : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int VerticalVelocityHash = Animator.StringToHash("VerticalVelocity");
        private static readonly int IsDodgingHash = Animator.StringToHash("IsDodging");
        private static readonly int JumpTriggerHash = Animator.StringToHash("JumpTrigger");
        private static readonly int DodgeTriggerHash = Animator.StringToHash("DodgeTrigger");
        private static readonly int AttackTriggerHash = Animator.StringToHash("AttackTrigger");
        private static readonly int SkillTriggerHash = Animator.StringToHash("SkillTrigger");
        private static readonly int ComboStepHash = Animator.StringToHash("ComboStep");
        private static readonly int CombatStyleHash = Animator.StringToHash("CombatStyle");

        public const int CombatStyleCaster = 0;
        public const int CombatStyleMelee = 1;

        [SerializeField] private AnimationClip _walkStyleOverrideClip;

        private CharacterAvatarSpawner _spawner;
        private ThirdPersonMover _mover;
        private Animator _animator;
        private AnimatorOverrideController _runtimeOverrideController;
        private bool _hasParameters;
        private bool _hasCombatParameters;
        private bool _useExternalTelemetry;
        private float _externalSpeed;
        private bool _externalGrounded = true;
        private float _externalVerticalVelocity;

#if UNITY_EDITOR
        public void SetWalkStyleOverrideForEditor(AnimationClip clip) => _walkStyleOverrideClip = clip;
#endif

        public void SetExternalLocomotionTelemetry(bool enabled, float normalizedSpeed, bool isGrounded, float verticalVelocity)
        {
            _useExternalTelemetry = enabled;
            _externalSpeed = Mathf.Clamp01(normalizedSpeed);
            _externalGrounded = isGrounded;
            _externalVerticalVelocity = verticalVelocity;
        }

        public Animator BoundAnimator => _animator;
        public bool HasCombatAnimations => _animator != null && _hasCombatParameters;

        /// <summary>Plays the per-character attack clip (melee 1/2/3 for Claude, cast for DeepSeek) when the controller has combat states.</summary>
        public void PlayAttack(int comboStep)
        {
            if (!HasCombatAnimations) return;
            _animator.SetInteger(ComboStepHash, Mathf.Clamp(comboStep, 1, 3));
            _animator.ResetTrigger(AttackTriggerHash);
            _animator.SetTrigger(AttackTriggerHash);
        }

        /// <summary>Plays the skill/burst clip (dash slash for Claude, two-handed cast for DeepSeek).</summary>
        public void PlaySkill()
        {
            if (!HasCombatAnimations) return;
            _animator.ResetTrigger(SkillTriggerHash);
            _animator.SetTrigger(SkillTriggerHash);
        }

        private void Awake()
        {
            _spawner = GetComponent<CharacterAvatarSpawner>();
            _mover = GetComponent<ThirdPersonMover>();
        }

        private void OnEnable()
        {
            if (_spawner != null)
            {
                _spawner.VisualSpawned += HandleVisualSpawned;
            }

            if (_mover != null)
            {
                _mover.Jumped += HandleJumped;
                _mover.Dodged += HandleDodged;
            }
        }

        private void Start()
        {
            if (_spawner != null && _spawner.SpawnedInstance != null && _animator == null)
            {
                BindVisual(_spawner.SpawnedInstance, _spawner.ResolvedLocomotionController);
            }
        }

        private void OnDisable()
        {
            if (_spawner != null)
            {
                _spawner.VisualSpawned -= HandleVisualSpawned;
            }

            if (_mover != null)
            {
                _mover.Jumped -= HandleJumped;
                _mover.Dodged -= HandleDodged;
            }
        }

        private void OnDestroy() => DisposeOverrideController();

        private void DisposeOverrideController()
        {
            if (_runtimeOverrideController != null)
            {
                Destroy(_runtimeOverrideController);
                _runtimeOverrideController = null;
            }
        }

        private void HandleVisualSpawned(GameObject visualInstance, RuntimeAnimatorController controller)
        {
            BindVisual(visualInstance, controller);
        }

        private void BindVisual(GameObject visualInstance, RuntimeAnimatorController controller)
        {
            DisposeOverrideController();
            _animator = null;
            _hasParameters = false;
            _hasCombatParameters = false;

            if (visualInstance == null || controller == null)
            {
                return;
            }

            Animator candidate = visualInstance.GetComponentInChildren<Animator>(true);
            if (candidate == null || !candidate.isHuman)
            {
                return;
            }

            RuntimeAnimatorController activeController = controller;
            if (_walkStyleOverrideClip != null)
            {
                AnimationClip[] clips = controller.animationClips;
                for (int i = 0; i < clips.Length; i++)
                {
                    if (clips[i] != null && string.Equals(clips[i].name, "UAL_Walk_Loop", System.StringComparison.Ordinal))
                    {
                        _runtimeOverrideController = new AnimatorOverrideController(controller);
                        _runtimeOverrideController["UAL_Walk_Loop"] = _walkStyleOverrideClip;
                        activeController = _runtimeOverrideController;
                        break;
                    }
                }
            }

            candidate.runtimeAnimatorController = activeController;
            candidate.applyRootMotion = false;
            candidate.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _animator = candidate;
            _hasParameters = HasParameter(candidate, SpeedHash)
                && HasParameter(candidate, IsGroundedHash)
                && HasParameter(candidate, VerticalVelocityHash)
                && HasParameter(candidate, IsDodgingHash);
            _hasCombatParameters = HasParameter(candidate, AttackTriggerHash)
                && HasParameter(candidate, SkillTriggerHash)
                && HasParameter(candidate, ComboStepHash)
                && HasParameter(candidate, CombatStyleHash);

            if (_hasCombatParameters)
            {
                bool isClaude = _spawner != null && _spawner.CharacterData != null
                    && string.Equals(_spawner.CharacterData.CharacterId, CharacterIds.Claude, System.StringComparison.Ordinal);
                candidate.SetInteger(CombatStyleHash, isClaude ? CombatStyleMelee : CombatStyleCaster);
            }
        }

        private void Update()
        {
            if (_animator == null || !_hasParameters)
            {
                return;
            }

            if (_useExternalTelemetry)
            {
                _animator.SetFloat(SpeedHash, _externalSpeed, 0.08f, Time.deltaTime);
                _animator.SetBool(IsGroundedHash, _externalGrounded);
                _animator.SetFloat(VerticalVelocityHash, _externalVerticalVelocity);
                _animator.SetBool(IsDodgingHash, false);
            }
            else if (_mover != null)
            {
                _animator.SetFloat(SpeedHash, _mover.NormalizedSpeed, 0.08f, Time.deltaTime);
                _animator.SetBool(IsGroundedHash, _mover.IsGrounded);
                _animator.SetFloat(VerticalVelocityHash, _mover.VerticalVelocity);
                _animator.SetBool(IsDodgingHash, _mover.IsDodging);
            }
            else
            {
                _animator.SetFloat(SpeedHash, 0f);
                _animator.SetBool(IsGroundedHash, true);
                _animator.SetFloat(VerticalVelocityHash, 0f);
                _animator.SetBool(IsDodgingHash, false);
            }
        }

        private void HandleJumped()
        {
            if (_animator != null && _hasParameters)
            {
                _animator.SetTrigger(JumpTriggerHash);
            }
        }

        private void HandleDodged()
        {
            if (_animator != null && _hasParameters)
            {
                _animator.ResetTrigger(DodgeTriggerHash);
                _animator.SetTrigger(DodgeTriggerHash);
            }
        }

        private static bool HasParameter(Animator animator, int nameHash)
        {
            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == nameHash)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
