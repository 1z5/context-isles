using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using ContextIsles.Runtime.World;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Independent persistent AI-girl resident entity in daily mode.
    /// Spawns her avatar once and keeps her real world position, behavior mode, and reading pose
    /// intact across control switches (never destroys/rebuilds or teleports on possession transfer).
    /// Runs at execution order -50 so real directional input releases reading pose before ThirdPersonMover.Update().
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class IslandCharacterActor : MonoBehaviour
    {
        private const float DeskReadingRadius = 5.0f;

        [SerializeField] private CharacterBaseSO _characterData;
        [SerializeField] private CharacterAvatarSpawner _spawner;
        [SerializeField] private ThirdPersonMover _mover;
        [SerializeField] private CharacterLocomotionAnimator _locomotion;
        [SerializeField] private CharacterExpressionController _expression;
        [SerializeField] private CampPartnerPerformanceDirector _performanceDirector;
        [SerializeField] private IslandWorldInteractable _interactable;
        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private StylizedVisualLibrarySO _visualLibrary;
        [SerializeField] private bool _supportsDeskReading;
        [SerializeField] private Vector3 _homePosition;
        [SerializeField] private float _homeYaw;

        private CompanionBehaviorMode _behaviorMode = CompanionBehaviorMode.AutonomousCamp;
        private bool _isHoldingReadingPose;
        private bool _performanceInitialized;
        private bool _pendingDeskReadingOnLand;
        private bool _userStowedDeskBook;
        private bool _leftDeskZoneSinceStow;

        public string CharacterId => _characterData != null ? _characterData.CharacterId : string.Empty;
        public string DisplayName => _characterData != null && !string.IsNullOrEmpty(_characterData.DisplayName)
            ? _characterData.DisplayName
            : CharacterId;
        public CharacterBaseSO CharacterData => _characterData;
        public CompanionBehaviorMode BehaviorMode => _behaviorMode;
        public bool IsHoldingReadingPose => _isHoldingReadingPose;
        public bool HasUserStowedDeskBook => _userStowedDeskBook;
        public bool SupportsDeskReading => _supportsDeskReading;
        public GameObject SpawnedAvatar => _spawner != null ? _spawner.SpawnedInstance : null;
        public CharacterAvatarSpawner Spawner => _spawner;
        public ThirdPersonMover Mover => _mover;
        public CharacterLocomotionAnimator Locomotion => _locomotion;
        public CharacterExpressionController Expression => _expression;
        public CampPartnerPerformanceDirector PerformanceDirector => _performanceDirector;
        public IslandWorldInteractable Interactable => _interactable;
        public Vector3 HomePosition => _homePosition;
        public Quaternion HomeRotation => Quaternion.Euler(0f, _homeYaw, 0f);

        public void ConfigureForSetup(
            CharacterBaseSO characterData,
            CharacterAvatarSpawner spawner,
            ThirdPersonMover mover,
            CharacterLocomotionAnimator locomotion,
            CharacterExpressionController expression,
            CampPartnerPerformanceDirector performanceDirector,
            IslandWorldInteractable interactable,
            CombatEventBus eventBus,
            StylizedVisualLibrarySO visualLibrary,
            bool supportsDeskReading,
            Vector3 homePosition,
            float homeYaw)
        {
            _characterData = characterData;
            _spawner = spawner;
            _mover = mover;
            _locomotion = locomotion;
            _expression = expression;
            _performanceDirector = performanceDirector;
            _interactable = interactable;
            _eventBus = eventBus;
            _visualLibrary = visualLibrary;
            _supportsDeskReading = supportsDeskReading;
            _homePosition = homePosition;
            _homeYaw = homeYaw;
        }

        private void Awake()
        {
            if (_spawner == null) _spawner = GetComponent<CharacterAvatarSpawner>();
            if (_mover == null) _mover = GetComponent<ThirdPersonMover>();
            if (_mover != null) _mover.SetCombatDodgeEnabled(false);
            if (_locomotion == null) _locomotion = GetComponent<CharacterLocomotionAnimator>();
            if (_expression == null) _expression = GetComponent<CharacterExpressionController>();
            if (_performanceDirector == null) _performanceDirector = GetComponent<CampPartnerPerformanceDirector>();
            if (_interactable == null) _interactable = GetComponent<IslandWorldInteractable>();
        }

        private void OnEnable()
        {
            if (_spawner != null) _spawner.VisualSpawned += HandleVisualSpawned;
            if (_expression != null && _eventBus != null) _expression.BindEventBus(_eventBus);
        }

        private void Start()
        {
            if (_mover != null) _mover.SetCombatDodgeEnabled(false);
            EnsurePerformanceInitialized();
            ApplyBehaviorState(preserveReadingPose: _isHoldingReadingPose);
        }

        private void OnDisable()
        {
            if (_spawner != null) _spawner.VisualSpawned -= HandleVisualSpawned;
        }

        private void HandleVisualSpawned(GameObject avatar, RuntimeAnimatorController _)
        {
            _performanceInitialized = false;
            EnsurePerformanceInitialized();
            ApplyBehaviorState(preserveReadingPose: _isHoldingReadingPose);
        }

        public void EnsurePerformanceInitialized()
        {
            if (_performanceInitialized || _performanceDirector == null || SpawnedAvatar == null) return;
            _performanceInitialized = true;
            _performanceDirector.Configure(_expression, null, _visualLibrary);
            _performanceDirector.RefreshForPartner(SpawnedAvatar, CharacterId);
            bool nearDesk = FlatDistance(transform.position, _homePosition) <= DeskReadingRadius;
            _performanceDirector.SetRestAwayFromDesk(!nearDesk);
        }

        public void SetBehaviorMode(CompanionBehaviorMode mode, bool preserveReadingPose = false)
        {
            _behaviorMode = mode;
            EnsurePerformanceInitialized();
            ApplyBehaviorState(preserveReadingPose);
        }

        public void SetObserverTransform(Transform observer)
        {
            if (_performanceDirector != null) _performanceDirector.SetObserverTransform(observer);
        }

        public void TeleportQuietly(Vector3 position, Quaternion rotation, bool updateSpawnPoint = false)
        {
            CharacterController cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            if (_mover != null)
            {
                if (updateSpawnPoint) _mover.SetSpawnPoint(position, rotation);
                _mover.SyncVerticalState(-2f, true);
            }
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        public void NotifyActivePlayerMovement() => ReleaseReadingPoseForMovement();
        public void ClearUserStowedDeskBook() { _userStowedDeskBook = false; _leftDeskZoneSinceStow = false; }

        private bool IsNearDeskGrounded =>
            FlatDistance(transform.position, _homePosition) <= DeskReadingRadius
            && Mathf.Abs(transform.position.y - _homePosition.y) <= 0.65f
            && (_mover == null || _mover.IsGrounded);

        private void Update()
        {
            if (_userStowedDeskBook && _supportsDeskReading)
            {
                float distToDesk = FlatDistance(transform.position, _homePosition);
                if (distToDesk > DeskReadingRadius + 1.0f) _leftDeskZoneSinceStow = true;
                else if (_leftDeskZoneSinceStow && distToDesk <= 1.8f) ClearUserStowedDeskBook();
            }

            if (_behaviorMode == CompanionBehaviorMode.AutonomousCamp && _pendingDeskReadingOnLand && !_userStowedDeskBook && IsNearDeskGrounded)
            {
                _pendingDeskReadingOnLand = false;
                if (_performanceDirector != null)
                {
                    _performanceDirector.SetRestAwayFromDesk(false);
                    _performanceDirector.ResetToCampReadingIfClaude();
                }

                return;
            }

            if (_behaviorMode != CompanionBehaviorMode.PlayerControlled || !_isHoldingReadingPose) return;
            if (_mover != null && _mover.HasActiveMovementIntent())
            {
                ReleaseReadingPoseForMovement();
            }
        }

        private void ReleaseReadingPoseForMovement()
        {
            if (!_isHoldingReadingPose) return;
            _isHoldingReadingPose = false;
            _userStowedDeskBook = true;
            _leftDeskZoneSinceStow = false;
            if (_performanceDirector != null)
            {
                _performanceDirector.BeginNaturalBookClose();
            }

            if (_mover != null) _mover.SetMovementHoldForPose(false);
        }

        private void ApplyBehaviorState(bool preserveReadingPose)
        {
            bool nearDeskFlat = FlatDistance(transform.position, _homePosition) <= DeskReadingRadius;
            bool nearDeskGrounded = IsNearDeskGrounded;
            switch (_behaviorMode)
            {
                case CompanionBehaviorMode.PlayerControlled:
                    _pendingDeskReadingOnLand = false;
                    bool canHoldBook = preserveReadingPose
                        && _supportsDeskReading
                        && nearDeskGrounded
                        && _performanceDirector != null
                        && (_performanceDirector.HasBookProp || _performanceDirector.CurrentState == CampPerformanceState.Reading);

                    _isHoldingReadingPose = canHoldBook;
                    if (_interactable != null) _interactable.IsAvailable = false;

                    if (_mover != null)
                    {
                        _mover.SetExternalBrainDrivingMotion(false);
                        _mover.SetPlayerControlActive(true);
                        _mover.SetMovementHoldForPose(canHoldBook);
                    }

                    if (_performanceDirector != null)
                    {
                        _performanceDirector.enabled = true;
                        _performanceDirector.SetPlayerControlled(true);
                        if (canHoldBook) _performanceDirector.EnterPossessedReadingHold();
                        else _performanceDirector.StowBookImmediately();
                    }
                    break;

                case CompanionBehaviorMode.AutonomousCamp:
                    _isHoldingReadingPose = false;
                    if (_interactable != null) _interactable.IsAvailable = true;
                    if (_mover != null)
                    {
                        _mover.SetExternalBrainDrivingMotion(false);
                        _mover.SetMovementHoldForPose(false);
                        _mover.SetPlayerControlActive(false);
                    }

                    if (_performanceDirector != null)
                    {
                        bool allowDeskRead = _supportsDeskReading && nearDeskGrounded && (preserveReadingPose || !_userStowedDeskBook);
                        _performanceDirector.enabled = true;
                        _performanceDirector.SetPlayerControlled(false);
                        _performanceDirector.SetRestAwayFromDesk(!allowDeskRead);
                        if (allowDeskRead)
                        {
                            _pendingDeskReadingOnLand = false;
                            _performanceDirector.ResetToCampReadingIfClaude();
                        }
                        else if (_supportsDeskReading && nearDeskFlat && !_userStowedDeskBook)
                        {
                            // Wait until passive gravity lands her before resuming desk reading.
                            _pendingDeskReadingOnLand = true;
                            _performanceDirector.StowBookImmediately();
                        }
                        else if (_supportsDeskReading)
                        {
                            _pendingDeskReadingOnLand = false;
                            _performanceDirector.StowBookImmediately();
                        }
                    }
                    break;

                case CompanionBehaviorMode.FollowingPartner:
                case CompanionBehaviorMode.VignetteDirected:
                    _isHoldingReadingPose = false;
                    _pendingDeskReadingOnLand = false;
                    if (_interactable != null) _interactable.IsAvailable = _behaviorMode == CompanionBehaviorMode.FollowingPartner;
                    if (_mover != null)
                    {
                        _mover.SetExternalBrainDrivingMotion(_behaviorMode == CompanionBehaviorMode.FollowingPartner);
                        _mover.SetMovementHoldForPose(false);
                        _mover.SetPlayerControlActive(false);
                    }

                    if (_performanceDirector != null)
                    {
                        _performanceDirector.SetPlayerControlled(false);
                        _performanceDirector.StowBookImmediately();
                        _performanceDirector.enabled = false;
                    }
                    break;
            }
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
            => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
