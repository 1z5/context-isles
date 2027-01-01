using System;
using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.UI;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Transfers player input control and orbit camera target smoothly between independent
    /// daily residents without destroying/rebuilding avatars or teleporting characters.
    /// Preserves active stroll companionship across leader swaps and Tide round-trips.
    /// </summary>
    public sealed class DailyPossessionController : MonoBehaviour
    {
        private const float DefaultCameraBlendSeconds = 0.35f;

        [SerializeField] private IslandResidentRegistry _registry;
        [SerializeField] private DailyModeCoordinator _dailyCoordinator;
        [SerializeField] private MainIslandExpeditionController _expedition;
        [SerializeField] private SimpleOrbitCameraRig _cameraRig;
        [SerializeField] private CombatHudController _combatHud;
        [SerializeField] private CombatEventBus _eventBus;
        [SerializeField] private string _initialPossessedId = CharacterIds.DeepSeek;
        [SerializeField] private float _partnerInteractRange = 3.6f;

        private readonly LocalPresetDialogueProvider _strollResponseProvider = new LocalPresetDialogueProvider();
        private IslandCharacterActor _possessedActor;
        private IslandCharacterActor _strollingPartner;
        private bool _isDailyActive = true;
        private bool _isFreeObserveActive;
        private bool _isDailySlowWalkEnabled;
        private string _preObservePossessedId;
        private bool _isInputPaused;
        private bool _waitForDigitRelease;
        private bool _hasSavedCameraOrbit;
        private float _savedCamYaw;
        private float _savedCamPitch;
        private float _savedCamDistance;

        public IslandResidentRegistry Registry => _registry;
        public string PossessedCharacterId => _possessedActor != null ? _possessedActor.CharacterId : string.Empty;
        public IslandCharacterActor PossessedActor => _possessedActor;
        public bool IsDailyActive => _isDailyActive;
        public bool IsFreeObserveActive => _isFreeObserveActive;
        public bool IsDailySlowWalkEnabled => _isDailySlowWalkEnabled;
        public bool IsInputPaused => _isInputPaused;
        public bool IsCompanionStrollActive => _strollingPartner != null && (_isFreeObserveActive || _strollingPartner != _possessedActor);
        public IslandCharacterActor StrollingPartnerActor => IsCompanionStrollActive ? _strollingPartner : null;

        public void SetDailySlowWalkEnabled(bool enabled)
        {
            _isDailySlowWalkEnabled = enabled;
            SyncSlowWalkToAllResidents();
        }

        private void SyncSlowWalkToAllResidents()
        {
            if (_registry == null) return;
            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r != null && r.Mover != null) r.Mover.SetDailySlowWalk(_isDailySlowWalkEnabled);
            }
        }

        public event Action<IslandCharacterActor, IslandCharacterActor> PossessionChanged;
        public event Action<bool, IslandCharacterActor> StrollStateChanged;

        public void ConfigureForSetup(
            IslandResidentRegistry registry,
            DailyModeCoordinator dailyCoordinator,
            SimpleOrbitCameraRig cameraRig,
            CombatHudController combatHud,
            CombatEventBus eventBus,
            string initialPossessedId = CharacterIds.DeepSeek,
            MainIslandExpeditionController expedition = null)
        {
            _registry = registry;
            _dailyCoordinator = dailyCoordinator;
            if (expedition != null) _expedition = expedition;
            _cameraRig = cameraRig;
            _combatHud = combatHud;
            _eventBus = eventBus;
            _initialPossessedId = initialPossessedId;
            BindCoordinatorHooks();
        }

        private void Awake() => BindCoordinatorHooks();

        private void Start()
        {
            if (_registry == null || _registry.Residents.Count == 0) return;
            InitializeDailyState(instantCamera: true);
        }

        private void BindCoordinatorHooks()
        {
            if (_dailyCoordinator != null)
            {
                _dailyCoordinator.BindDailyResidentHooks(
                    CaptureResidentSnapshots,
                    () => PossessedCharacterId,
                    () => IsCompanionStrollActive,
                    () => _strollingPartner != null ? _strollingPartner.CharacterId : string.Empty,
                    SetDailyResidentsVisible,
                    RestoreFromSnapshots);
            }

            if (_expedition != null)
            {
                _expedition.BindDailyActorAccessors(
                    () => _possessedActor != null ? _possessedActor.Mover : null,
                    () =>
                    {
                        IslandCharacterActor near = FindNearestPartnerInRange();
                        if (near != null) return near.CharacterId;
                        return _registry != null && _possessedActor != null
                            ? (_registry.FindPartnerOf(_possessedActor.CharacterId)?.CharacterId ?? string.Empty)
                            : string.Empty;
                    },
                    () =>
                    {
                        IslandCharacterActor near = FindNearestPartnerInRange();
                        if (near != null) return near.transform;
                        return _strollingPartner != null ? _strollingPartner.transform : null;
                    },
                    GetNearestPartnerInteractable,
                    (partnerId, duration) =>
                    {
                        IslandCharacterActor actor = _registry != null ? _registry.FindById(partnerId) : null;
                        if (actor != null && actor.PerformanceDirector != null)
                        {
                            actor.PerformanceDirector.NotifyDialogueStarted(duration, driveExpression: false);
                        }
                    },
                    () => PossessedCharacterId,
                    GetChatSituationForPartner);
            }
        }

        public void InitializeDailyState(bool instantCamera = true)
        {
            if (_registry == null || _registry.Residents.Count == 0) return;
            IslandCharacterActor target = _registry.FindById(_initialPossessedId) ?? _registry.GetAtSlot(0);
            _strollingPartner = null;
            _possessedActor = target;
            _isDailyActive = true;

            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r == null) continue;
                r.gameObject.SetActive(true);
                r.SetObserverTransform(ReferenceEquals(r, target) ? null : (target != null ? target.transform : null));
                r.SetBehaviorMode(
                    ReferenceEquals(r, target) ? CompanionBehaviorMode.PlayerControlled : CompanionBehaviorMode.AutonomousCamp,
                    preserveReadingPose: false);
            }
            SyncSlowWalkToAllResidents();

            if (_cameraRig != null && target != null)
            {
                if (instantCamera) _cameraRig.SetTargetImmediate(target.transform);
                else _cameraRig.SetTargetSmooth(target.transform, DefaultCameraBlendSeconds);
            }
        }

        public void SetInputPaused(bool paused)
        {
            if (_isInputPaused && !paused) _waitForDigitRelease = true;
            _isInputPaused = paused;
        }

        public bool SwitchToSlot(int slotIndex)
        {
            if (_registry == null) return false;
            IslandCharacterActor target = _registry.GetAtSlot(slotIndex);
            return target != null && SwitchToCharacterId(target.CharacterId);
        }

        public bool SwitchToCharacterId(string characterId, bool instantCamera = false)
        {
            if (!_isDailyActive || _registry == null || string.IsNullOrEmpty(characterId)) return false;
            IslandCharacterActor target = _registry.FindById(characterId);
            if (target == null || ReferenceEquals(target, _possessedActor)) return false;

            IslandCharacterActor previous = _possessedActor;
            bool wasStrolling = IsCompanionStrollActive;
            bool swappedWithStroller = wasStrolling && ReferenceEquals(target, _strollingPartner);

            _possessedActor = target;
            if (previous != null)
            {
                if (swappedWithStroller)
                {
                    _strollingPartner = previous;
                    previous.SetBehaviorMode(CompanionBehaviorMode.FollowingPartner, preserveReadingPose: false);
                }
                else
                {
                    previous.ClearUserStowedDeskBook();
                    previous.SetBehaviorMode(CompanionBehaviorMode.AutonomousCamp, preserveReadingPose: false);
                }
            }

            target.SetBehaviorMode(CompanionBehaviorMode.PlayerControlled, preserveReadingPose: true);

            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r != null) r.SetObserverTransform(ReferenceEquals(r, target) ? null : target.transform);
            }
            SyncSlowWalkToAllResidents();

            if (_cameraRig != null)
            {
                if (instantCamera) _cameraRig.SetTargetImmediate(target.transform);
                else _cameraRig.SetTargetSmooth(target.transform, DefaultCameraBlendSeconds);
            }

            if (_combatHud != null && _combatHud.IsCampDialogueActive)
            {
                string speakerId = _combatHud.ActiveDialogue != null ? _combatHud.ActiveDialogue.SpeakerId : string.Empty;
                IslandCharacterActor speaker = !string.IsNullOrEmpty(speakerId) ? _registry.FindById(speakerId) : null;
                speaker?.Expression?.ClearSpeechAndTempEmotion();
                speaker?.PerformanceDirector?.ClearDialogueState();
                _combatHud.DismissCampDialogue();
            }

            PossessionChanged?.Invoke(previous, target);
            if (swappedWithStroller) StrollStateChanged?.Invoke(true, _strollingPartner);
            return true;
        }

        public bool InvitePartner(string partnerId)
        {
            if (!_isDailyActive || _registry == null || _possessedActor == null) return false;
            IslandCharacterActor partner = string.IsNullOrEmpty(partnerId)
                ? _registry.FindPartnerOf(_possessedActor.CharacterId)
                : _registry.FindById(partnerId);
            if (partner == null || ReferenceEquals(partner, _possessedActor)) return false;

            if (_strollingPartner != null && !ReferenceEquals(_strollingPartner, partner))
            {
                _strollingPartner.SetBehaviorMode(CompanionBehaviorMode.AutonomousCamp, preserveReadingPose: false);
            }

            _strollingPartner = partner;
            partner.SetBehaviorMode(CompanionBehaviorMode.FollowingPartner, preserveReadingPose: false);
            PublishStrollResponse(partner, DialogueTrigger.DailyStrollInvited);
            StrollStateChanged?.Invoke(true, partner);
            return true;
        }

        public bool DismissPartner(string partnerId = null)
        {
            if (_strollingPartner == null) return false;
            if (!string.IsNullOrEmpty(partnerId)
                && !string.Equals(_strollingPartner.CharacterId, partnerId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            IslandCharacterActor dismissed = _strollingPartner;
            _strollingPartner = null;
            dismissed.PerformanceDirector?.ClearDialogueState();
            dismissed.SetBehaviorMode(CompanionBehaviorMode.AutonomousCamp, preserveReadingPose: false);
            PublishStrollResponse(dismissed, DialogueTrigger.DailyStrollDismissed);
            StrollStateChanged?.Invoke(false, dismissed);
            return true;
        }

        public DailyChatSituation GetChatSituationForPartner(string partnerId)
            => DailyStrollDialogueHelper.GetChatSituationForPartner(_registry, _possessedActor, _strollingPartner, IsCompanionStrollActive, partnerId);

        public IslandCharacterActor FindNearestPartnerInRange(float maxDistance = -1f)
            => DailyStrollDialogueHelper.FindNearestPartnerInRange(_registry, _possessedActor, _partnerInteractRange, maxDistance);

        private void PublishStrollResponse(IslandCharacterActor partner, DialogueTrigger trigger)
            => DailyStrollDialogueHelper.PublishStrollResponse(_strollResponseProvider, _eventBus, _isDailyActive, partner, trigger);

        public IslandWorldInteractable GetNearestPartnerInteractable()
        {
            IslandCharacterActor partner = FindNearestPartnerInRange(3.6f);
            return partner != null ? partner.Interactable : null;
        }

        public bool EnterFreeObserveMode()
        {
            if (!_isDailyActive || _isFreeObserveActive || _registry == null) return false;
            IslandCharacterActor prev = _possessedActor;
            _preObservePossessedId = prev != null ? prev.CharacterId : string.Empty;
            bool prevHeldBook = prev != null && prev.IsHoldingReadingPose && !prev.HasUserStowedDeskBook;

            if (_cameraRig != null)
            {
                _cameraRig.CaptureOrbitState(out _savedCamYaw, out _savedCamPitch, out _savedCamDistance);
                _hasSavedCameraOrbit = true;
            }

            _isFreeObserveActive = true;
            _possessedActor = null;
            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r != null) r.SetObserverTransform(null);
            }

            if (prev != null)
            {
                prev.SetBehaviorMode(CompanionBehaviorMode.AutonomousCamp, preserveReadingPose: prevHeldBook);
            }

            if (_strollingPartner != null)
            {
                _strollingPartner.SetBehaviorMode(CompanionBehaviorMode.AutonomousCamp, preserveReadingPose: false);
            }

            PossessionChanged?.Invoke(prev, null);
            return true;
        }

        public bool ExitFreeObserveMode(string overridePossessId = null)
        {
            if (!_isFreeObserveActive || _registry == null) return false;
            string prevLeaderId = _preObservePossessedId;
            string targetId = !string.IsNullOrEmpty(overridePossessId) ? overridePossessId : prevLeaderId;
            IslandCharacterActor target = _registry.FindById(targetId) ?? _registry.GetAtSlot(0);
            if (target == null) return false;

            _isFreeObserveActive = false;
            _preObservePossessedId = string.Empty;
            bool hadStroll = _strollingPartner != null;
            bool swappedWithStroller = hadStroll && ReferenceEquals(target, _strollingPartner);
            if (swappedWithStroller && !string.IsNullOrEmpty(prevLeaderId))
            {
                IslandCharacterActor prevLeader = _registry.FindById(prevLeaderId);
                if (prevLeader != null && !ReferenceEquals(prevLeader, target)) _strollingPartner = prevLeader;
            }

            _possessedActor = target;
            bool keepClaudeBook = target.SupportsDeskReading && !target.HasUserStowedDeskBook
                && target.PerformanceDirector != null && target.PerformanceDirector.HasBookProp;
            target.SetBehaviorMode(CompanionBehaviorMode.PlayerControlled, preserveReadingPose: keepClaudeBook);

            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r == null) continue;
                r.SetObserverTransform(ReferenceEquals(r, target) ? null : target.transform);
                if (ReferenceEquals(r, target)) continue;
                bool isStroller = hadStroll && ReferenceEquals(r, _strollingPartner);
                r.SetBehaviorMode(isStroller ? CompanionBehaviorMode.FollowingPartner : CompanionBehaviorMode.AutonomousCamp, preserveReadingPose: false);
            }
            SyncSlowWalkToAllResidents();

            if (_cameraRig != null)
            {
                if (!swappedWithStroller && string.IsNullOrEmpty(overridePossessId) && _hasSavedCameraOrbit)
                {
                    _cameraRig.RestoreOrbitState(_savedCamYaw, _savedCamPitch, _savedCamDistance, target.transform);
                }
                else
                {
                    _cameraRig.SetTargetSmooth(target.transform, DefaultCameraBlendSeconds);
                }

                _hasSavedCameraOrbit = false;
            }

            PossessionChanged?.Invoke(null, target);
            if (hadStroll) StrollStateChanged?.Invoke(IsCompanionStrollActive, _strollingPartner);
            return true;
        }

        private void Update()
        {
            if (!_isDailyActive || _isFreeObserveActive || _isInputPaused || _registry == null) return;
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (_waitForDigitRelease)
            {
                if (IsAnyDigitPressed(kb)) return;
                _waitForDigitRelease = false;
            }

            for (int i = 0; i < Math.Min(9, _registry.Residents.Count); i++)
            {
                Key key = Key.Digit1 + i;
                if (kb[key].wasPressedThisFrame)
                {
                    SwitchToSlot(i);
                    return;
                }
            }

            if (kb.cKey.wasPressedThisFrame)
            {
                SetDailySlowWalkEnabled(!_isDailySlowWalkEnabled);
            }

            if (kb.gKey.wasPressedThisFrame)
            {
                TryToggleStrollWithNearbyOrCurrentPartner();
            }
        }

        public bool TryToggleStrollWithNearbyOrCurrentPartner()
        {
            if (!_isDailyActive || _possessedActor == null) return false;
            if (IsCompanionStrollActive)
            {
                return DismissPartner(_strollingPartner.CharacterId);
            }

            IslandCharacterActor near = FindNearestPartnerInRange(_partnerInteractRange);
            if (near == null) return false;
            return InvitePartner(near.CharacterId);
        }

        private IReadOnlyList<DailyResidentSnapshot> CaptureResidentSnapshots()
        {
            if (_cameraRig != null)
            {
                _cameraRig.CaptureOrbitState(out _savedCamYaw, out _savedCamPitch, out _savedCamDistance);
                _hasSavedCameraOrbit = true;
            }
            else
            {
                _hasSavedCameraOrbit = false;
            }

            return DailyResidentSnapshotHelper.CaptureSnapshots(_registry, _strollingPartner, IsCompanionStrollActive);
        }

        private void SetDailyResidentsVisible(bool visible)
        {
            _isDailyActive = visible;
            DailyResidentSnapshotHelper.SetResidentsVisible(_registry, visible);
        }

        private void RestoreFromSnapshots(
            IReadOnlyList<DailyResidentSnapshot> snapshots,
            string savedPossessedId,
            bool savedStrollActive,
            string savedPartnerId)
        {
            if (_registry == null) return;
            DailyResidentSnapshotHelper.RestoreResidents(
                _registry, snapshots, savedPossessedId, savedStrollActive, savedPartnerId,
                out _possessedActor, out _strollingPartner);

            if (_cameraRig != null && _possessedActor != null)
            {
                if (_hasSavedCameraOrbit)
                {
                    _cameraRig.RestoreOrbitState(_savedCamYaw, _savedCamPitch, _savedCamDistance, _possessedActor.transform);
                    _hasSavedCameraOrbit = false;
                }
                else
                {
                    _cameraRig.SetTargetImmediate(_possessedActor.transform);
                }
            }

            PossessionChanged?.Invoke(null, _possessedActor);
            StrollStateChanged?.Invoke(IsCompanionStrollActive, _strollingPartner);
        }

        private static bool IsAnyDigitPressed(Keyboard kb)
        {
            for (int i = 0; i < 9; i++)
            {
                if (kb[Key.Digit1 + i].isPressed) return true;
            }

            return false;
        }
    }
}
