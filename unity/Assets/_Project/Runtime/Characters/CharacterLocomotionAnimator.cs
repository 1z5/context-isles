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

        private CharacterAvatarSpawner _spawner;
        private ThirdPersonMover _mover;
        private Animator _animator;
        private bool _hasParameters;

        public Animator BoundAnimator => _animator;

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

        private void HandleVisualSpawned(GameObject visualInstance, RuntimeAnimatorController controller)
        {
            BindVisual(visualInstance, controller);
        }

        private void BindVisual(GameObject visualInstance, RuntimeAnimatorController controller)
        {
            _animator = null;
            _hasParameters = false;

            if (visualInstance == null || controller == null)
            {
                return;
            }

            Animator candidate = visualInstance.GetComponentInChildren<Animator>(true);
            if (candidate == null || !candidate.isHuman)
            {
                return;
            }

            candidate.runtimeAnimatorController = controller;
            candidate.applyRootMotion = false;
            candidate.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _animator = candidate;
            _hasParameters = HasParameter(candidate, SpeedHash)
                && HasParameter(candidate, IsGroundedHash)
                && HasParameter(candidate, VerticalVelocityHash)
                && HasParameter(candidate, IsDodgingHash);
        }

        private void Update()
        {
            if (_animator == null || !_hasParameters)
            {
                return;
            }

            if (_mover != null)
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
