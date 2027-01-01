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
        public bool IsInputPaused => _isInputPaused;
        public bool IsCompanionStrollActive => _strollingPartner != null && _strollingPartner != _possessedActor;
        public IslandCharacterActor StrollingPartnerActor => IsCompanionStrollActive ? _strollingPartner : null;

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
                r.SetObserverTransform(target != null ? target.transform : null);
                r.SetBehaviorMode(
                    ReferenceEquals(r, target) ? CompanionBehaviorMode.PlayerControlled : CompanionBehaviorMode.AutonomousCamp,
                    preserveReadingPose: false);
            }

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
                    previous.SetBehaviorMode(CompanionBehaviorMode.AutonomousCamp, preserveReadingPose: false);
                }
            }

            target.SetBehaviorMode(CompanionBehaviorMode.PlayerControlled, preserveReadingPose: true);

            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r != null && !ReferenceEquals(r, target)) r.SetObserverTransform(target.transform);
            }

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
        {
            IslandCharacterActor partner = _registry != null ? _registry.FindById(partnerId) : null;
            if (partner == null) return DailyChatSituation.CampDefault;
            if (IsCompanionStrollActive && ReferenceEquals(partner, _strollingPartner))
            {
                CompanionActorBrain brain = partner.GetComponent<CompanionActorBrain>();
                bool leaderMoving = _possessedActor != null && _possessedActor.Mover != null && _possessedActor.Mover.NormalizedSpeed > 0.1f;
                bool partnerMoving = brain != null && (brain.IsMovingTowardLeader || brain.CurrentHorizontalSpeed > 0.25f);
                return (leaderMoving || partnerMoving) ? DailyChatSituation.StrollingWalking : DailyChatSituation.StrollingPaused;
            }

            float homeDist = Vector2.Distance(
                new Vector2(partner.transform.position.x, partner.transform.position.z),
                new Vector2(partner.HomePosition.x, partner.HomePosition.z));
            return homeDist > 5.0f ? DailyChatSituation.RestingAwayFromDesk : DailyChatSituation.CampDefault;
        }

        private void PublishStrollResponse(IslandCharacterActor partner, DialogueTrigger trigger)
        {
            if (!_isDailyActive || _eventBus == null || partner == null) return;
            DialogueContext ctx = new DialogueContext { ActiveCharacterId = partner.CharacterId };
            DialogueLine line = _strollResponseProvider.TryProduceLine(trigger, ctx, Time.unscaledTimeAsDouble);
            if (line == null) return;
            _eventBus.PublishDialogueLine(line.WithExplicitCampChat(false));
            if (partner.PerformanceDirector != null && partner.PerformanceDirector.isActiveAndEnabled)
            {
                partner.PerformanceDirector.NotifyDialogueStarted(line.DisplaySeconds, driveExpression: false);
            }
        }

        public IslandCharacterActor FindNearestPartnerInRange(float maxDistance = -1f)
        {
            if (_registry == null || _possessedActor == null) return null;
            bool useInteractableCheck = maxDistance < 0f;
            float range = maxDistance > 0f ? maxDistance : _partnerInteractRange;
            IslandCharacterActor best = null;
            float bestDist = float.PositiveInfinity;
            Vector3 leaderPos = _possessedActor.transform.position;

            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r == null || ReferenceEquals(r, _possessedActor) || !r.gameObject.activeInHierarchy) continue;
                if (useInteractableCheck && r.Interactable != null && !r.Interactable.IsPlayerInRange(leaderPos)) continue;
                float d = Vector2.Distance(
                    new Vector2(leaderPos.x, leaderPos.z),
                    new Vector2(r.transform.position.x, r.transform.position.z));
                if (d <= range && d < bestDist && Mathf.Abs(leaderPos.y - r.transform.position.y) <= 2.8f)
                {
                    best = r;
                    bestDist = d;
                }
            }

            return best;
        }

        public IslandWorldInteractable GetNearestPartnerInteractable()
        {
            IslandCharacterActor partner = FindNearestPartnerInRange(3.6f);
            return partner != null ? partner.Interactable : null;
        }

        private void Update()
        {
            if (!_isDailyActive || _isInputPaused || _registry == null) return;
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

            var list = new List<DailyResidentSnapshot>(_registry != null ? _registry.Residents.Count : 0);
            if (_registry == null) return list;
            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r == null) continue;
                list.Add(new DailyResidentSnapshot
                {
                    CharacterId = r.CharacterId,
                    Position = r.transform.position,
                    Rotation = r.transform.rotation,
                    Mode = r.BehaviorMode,
                    WasFollowing = IsCompanionStrollActive && ReferenceEquals(r, _strollingPartner),
                    WasHoldingReadingPose = r.IsHoldingReadingPose
                });
            }

            return list;
        }

        private void SetDailyResidentsVisible(bool visible)
        {
            _isDailyActive = visible;
            if (_registry == null) return;
            for (int i = 0; i < _registry.Residents.Count; i++)
            {
                IslandCharacterActor r = _registry.Residents[i];
                if (r != null) r.gameObject.SetActive(visible);
            }
        }

        private void RestoreFromSnapshots(
            IReadOnlyList<DailyResidentSnapshot> snapshots,
            string savedPossessedId,
            bool savedStrollActive,
            string savedPartnerId)
        {
            if (_registry == null) return;
            for (int i = 0; i < snapshots.Count; i++)
            {
                DailyResidentSnapshot s = snapshots[i];
                IslandCharacterActor r = _registry.FindById(s.CharacterId);
                if (r == null) continue;
                r.gameObject.SetActive(true);
                r.TeleportQuietly(s.Position, s.Rotation);
            }

            _possessedActor = _registry.FindById(savedPossessedId) ?? _registry.GetAtSlot(0);
            _strollingPartner = savedStrollActive ? _registry.FindById(savedPartnerId) : null;
            if (ReferenceEquals(_strollingPartner, _possessedActor)) _strollingPartner = null;

            for (int i = 0; i < snapshots.Count; i++)
            {
                DailyResidentSnapshot s = snapshots[i];
                IslandCharacterActor r = _registry.FindById(s.CharacterId);
                if (r == null) continue;
                r.SetObserverTransform(_possessedActor != null ? _possessedActor.transform : null);
                CompanionBehaviorMode mode = ReferenceEquals(r, _possessedActor)
                    ? CompanionBehaviorMode.PlayerControlled
                    : (ReferenceEquals(r, _strollingPartner) ? CompanionBehaviorMode.FollowingPartner : CompanionBehaviorMode.AutonomousCamp);
                r.SetBehaviorMode(mode, preserveReadingPose: s.WasHoldingReadingPose);
            }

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
