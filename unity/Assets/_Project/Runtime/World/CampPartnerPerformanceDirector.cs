using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Audio;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using ContextIsles.Runtime.Core;
using UnityEngine;

namespace ContextIsles.Runtime.World
{
    public enum CampPerformanceState { Reading = 0, Noticed = 1, Greeting = 2, Chatting = 3 }

    /// <summary>
    /// Camp-only LateUpdate additive pose & prop choreographer for the idle Camp partner NPC (M3.10c).
    /// Runs at 10500 (after Mixamo Idle, before Vrm10Instance at 11000) and re-syncs Claude's handheld book
    /// on CharacterExpressionController.PostGazeApplied (11500) so UpperChest yaw never causes wrist slide.
    /// </summary>
    [DefaultExecutionOrder(10500)]
    public sealed class CampPartnerPerformanceDirector : MonoBehaviour
    {
        private const float ClaudeNoticeDistance = 5.5f, ClaudeResumeReadingDistance = 6.5f;
        private const float DeepSeekGreetDistance = 5.8f, DeepSeekResetGreetDistance = 6.8f, DeepSeekWaveDuration = 1.5f;

        [SerializeField] private CharacterExpressionController _expression;
        [SerializeField] private Transform _playerTransform;
        [SerializeField] private StylizedVisualLibrarySO _visualLibrary;

        private GameObject _avatarRoot;
        private string _partnerId = CharacterIds.Claude;
        private CharacterExpressionController _subscribedExpression;
        private Transform _leftUpperArm, _leftLowerArm, _leftHand;
        private Transform _rightUpperArm, _rightLowerArm, _rightHand;
        private GameObject _attachedBookProp;
        private Material _proceduralCoverMat, _proceduralPageMat;
        private float _noticedTimer, _waveTimer, _chatRemaining;
        private bool _hasGreetedCurrentApproach;
        private bool _holdPossessedReadingPose;
        private bool _closingBookForMove;
        private float _bookCloseProgress;
        private bool _restAwayFromDesk;
        private bool _isPlayerControlled;
        private bool _readingInteractionOverride;
        private float _interactionBookYawOffset;
        private float _interactionBookShiftRight;
        private IslandAudioDirector _audioDirector;

        public CampPerformanceState CurrentState { get; private set; } = CampPerformanceState.Reading;
        public float LookUpProgress { get; private set; }
        public float BookLowerProgress { get; private set; }
        public bool IsSharingBook => _readingInteractionOverride;
        public bool HasBookProp => _attachedBookProp != null && _attachedBookProp.activeSelf;
        public GameObject AttachedBookProp => _attachedBookProp;
        public bool IsWaveActive { get; private set; }
        public bool IsHoldingPossessedReadingPose => _holdPossessedReadingPose;
        public bool IsClosingBook => _closingBookForMove;

        public void SetObserverTransform(Transform observer) => _playerTransform = observer;
        public void SetRestAwayFromDesk(bool away) => _restAwayFromDesk = away;
        public void SetPlayerControlled(bool controlled) => _isPlayerControlled = controlled;
        public void SetAudioDirector(IslandAudioDirector audioDirector) => _audioDirector = audioDirector;

        public void SetReadingInteractionOverride(bool active, float bookYawOffsetDeg = 0f, float bookShiftRightMeters = 0f)
        {
            _readingInteractionOverride = active;
            _interactionBookYawOffset = active ? bookYawOffsetDeg : 0f;
            _interactionBookShiftRight = active ? bookShiftRightMeters : 0f;
            if (active && IsClaudePartner)
            {
                if (_attachedBookProp == null && _avatarRoot != null) SpawnHandheldBook();
                if (_attachedBookProp != null) _attachedBookProp.SetActive(true);
            }
        }

        public void EnterPossessedReadingHold()
        {
            if (!IsClaudePartner) return;
            _closingBookForMove = false;
            _bookCloseProgress = 0f;
            _holdPossessedReadingPose = true;
            CurrentState = CampPerformanceState.Reading;
            if (_attachedBookProp == null) SpawnHandheldBook();
            if (_attachedBookProp != null) _attachedBookProp.SetActive(true);
            if (_expression != null)
            {
                _expression.SetBaseMood(CharacterEmotion.Focused);
                _expression.ClearLookTarget();
                _expression.SetHeadBias(14f, 0f, 0f);
            }
        }

        public void BeginNaturalBookClose()
        {
            if (!IsClaudePartner) return;
            _holdPossessedReadingPose = false;
            if (_attachedBookProp == null || !_attachedBookProp.activeSelf)
            {
                _closingBookForMove = false;
                _bookCloseProgress = 1f;
                return;
            }

            _closingBookForMove = true;
            _bookCloseProgress = 0f;
            _audioDirector?.PlayBookClose();
            if (_expression != null) _expression.SetHeadBias(0f, 0f, 0f);
        }

        public void StowBookImmediately()
        {
            _holdPossessedReadingPose = false;
            _closingBookForMove = false;
            _bookCloseProgress = 1f;
            if (_attachedBookProp != null) _attachedBookProp.SetActive(false);
            if (_expression != null) _expression.SetHeadBias(0f, 0f, 0f);
        }

        public void ClearDialogueState()
        {
            _chatRemaining = 0f;
            if (CurrentState == CampPerformanceState.Chatting)
            {
                CurrentState = (IsClaudePartner && !_restAwayFromDesk)
                    ? CampPerformanceState.Reading
                    : CampPerformanceState.Noticed;
            }
        }

        public void ResetToCampReadingIfClaude()
        {
            if (!IsClaudePartner) return;
            _holdPossessedReadingPose = false;
            _closingBookForMove = false;
            _bookCloseProgress = 0f;
            _restAwayFromDesk = false;
            _noticedTimer = 0f;
            _chatRemaining = 0f;
            CurrentState = CampPerformanceState.Reading;
            LookUpProgress = 0f;
            BookLowerProgress = 0f;
            if (_attachedBookProp == null) SpawnHandheldBook();
            else _attachedBookProp.SetActive(true);
            if (_expression != null)
            {
                _expression.SetWhaleTailFlare(false);
                _expression.SetBaseMood(CharacterEmotion.Focused);
                _expression.ClearLookTarget();
                _expression.SetHeadBias(14f, 0f, 0f);
            }
        }

        public void Configure(CharacterExpressionController expression, Transform playerTransform, StylizedVisualLibrarySO visualLibrary = null, IslandAudioDirector audioDirector = null)
        {
            _expression = expression;
            _playerTransform = playerTransform;
            if (visualLibrary != null) _visualLibrary = visualLibrary;
            if (audioDirector != null) _audioDirector = audioDirector;
            SyncPostGazeSubscription();
        }

        public void RefreshForPartner(GameObject avatarRoot, string partnerId)
        {
            DestroyBookProp();
            _avatarRoot = avatarRoot;
            _partnerId = string.IsNullOrEmpty(partnerId) ? CharacterIds.Claude : partnerId;
            _leftUpperArm = _leftLowerArm = _leftHand = _rightUpperArm = _rightLowerArm = _rightHand = null;
            _noticedTimer = _waveTimer = _chatRemaining = 0f;
            _hasGreetedCurrentApproach = false;
            IsWaveActive = false;

            if (_expression == null) _expression = GetComponent<CharacterExpressionController>();
            SyncPostGazeSubscription();
            Animator anim = _avatarRoot != null ? _avatarRoot.GetComponentInChildren<Animator>(true) : null;
            if (anim != null && anim.isHuman)
            {
                _leftUpperArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); _leftLowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); _leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
                _rightUpperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); _rightLowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm); _rightHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            }

            if (IsClaudePartner)
            {
                CurrentState = CampPerformanceState.Reading; LookUpProgress = 0f; BookLowerProgress = 0f;
                SpawnHandheldBook();
                if (_expression != null) { _expression.SetWhaleTailFlare(false); _expression.SetBaseMood(CharacterEmotion.Focused); }
            }
            else
            {
                CurrentState = CampPerformanceState.Noticed; LookUpProgress = 1f; BookLowerProgress = 1f;
                if (_expression != null) { _expression.SetWhaleTailFlare(true); _expression.SetBaseMood(CharacterEmotion.Happy); }
            }
        }

        public void NotifyDialogueStarted(float durationSeconds = 3.6f) => NotifyDialogueStarted(durationSeconds, driveExpression: true);

        public void NotifyDialogueStarted(float durationSeconds, bool driveExpression)
        {
            _chatRemaining = Mathf.Max(_chatRemaining, Mathf.Max(0.5f, durationSeconds));
            CurrentState = CampPerformanceState.Chatting;
            if (driveExpression && _expression != null)
            {
                _expression.SetEmotion(CharacterEmotion.Happy, _chatRemaining);
                _expression.TriggerSpeechPulse(_chatRemaining);
            }
        }

        private bool IsClaudePartner => string.Equals(_partnerId, CharacterIds.Claude, StringComparison.Ordinal);
        private void OnEnable() => SyncPostGazeSubscription();
        private void OnDisable() { IsWaveActive = false; UnsubscribePostGaze(); }
        private void OnDestroy() { UnsubscribePostGaze(); DestroyBookProp(); }
        private void UnsubscribePostGaze() { if (_subscribedExpression != null) { _subscribedExpression.PostGazeApplied -= HandlePostGazeApplied; _subscribedExpression = null; } }
        private void HandlePostGazeApplied() { if (isActiveAndEnabled && IsClaudePartner && _avatarRoot != null && _avatarRoot.activeInHierarchy) SyncClaudeBookTransform(); }

        private void SyncPostGazeSubscription()
        {
            if (!isActiveAndEnabled || _expression == null) { UnsubscribePostGaze(); return; }
            if (ReferenceEquals(_subscribedExpression, _expression)) return;
            UnsubscribePostGaze();
            _subscribedExpression = _expression;
            _subscribedExpression.PostGazeApplied += HandlePostGazeApplied;
        }

        private void LateUpdate()
        {
            if (_avatarRoot == null || !_avatarRoot.activeInHierarchy) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) dt = 1f / 60f;
            if (_chatRemaining > 0f) _chatRemaining = Mathf.Max(0f, _chatRemaining - dt);

            if (_closingBookForMove)
            {
                _bookCloseProgress = Mathf.Clamp01(_bookCloseProgress + dt / 0.28f);
                float remain = 1f - _bookCloseProgress;
                ApplyClaudeBookCradlePose(weightScale: remain);
                if (_bookCloseProgress >= 1f)
                {
                    _closingBookForMove = false;
                    if (_attachedBookProp != null) _attachedBookProp.SetActive(false);
                    if (_expression != null)
                    {
                        _expression.SetBaseMood(CharacterEmotion.Relaxed);
                        _expression.SetHeadBias(0f, 0f, 0f);
                    }
                }
                return;
            }

            if (_holdPossessedReadingPose && IsClaudePartner)
            {
                LookUpProgress = Mathf.MoveTowards(LookUpProgress, 0f, dt * 3f);
                BookLowerProgress = Mathf.MoveTowards(BookLowerProgress, 0f, dt * 3f);
                if (_expression != null && !_readingInteractionOverride)
                {
                    _expression.SetBaseMood(CharacterEmotion.Focused);
                    _expression.ClearLookTarget();
                    _expression.SetHeadBias(Mathf.Lerp(14f, 0f, LookUpProgress), 0f, 0f);
                }
                ApplyClaudeBookCradlePose(1f);
                return;
            }

            if (_readingInteractionOverride && IsClaudePartner)
            {
                CurrentState = CampPerformanceState.Reading;
                LookUpProgress = 0f;
                BookLowerProgress = 0f;
                if (_attachedBookProp == null) SpawnHandheldBook();
                if (_attachedBookProp != null && !_attachedBookProp.activeSelf) _attachedBookProp.SetActive(true);
                ApplyClaudeBookCradlePose(1f);
                return;
            }

            if (_isPlayerControlled)
            {
                return;
            }

            float dist = _playerTransform != null
                ? Vector2.Distance(new Vector2(transform.position.x, transform.position.z), new Vector2(_playerTransform.position.x, _playerTransform.position.z))
                : 99f;
            if (IsClaudePartner) UpdateClaudePerformance(dt, dist);
            else UpdateDeepSeekPerformance(dt, dist);
        }

        private void UpdateClaudePerformance(float dt, float dist)
        {
            IsWaveActive = false;
            if (_restAwayFromDesk)
            {
                if (_attachedBookProp != null && _attachedBookProp.activeSelf) _attachedBookProp.SetActive(false);
                CurrentState = _chatRemaining > 0f ? CampPerformanceState.Chatting : CampPerformanceState.Noticed;
                if (_expression != null)
                {
                    _expression.SetBaseMood(CurrentState == CampPerformanceState.Chatting ? CharacterEmotion.Happy : CharacterEmotion.Relaxed);
                    if (_playerTransform != null && (dist <= ClaudeNoticeDistance || CurrentState == CampPerformanceState.Chatting))
                    {
                        _expression.SetLookWorldPoint(_playerTransform.position + Vector3.up * 1.46f, 0.9f);
                        _expression.SetHeadBias(CurrentState == CampPerformanceState.Chatting ? Mathf.Sin(Time.time * 4.2f) * 3f : 0f, 3f, 0f);
                    }
                    else
                    {
                        _expression.ClearLookTarget();
                        _expression.SetHeadBias(0f, 0f, 0f);
                    }
                }
                return;
            }

            if (_attachedBookProp == null) SpawnHandheldBook();
            if (_attachedBookProp != null && !_attachedBookProp.activeSelf) _attachedBookProp.SetActive(true);
            if (_chatRemaining > 0f) CurrentState = CampPerformanceState.Chatting;
            else if (CurrentState == CampPerformanceState.Reading) { if (dist <= ClaudeNoticeDistance) { CurrentState = CampPerformanceState.Noticed; _noticedTimer = 0f; } }
            else if (dist > ClaudeResumeReadingDistance) { CurrentState = CampPerformanceState.Reading; _noticedTimer = 0f; }
            else CurrentState = CampPerformanceState.Noticed;

            if (CurrentState == CampPerformanceState.Reading)
            {
                LookUpProgress = Mathf.MoveTowards(LookUpProgress, 0f, dt * 2.4f);
                BookLowerProgress = Mathf.MoveTowards(BookLowerProgress, 0f, dt * 2.4f);
            }
            else
            {
                // Staggered 2-beat choreography: Beat 1 (0.00-0.35s) lifts head/gaze FIRST; Beat 2 (0.45-1.00s) lowers book.
                _noticedTimer += dt;
                LookUpProgress = Mathf.Max(LookUpProgress, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_noticedTimer / 0.35f)));
                BookLowerProgress = Mathf.Max(BookLowerProgress, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((_noticedTimer - 0.45f) / 0.55f)));
            }

            if (_expression != null)
            {
                if (CurrentState == CampPerformanceState.Reading)
                {
                    _expression.SetBaseMood(CharacterEmotion.Focused); _expression.ClearLookTarget();
                    _expression.SetHeadBias(Mathf.Lerp(14f, 0f, LookUpProgress), 0f, 0f);
                }
                else
                {
                    float nod = CurrentState == CampPerformanceState.Chatting ? Mathf.Sin(Time.time * 4.2f) * 3.5f : 0f;
                    _expression.SetBaseMood(CurrentState == CampPerformanceState.Chatting ? CharacterEmotion.Happy : (BookLowerProgress > 0.65f ? CharacterEmotion.Relaxed : CharacterEmotion.Focused));
                    if (_playerTransform != null) _expression.SetLookWorldPoint(_playerTransform.position + Vector3.up * 1.46f, LookUpProgress);
                    _expression.SetHeadBias(Mathf.Lerp(14f, nod, LookUpProgress), 5f * LookUpProgress, 0f);
                }
            }

            ApplyClaudeBookCradlePose();
        }

        private void ApplyClaudeBookCradlePose(float weightScale = 1f)
        {
            Transform root = _avatarRoot.transform;
            float lower = BookLowerProgress;
            Quaternion sharing = Quaternion.Euler(0f, _interactionBookYawOffset * 0.62f, 0f);
            float armWeight = Mathf.Lerp(0.97f, 0.95f, lower) * Mathf.Clamp01(weightScale);

            // Symmetric forearm cradle: relaxed elbows near ribs, wrists spaced (~18cm) so palms seat
            // directly under the open cover boards while white lacy sleeve cuffs stay clear of corners.
            AimLimbWorld(_leftUpperArm, _leftLowerArm, root.TransformDirection(sharing * Vector3.Lerp(new Vector3(-0.17f, -0.83f, 0.53f), new Vector3(-0.18f, -0.92f, 0.35f), lower)), armWeight);
            AimLimbWorld(_leftLowerArm, _leftHand, root.TransformDirection(sharing * Vector3.Lerp(new Vector3(0.38f, 0.24f, 0.89f), new Vector3(0.36f, 0.02f, 0.93f), lower)), armWeight);
            AimLimbWorld(_rightUpperArm, _rightLowerArm, root.TransformDirection(sharing * Vector3.Lerp(new Vector3(0.17f, -0.83f, 0.53f), new Vector3(0.18f, -0.92f, 0.35f), lower)), armWeight);
            AimLimbWorld(_rightLowerArm, _rightHand, root.TransformDirection(sharing * Vector3.Lerp(new Vector3(-0.38f, 0.24f, 0.89f), new Vector3(-0.36f, 0.02f, 0.93f), lower)), armWeight);

            SyncClaudeBookTransform();
        }

        private void SyncClaudeBookTransform()
        {
            if (_attachedBookProp == null || _avatarRoot == null) return;
            Transform root = _avatarRoot.transform;
            float lower = BookLowerProgress, pitch = Mathf.Lerp(-28f, -38f, lower);
            if (_leftHand != null && _rightHand != null)
            {
                Vector3 leftPalm = ComputePalmAnchor(_leftLowerArm, _leftHand, root.forward);
                Vector3 rightPalm = ComputePalmAnchor(_rightLowerArm, _rightHand, root.forward);
                Vector3 palmMid = (leftPalm + rightPalm) * 0.5f, handAxis = rightPalm - leftPalm;
                Vector3 bookRight = handAxis.sqrMagnitude > 0.0004f ? handAxis.normalized : root.right;
                bookRight.y = Mathf.Clamp(bookRight.y, -0.15f, 0.15f); bookRight.Normalize();
                Vector3 bookForward = Vector3.Cross(bookRight, root.up);
                bookForward = bookForward.sqrMagnitude < 0.0004f ? root.forward : bookForward.normalized;
                if (Vector3.Dot(bookForward, root.forward) < 0f) { bookForward = -bookForward; bookRight = -bookRight; }
                Vector3 bookUp = Vector3.Cross(bookForward, bookRight).normalized;
                _attachedBookProp.transform.position = palmMid
                    + bookUp * Mathf.Lerp(0.014f, 0.030f, lower)
                    + bookForward * Mathf.Lerp(0.072f, 0.080f, lower)
                    + bookRight * (_interactionBookShiftRight * 0.20f);
                _attachedBookProp.transform.rotation = Quaternion.AngleAxis(_interactionBookYawOffset * 0.28f, bookUp)
                    * Quaternion.LookRotation(bookForward, bookUp) * Quaternion.Euler(pitch, 0f, 0f);
                return;
            }
            _attachedBookProp.transform.position = root.position + root.up * Mathf.Lerp(1.06f, 0.95f, lower) + root.forward * 0.30f + root.right * _interactionBookShiftRight;
            _attachedBookProp.transform.rotation = Quaternion.AngleAxis(_interactionBookYawOffset, root.up)
                * Quaternion.LookRotation(root.forward, root.up) * Quaternion.Euler(pitch, 0f, 0f);
        }

        private static Vector3 ComputePalmAnchor(Transform lowerArm, Transform hand, Vector3 fallbackForward)
        {
            if (lowerArm == null) return hand.position + fallbackForward * 0.045f;
            Vector3 forearm = hand.position - lowerArm.position;
            float len = forearm.magnitude;
            return len < 0.01f ? hand.position + fallbackForward * 0.045f : hand.position + (forearm / len) * Mathf.Clamp(len * 0.22f, 0.038f, 0.055f);
        }

        private void UpdateDeepSeekPerformance(float dt, float dist)
        {
            LookUpProgress = 1f; BookLowerProgress = 1f;
            if (dist > DeepSeekResetGreetDistance) _hasGreetedCurrentApproach = false;
            if (_chatRemaining > 0f) { CurrentState = CampPerformanceState.Chatting; IsWaveActive = false; }
            else if (!_hasGreetedCurrentApproach && dist <= DeepSeekGreetDistance)
            {
                _hasGreetedCurrentApproach = true; _waveTimer = DeepSeekWaveDuration; CurrentState = CampPerformanceState.Greeting;
                if (_expression != null) _expression.SetEmotion(CharacterEmotion.Happy, DeepSeekWaveDuration + 0.4f);
            }
            else CurrentState = _waveTimer > 0f ? CampPerformanceState.Greeting : CampPerformanceState.Noticed;

            if (_waveTimer > 0f)
            {
                _waveTimer = Mathf.Max(0f, _waveTimer - dt);
                float elapsed = DeepSeekWaveDuration - _waveTimer;
                float waveWeight = Mathf.Min(Mathf.Clamp01(elapsed / 0.22f), Mathf.Clamp01(_waveTimer / 0.28f));
                IsWaveActive = waveWeight > 0.02f;
                Transform root = _avatarRoot.transform;
                float sway = Mathf.Sin(elapsed * 8.5f) * 0.28f;
                AimLimbWorld(_rightUpperArm, _rightLowerArm, root.TransformDirection(new Vector3(0.76f, 0.50f, 0.40f)), waveWeight * 0.92f);
                AimLimbWorld(_rightLowerArm, _rightHand, root.TransformDirection(new Vector3(0.32f + sway, 0.90f, 0.24f)), waveWeight * 0.95f);
            }
            else IsWaveActive = false;

            if (_expression == null) return;
            _expression.SetWhaleTailFlare(true);
            bool close = dist <= DeepSeekGreetDistance || CurrentState == CampPerformanceState.Chatting;
            _expression.SetBaseMood(close ? CharacterEmotion.Happy : CharacterEmotion.Relaxed);
            if (close && _playerTransform != null) { _expression.SetLookWorldPoint(_playerTransform.position + Vector3.up * 1.46f, 1f); _expression.SetHeadBias(0f, 9f, 0f); }
            else { _expression.ClearLookTarget(); _expression.SetHeadBias(0f, 3f, 0f); }
        }

        private void SpawnHandheldBook()
        {
            StylizedVisualLibrarySO lib = _visualLibrary != null ? _visualLibrary : StylizedVisualLibrarySO.Active;
            GameObject prefab = lib != null ? lib.ObservatoryHandheldBookPrefab : null;
            if (prefab != null)
            {
                _attachedBookProp = Instantiate(prefab, _avatarRoot.transform, false);
                _attachedBookProp.name = "Claude_HandheldBook";
                Collider[] cols = _attachedBookProp.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) CombatVfxPrimitives.DestroyCollider(cols[i].gameObject);
                return;
            }
            _attachedBookProp = new GameObject("Claude_HandheldBook"); _attachedBookProp.transform.SetParent(_avatarRoot.transform, false);
            _proceduralCoverMat = CombatVfxPrimitives.CreateUrpColorMaterial(new Color(0.38f, 0.22f, 0.14f, 1f));
            _proceduralPageMat = CombatVfxPrimitives.CreateUrpColorMaterial(new Color(0.96f, 0.93f, 0.84f, 1f));
            AddBookPart("CoverL", new Vector3(-0.062f, 0.004f, 0f), new Vector3(0.125f, 0.010f, 0.175f), Quaternion.Euler(0f, 0f, -12f), _proceduralCoverMat);
            AddBookPart("CoverR", new Vector3(0.062f, 0.004f, 0f), new Vector3(0.125f, 0.010f, 0.175f), Quaternion.Euler(0f, 0f, 12f), _proceduralCoverMat);
            AddBookPart("PagesL", new Vector3(-0.058f, 0.013f, 0f), new Vector3(0.114f, 0.012f, 0.162f), Quaternion.Euler(0f, 0f, -12f), _proceduralPageMat);
            AddBookPart("PagesR", new Vector3(0.058f, 0.013f, 0f), new Vector3(0.114f, 0.012f, 0.162f), Quaternion.Euler(0f, 0f, 12f), _proceduralPageMat);
        }

        private void AddBookPart(string partName, Vector3 localPos, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = partName; CombatVfxPrimitives.DestroyCollider(g);
            g.transform.SetParent(_attachedBookProp.transform, false);
            g.transform.SetLocalPositionAndRotation(localPos, rot);
            g.transform.localScale = scale; g.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private void DestroyBookProp()
        {
            if (_attachedBookProp != null) { if (Application.isPlaying) Destroy(_attachedBookProp); else DestroyImmediate(_attachedBookProp); _attachedBookProp = null; }
            if (_proceduralCoverMat != null) { Destroy(_proceduralCoverMat); _proceduralCoverMat = null; }
            if (_proceduralPageMat != null) { Destroy(_proceduralPageMat); _proceduralPageMat = null; }
        }

        private static void AimLimbWorld(Transform bone, Transform childBone, Vector3 desiredWorldDir, float weight)
        {
            if (bone == null || childBone == null || weight <= 0.001f) return;
            Vector3 cur = childBone.position - bone.position;
            if (cur.sqrMagnitude < 1e-6f || desiredWorldDir.sqrMagnitude < 1e-6f) return;
            bone.rotation = Quaternion.Slerp(bone.rotation, Quaternion.FromToRotation(cur.normalized, desiredWorldDir.normalized) * bone.rotation, Mathf.Clamp01(weight));
        }
    }
}
