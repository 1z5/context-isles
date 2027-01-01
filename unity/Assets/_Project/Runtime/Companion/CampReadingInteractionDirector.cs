using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.CameraRig;
using ContextIsles.Runtime.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ContextIsles.Runtime.Companion
{
    public enum ReadingBeat { IdleSeparate = 0, PeekIn = 1, ShiftAway = 2, LeanCloser = 3, SmileAndShare = 4, SettleBack = 5 }

    /// <summary>
    /// Spontaneous ~20s camp reading peek-and-share interaction between DeepSeek and Claude.
    /// Triggers naturally from the initial MainIsland camp state without manual staging or [V],
    /// routes DeepSeek cleanly around the hearth to Claude's open flank, choreographs 5 readable
    /// beats with book shifting + facial expressions, and cancels immediately with zero teleport
    /// on any player movement, switch, stroll, chat, or Tide transition.
    /// </summary>
    [DefaultExecutionOrder(-55)]
    public sealed class CampReadingInteractionDirector : MonoBehaviour
    {
        private const float PeekInDuration = 3.5f;
        private const float ShiftAwayDuration = 3.5f;
        private const float LeanCloserDuration = 4.0f;
        private const float SmileShareDuration = 6.5f;
        private const float SettleBackDuration = 2.5f;
        private const float ApproachSpeed = 1.55f;
        private const float CompleteCooldownSeconds = 45f;
        private const float CancelCooldownSeconds = 18f;

        [SerializeField] private IslandResidentRegistry _registry;
        [SerializeField] private DailyPossessionController _possession;
        [SerializeField] private DailyModeCoordinator _dailyCoordinator;
        [SerializeField] private MainIslandExpeditionController _expedition;
        [SerializeField] private IslandAudioDirector _audioDirector;
        [SerializeField] private SimpleOrbitCameraRig _cameraRig;

        private float _normalIdleDelay = 4.5f;
        private float _freeObserveIdleDelay = 1.5f;
        private Func<bool> _isFreeObserveQuery;
        private float _campIdleSeconds;
        private float _cooldownRemaining;
        private float _beatElapsed;
        private bool _isApproaching;
        private bool _isPlaying;
        private bool _softFramingReleasedByUser;
        private bool _hasPlayerMovedAwayFromOpening;
        private bool _playedShiftCloth;
        private bool _playedShareFlip;
        private bool _usingHearthWaypoint;
        private Vector3 _basePeekSpot;
        private IslandCharacterActor _dsActor;
        private IslandCharacterActor _clActor;
        private CharacterController _dsController;
        private DailyPossessionController _subscribedPossession;

        public ReadingBeat CurrentBeat { get; private set; } = ReadingBeat.IdleSeparate;
        public bool IsPlaying => _isPlaying;
        public bool IsApproaching => _isApproaching;
        public bool HasCompletedOnce { get; private set; }
        public float BeatElapsedSeconds => _beatElapsed;
        public string ActiveSubtitle { get; private set; } = string.Empty;

        public void ConfigureForSetup(
            IslandResidentRegistry registry,
            DailyPossessionController possession,
            DailyModeCoordinator dailyCoordinator,
            MainIslandExpeditionController expedition,
            IslandAudioDirector audioDirector,
            SimpleOrbitCameraRig cameraRig = null)
        {
            _registry = registry;
            _possession = possession;
            _dailyCoordinator = dailyCoordinator;
            _expedition = expedition;
            _audioDirector = audioDirector;
            if (cameraRig != null) _cameraRig = cameraRig;
            if (isActiveAndEnabled) SyncPossessionSubscriptions();
        }

        public void SetFreeObserveActiveQuery(Func<bool> isFreeObserveQuery) => _isFreeObserveQuery = isFreeObserveQuery;

        public void SetIdleTriggerDelaysForTest(float normalIdleSeconds, float freeObserveSeconds)
        {
            _normalIdleDelay = Mathf.Max(0.1f, normalIdleSeconds);
            _freeObserveIdleDelay = Mathf.Max(0.1f, freeObserveSeconds);
        }

        public void ForceTriggerForTest()
        {
            ResolveActors();
            if (_dsActor == null || _clActor == null) return;
            _hasPlayerMovedAwayFromOpening = false;
            BeginInteraction();
        }

        public void CancelCleanly() => StopInteraction(completed: false, cancelCooldown: CancelCooldownSeconds);

        private void OnEnable() => SyncPossessionSubscriptions();

        private void OnDisable()
        {
            UnsubscribePossession();
            if (_isPlaying) StopInteraction(completed: false, cancelCooldown: 0f);
        }

        private void SyncPossessionSubscriptions()
        {
            if (ReferenceEquals(_subscribedPossession, _possession)) return;
            UnsubscribePossession();
            _subscribedPossession = _possession;
            if (_subscribedPossession != null)
            {
                _subscribedPossession.PossessionChanged += HandlePossessionChanged;
                _subscribedPossession.StrollStateChanged += HandleStrollStateChanged;
            }
        }

        private void UnsubscribePossession()
        {
            if (_subscribedPossession == null) return;
            _subscribedPossession.PossessionChanged -= HandlePossessionChanged;
            _subscribedPossession.StrollStateChanged -= HandleStrollStateChanged;
            _subscribedPossession = null;
        }

        private bool IsFreeObserveActive()
            => (_possession != null && _possession.IsFreeObserveActive)
                || (_isFreeObserveQuery != null && _isFreeObserveQuery());

        private void HandlePossessionChanged(IslandCharacterActor _, IslandCharacterActor __)
        {
            // Entering Free Observe fires PossessionChanged(prev, null); allow observing freely!
            if (IsFreeObserveActive())
            {
                _cameraRig?.SetSoftFramingHint(false);
                return;
            }
            if (_isPlaying) CancelCleanly();
        }

        private void HandleStrollStateChanged(bool active, IslandCharacterActor _)
        {
            if (active && _isPlaying) CancelCleanly();
        }

        private void Update()
        {
            SyncPossessionSubscriptions();
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (_cooldownRemaining > 0f) _cooldownRemaining = Mathf.Max(0f, _cooldownRemaining - dt);

            ResolveActors();
            if (!IsEnvironmentEligible())
            {
                _campIdleSeconds = 0f;
                if (_isPlaying) CancelCleanly();
                return;
            }

            if (HasDisruptingPlayerInput())
            {
                if (!IsFreeObserveActive()) _hasPlayerMovedAwayFromOpening = true;
                _campIdleSeconds = 0f;
                if (_isPlaying) CancelCleanly();
                return;
            }

            if (!IsFreeObserveActive() && _possession != null && _possession.PossessedActor != null
                && FlatDist(_possession.PossessedActor.transform.position, _possession.PossessedActor.HomePosition) > 2.2f)
            {
                _hasPlayerMovedAwayFromOpening = true;
            }

            if (!_isPlaying)
            {
                bool inFreeObserve = IsFreeObserveActive();
                float requiredIdle = inFreeObserve ? _freeObserveIdleDelay : _normalIdleDelay;
                _campIdleSeconds += dt;
                if (_cooldownRemaining <= 0f && _campIdleSeconds >= requiredIdle)
                {
                    BeginInteraction();
                }

                return;
            }

            if (_isPlaying && _dsActor != null && _dsActor.PerformanceDirector != null && _dsActor.PerformanceDirector.enabled)
            {
                _dsActor.PerformanceDirector.enabled = false;
            }

            ComputeStageAxes(out Vector3 stageFwd, out Vector3 stageRight);
            Quaternion clStageRot = Quaternion.LookRotation((stageFwd * 0.66f - stageRight * 0.75f).normalized, Vector3.up);
            _clActor.transform.rotation = Quaternion.RotateTowards(_clActor.transform.rotation, clStageRot, 65f * dt);

            if (_isApproaching) UpdateApproach(dt);
            else UpdateBeatChoreography(dt);
        }

        private void BeginInteraction()
        {
            _isPlaying = true;
            _isApproaching = true;
            _beatElapsed = 0f;
            _playedShiftCloth = false;
            _playedShareFlip = false;
            _softFramingReleasedByUser = false;
            _campIdleSeconds = 0f;
            CurrentBeat = ReadingBeat.IdleSeparate;
            ActiveSubtitle = string.Empty;

            Vector3 clPos = _clActor.transform.position;
            ComputeStageAxes(out Vector3 stageFwd, out Vector3 stageRight);
            _basePeekSpot = clPos - stageRight * 0.78f - stageFwd * 0.18f;
            _basePeekSpot.y = clPos.y;
            _usingHearthWaypoint = _dsActor.transform.position.z < -32.8f && _dsActor.transform.position.x < 2.1f;

            _clActor.PerformanceDirector?.SetReadingInteractionOverride(true, 0f, 0f);
            if (_dsActor.PerformanceDirector != null)
            {
                _dsActor.PerformanceDirector.ClearDialogueState();
                _dsActor.PerformanceDirector.enabled = false;
            }
            if (_dsActor.Mover != null) _dsActor.Mover.SetExternalBrainDrivingMotion(true);
            if (_dsActor.Expression != null) _dsActor.Expression.SetWhaleTailFlare(true);
        }

        private void ComputeStageAxes(out Vector3 stageFwd, out Vector3 stageRight)
        {
            stageFwd = _clActor != null ? _clActor.HomeRotation * Vector3.forward : Vector3.back;
            stageFwd.y = 0f;
            if (stageFwd.sqrMagnitude < 0.001f) stageFwd = Vector3.back;
            stageFwd.Normalize();
            stageRight = Vector3.Cross(Vector3.up, stageFwd).normalized;
        }

        private void UpdateApproach(float dt)
        {
            Vector3 dsPos = _dsActor.transform.position;
            Vector3 waypoint = _usingHearthWaypoint
                ? new Vector3(2.45f, _clActor.transform.position.y, -32.8f)
                : _basePeekSpot;
            Vector3 delta = waypoint - dsPos;
            delta.y = 0f;
            float dist = delta.magnitude;

            if (_usingHearthWaypoint && dist <= 0.65f)
            {
                _usingHearthWaypoint = false;
                return;
            }

            if (!_usingHearthWaypoint && dist <= 0.16f)
            {
                _isApproaching = false;
                _beatElapsed = 0f;
                CurrentBeat = ReadingBeat.PeekIn;
                if (_dsActor.Mover != null) _dsActor.Mover.SetExternalNormalizedSpeed(0f);
                if (_dsActor.Locomotion != null) _dsActor.Locomotion.SetExternalLocomotionTelemetry(true, 0f, true, 0f);
                TryApplySoftFraming();
                return;
            }

            Vector3 dir = delta / Mathf.Max(0.001f, dist);
            Vector3 step = dir * Mathf.Min(dist, ApproachSpeed * dt) + Vector3.down * (2.5f * dt);
            if (_dsController != null && _dsController.enabled) _dsController.Move(step);
            else _dsActor.transform.position += dir * Mathf.Min(dist, ApproachSpeed * dt);

            _dsActor.transform.rotation = Quaternion.RotateTowards(
                _dsActor.transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 260f * dt);
            if (_dsActor.Mover != null) _dsActor.Mover.SetExternalNormalizedSpeed(0.29f);
            if (_dsActor.Locomotion != null) _dsActor.Locomotion.SetExternalLocomotionTelemetry(true, 0.29f, true, -2f);
        }

        private void TryApplySoftFraming()
        {
            if (_cameraRig == null || _softFramingReleasedByUser) return;
            if (IsFreeObserveActive()) return;

            ComputeStageAxes(out Vector3 stageFwd, out Vector3 stageRight);
            Vector3 duoMid = (_dsActor.transform.position + _clActor.transform.position) * 0.5f + Vector3.up * 1.24f;
            Vector3 viewFromDir = (stageFwd * 0.96f - stageRight * 0.14f).normalized;
            float desiredYaw = Mathf.Atan2(-viewFromDir.x, -viewFromDir.z) * Mathf.Rad2Deg;
            _cameraRig.SetSoftFramingHint(true, duoMid, desiredYaw, 7.2f, 2.12f);
        }

        private void UpdateBeatChoreography(float dt)
        {
            _beatElapsed += dt;
            if (_cameraRig != null && !_softFramingReleasedByUser)
            {
                if (_cameraRig.IsSoftFramingActive) TryApplySoftFraming();
                else if (CurrentBeat != ReadingBeat.IdleSeparate && !IsFreeObserveActive())
                    _softFramingReleasedByUser = true;
            }
            ComputeStageAxes(out Vector3 stageFwd, out Vector3 stageRight);
            Quaternion dsStageRot = Quaternion.LookRotation((stageFwd * 0.98f + stageRight * 0.18f).normalized, Vector3.up);
            Vector3 clPos = _clActor.transform.position;
            Vector3 dsEye = _dsActor.transform.position + Vector3.up * 1.44f;
            Vector3 bookPos = ResolveBookWorldPos(clPos);

            switch (CurrentBeat)
            {
                case ReadingBeat.PeekIn:
                    ActiveSubtitle = string.Empty;
                    _dsActor.transform.rotation = Quaternion.RotateTowards(_dsActor.transform.rotation, dsStageRot, 200f * dt);
                    SetExpr(_dsActor, CharacterEmotion.Focused, bookPos, 0.95f, 10f, -6f, 8f, tailFlare: true);
                    _dsActor.Expression?.SetBodyLeanBias(8f, -6f, 4f);
                    SetExpr(_clActor, CharacterEmotion.Focused, bookPos, 0.0f, 12f, 0f, 0f, tailFlare: false);
                    _clActor.Expression?.SetBodyLeanBias(4f, 0f, 0f);
                    _clActor.PerformanceDirector?.SetReadingInteractionOverride(true, 0f, 0f);
                    if (_beatElapsed >= PeekInDuration) AdvanceBeat(ReadingBeat.ShiftAway);
                    break;

                case ReadingBeat.ShiftAway:
                    ActiveSubtitle = string.Empty;
                    if (!_playedShiftCloth) { _playedShiftCloth = true; _audioDirector?.PlayClothRustle(); }
                    float shiftT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_beatElapsed / 0.85f));
                    _dsActor.transform.rotation = Quaternion.RotateTowards(_dsActor.transform.rotation, dsStageRot, 180f * dt);
                    _clActor.PerformanceDirector?.SetReadingInteractionOverride(true, 28f * shiftT, 0.10f * shiftT);
                    SetExpr(_clActor, _beatElapsed < 0.7f ? CharacterEmotion.Surprised : CharacterEmotion.Focused, dsEye, 0.85f, 4f, 4f, 12f, false);
                    _clActor.Expression?.SetBodyLeanBias(2f, 5f * shiftT, 18f * shiftT);
                    SetExpr(_dsActor, CharacterEmotion.Surprised, bookPos, 0.95f, 8f, -6f, 6f, true);
                    _dsActor.Expression?.SetBodyLeanBias(6f, -5f, 4f);
                    if (_beatElapsed >= ShiftAwayDuration) AdvanceBeat(ReadingBeat.LeanCloser);
                    break;

                case ReadingBeat.LeanCloser:
                    ActiveSubtitle = string.Empty;
                    Vector3 closerSpot = _basePeekSpot + stageRight * 0.08f + stageFwd * 0.04f;
                    MoveSoftly(_dsActor, _dsController, closerSpot, 0.85f, dt);
                    _dsActor.transform.rotation = Quaternion.RotateTowards(_dsActor.transform.rotation, dsStageRot, 200f * dt);
                    _clActor.PerformanceDirector?.SetReadingInteractionOverride(true, 28f, 0.10f);
                    SetExpr(_clActor, CharacterEmotion.Focused, dsEye, 0.78f, 5f, 5f, 10f, false);
                    _clActor.Expression?.SetBodyLeanBias(2f, 5f, 18f);
                    SetExpr(_dsActor, CharacterEmotion.Focused, bookPos, 1.0f, 11f, -8f, 8f, true);
                    _dsActor.Expression?.SetBodyLeanBias(11f, -8f, 5f);
                    if (_beatElapsed >= LeanCloserDuration) AdvanceBeat(ReadingBeat.SmileAndShare);
                    break;

                case ReadingBeat.SmileAndShare:
                    ActiveSubtitle = (_beatElapsed >= 1.0f && _beatElapsed <= 5.2f) ? "Claude：「……那你来翻页。」" : string.Empty;
                    if (!_playedShareFlip) { _playedShareFlip = true; _audioDirector?.PlayBookFlip(); }
                    float shareT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_beatElapsed / 1.15f));
                    _dsActor.transform.rotation = Quaternion.RotateTowards(_dsActor.transform.rotation, dsStageRot, 180f * dt);
                    _clActor.PerformanceDirector?.SetReadingInteractionOverride(true, Mathf.Lerp(28f, -24f, shareT), Mathf.Lerp(0.10f, -0.08f, shareT));
                    CharacterEmotion clMood = _beatElapsed < 2.0f ? CharacterEmotion.Teasing : CharacterEmotion.Happy;
                    bool mutualGlance = _beatElapsed >= 2.6f && _beatElapsed <= 4.4f;
                    SetExpr(_clActor, clMood, mutualGlance ? dsEye : bookPos, mutualGlance ? 0.9f : 0.45f, 5f, -3f, -5f, false);
                    _clActor.Expression?.SetBodyLeanBias(2f, -3f * shareT, Mathf.Lerp(16f, -8f, shareT));
                    SetExpr(_dsActor, CharacterEmotion.Happy, mutualGlance ? (clPos + Vector3.up * 1.50f) : bookPos, 0.95f, 4f, -4f, 3f, true);
                    _dsActor.Expression?.SetBodyLeanBias(2f, -3f, 3f);
                    if (_beatElapsed >= SmileShareDuration) AdvanceBeat(ReadingBeat.SettleBack);
                    break;

                case ReadingBeat.SettleBack:
                    ActiveSubtitle = string.Empty;
                    float settleT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_beatElapsed / SettleBackDuration));
                    _clActor.PerformanceDirector?.SetReadingInteractionOverride(true, Mathf.Lerp(-24f, 0f, settleT), Mathf.Lerp(-0.08f, 0f, settleT));
                    Vector3 retreatSpot = _basePeekSpot - stageRight * 0.28f;
                    MoveSoftly(_dsActor, _dsController, retreatSpot, 0.9f, dt);
                    SetExpr(_clActor, CharacterEmotion.Relaxed, bookPos, 0f, 14f, 0f, 0f, false);
                    _clActor.Expression?.SetBodyLeanBias(Mathf.Lerp(2f, 0f, settleT), Mathf.Lerp(-3f, 0f, settleT), Mathf.Lerp(-8f, 0f, settleT));
                    SetExpr(_dsActor, CharacterEmotion.Relaxed, clPos + Vector3.up * 1.48f, 0.55f, 0f, 0f, 0f, true);
                    _dsActor.Expression?.SetBodyLeanBias(Mathf.Lerp(2f, 0f, settleT), Mathf.Lerp(-3f, 0f, settleT), Mathf.Lerp(3f, 0f, settleT));
                    if (_beatElapsed >= SettleBackDuration) StopInteraction(completed: true, cancelCooldown: CompleteCooldownSeconds);
                    break;
            }
        }

        private void AdvanceBeat(ReadingBeat next) { CurrentBeat = next; _beatElapsed = 0f; }

        private void StopInteraction(bool completed, float cancelCooldown)
        {
            _isPlaying = false;
            _isApproaching = false;
            _beatElapsed = 0f;
            _campIdleSeconds = 0f;
            _cooldownRemaining = cancelCooldown;
            CurrentBeat = ReadingBeat.IdleSeparate;
            ActiveSubtitle = string.Empty;
            if (completed) HasCompletedOnce = true;
            _cameraRig?.SetSoftFramingHint(false);

            if (_dsActor != null)
            {
                bool dsStillFollowing = _dsActor.BehaviorMode == CompanionBehaviorMode.FollowingPartner;
                if (!dsStillFollowing)
                {
                    if (_dsActor.Mover != null) { _dsActor.Mover.SetExternalBrainDrivingMotion(false); _dsActor.Mover.SetExternalNormalizedSpeed(0f); }
                    if (_dsActor.Locomotion != null) _dsActor.Locomotion.SetExternalLocomotionTelemetry(false, 0f, true, 0f);
                }
                if (_dsActor.Expression != null)
                {
                    _dsActor.Expression.ClearLookTarget();
                    _dsActor.Expression.SetHeadBias(0f, 0f, 0f);
                    _dsActor.Expression.SetBodyLeanBias(0f, 0f, 0f);
                }
                if (_dsActor.PerformanceDirector != null && !dsStillFollowing && _dsActor.BehaviorMode != CompanionBehaviorMode.VignetteDirected)
                {
                    _dsActor.PerformanceDirector.enabled = true;
                }
            }

            if (_clActor != null)
            {
                _clActor.PerformanceDirector?.SetReadingInteractionOverride(false, 0f, 0f);
                if (_clActor.Expression != null)
                {
                    _clActor.Expression.ClearLookTarget();
                    _clActor.Expression.SetHeadBias(14f, 0f, 0f);
                    _clActor.Expression.SetBodyLeanBias(0f, 0f, 0f);
                }
            }
        }

        private bool IsEnvironmentEligible()
        {
            if (_dsActor == null || _clActor == null || !_dsActor.gameObject.activeInHierarchy || !_clActor.gameObject.activeInHierarchy) return false;
            if (_dailyCoordinator != null && !_dailyCoordinator.IsDailyMode) return false;
            if (_possession != null && _possession.IsCompanionStrollActive) return false;
            if (_expedition != null && (_expedition.IsModDraftOpen || _expedition.IsSettlementOpen || _expedition.IsBurstCinematicPlaying)) return false;
            if (_expedition != null && _expedition.CombatHud != null && _expedition.CombatHud.IsCampDialogueActive) return false;

            bool clAtDesk = FlatDist(_clActor.transform.position, _clActor.HomePosition) <= 4.5f;
            bool clReading = !_clActor.HasUserStowedDeskBook
                && (_clActor.BehaviorMode == CompanionBehaviorMode.AutonomousCamp
                    || (_clActor.BehaviorMode == CompanionBehaviorMode.PlayerControlled && _clActor.IsHoldingReadingPose));
            float maxTriggerDist = (_hasPlayerMovedAwayFromOpening && !_isPlaying) ? 4.5f : 13.5f;
            bool dsOnCamp = _dsActor.transform.position.y > 5.0f && FlatDist(_dsActor.transform.position, _clActor.transform.position) <= maxTriggerDist;
            return clAtDesk && clReading && dsOnCamp;
        }

        private bool HasDisruptingPlayerInput()
        {
            bool inFreeObserve = IsFreeObserveActive();
            if (!inFreeObserve && _possession != null && _possession.PossessedActor != null && _possession.PossessedActor.Mover != null)
            {
                if (_possession.PossessedActor.Mover.HasActiveMovementIntent()) return true;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return false;
            if (!inFreeObserve && (kb.wKey.isPressed || kb.aKey.isPressed || kb.sKey.isPressed || kb.dKey.isPressed
                || kb.upArrowKey.isPressed || kb.downArrowKey.isPressed || kb.leftArrowKey.isPressed || kb.rightArrowKey.isPressed
                || kb.spaceKey.wasPressedThisFrame))
            {
                return true;
            }

            return kb.fKey.wasPressedThisFrame || kb.gKey.wasPressedThisFrame
                || kb.digit1Key.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame;
        }

        private void ResolveActors()
        {
            if (_registry == null) return;
            if (_dsActor == null) _dsActor = _registry.FindById(CharacterIds.DeepSeek);
            if (_clActor == null) _clActor = _registry.FindById(CharacterIds.Claude);
            if (_dsController == null && _dsActor != null) _dsController = _dsActor.GetComponent<CharacterController>();
        }

        private Vector3 ResolveBookWorldPos(Vector3 clFallbackPos)
        {
            GameObject book = _clActor != null && _clActor.PerformanceDirector != null ? _clActor.PerformanceDirector.AttachedBookProp : null;
            return book != null ? book.transform.position : (clFallbackPos + _clActor.transform.forward * 0.34f + Vector3.up * 1.08f);
        }

        private static void SetExpr(IslandCharacterActor actor, CharacterEmotion emo, Vector3 lookPos, float gazeWeight, float pitch, float roll, float yaw, bool tailFlare)
        {
            if (actor == null || actor.Expression == null) return;
            actor.Expression.SetEmotion(emo, 0.35f);
            actor.Expression.SetHeadBias(pitch, roll, yaw);
            actor.Expression.SetWhaleTailFlare(tailFlare);
            if (gazeWeight > 0.01f) actor.Expression.SetLookWorldPoint(lookPos, gazeWeight);
            else actor.Expression.ClearLookTarget();
        }

        private static void MoveSoftly(IslandCharacterActor actor, CharacterController cc, Vector3 target, float speed, float dt)
        {
            Vector3 d = target - actor.transform.position; d.y = 0f;
            if (d.magnitude < 0.03f) return;
            Vector3 step = d.normalized * Mathf.Min(d.magnitude, speed * dt);
            if (cc != null && cc.enabled) cc.Move(step + Vector3.down * (2f * dt));
            else actor.transform.position += step;
        }

        private static void FaceToward(Transform t, Vector3 target, float maxDegPerSec, float dt)
        {
            Vector3 d = target - t.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(d.normalized, Vector3.up), maxDegPerSec * dt);
        }

        private static float FlatDist(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    }
}
