using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Characters;
using ContextIsles.Runtime.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// Keeps whichever AI-girl is NOT currently controlled idling beside the Observatory observation desk
    /// during CampCasual mode (docs/03 §一), drives her Camp performance & smooth turn toward the player,
    /// and hides cleanly when she joins the active Compute Tide party.
    /// </summary>
    public sealed class CampPartnerNpc : MonoBehaviour
    {
        private const float TurnTowardDistance = 5.5f;
        private const float ReturnToDeskDistance = 6.4f;

        [SerializeField] private PartyCharacterSwitcher _partySwitcher;
        [SerializeField] private CharacterAvatarSpawner _npcSpawner;
        [SerializeField] private CharacterBaseSO _deepSeekSo;
        [SerializeField] private CharacterBaseSO _claudeSo;
        [SerializeField] private Transform _lookAtPlayer;
        [SerializeField] private CombatEventBus _eventBus;

        private CharacterExpressionController _expression;
        private CampPartnerPerformanceDirector _performanceDirector;
        private Quaternion _restingRotation;
        private bool _isCampVisible = true;
        private bool _facingPlayer;
        private string _currentPartnerId = CharacterIds.Claude;

        public string CurrentPartnerId => _currentPartnerId;
        public bool IsCampVisible => _isCampVisible;
        public CharacterAvatarSpawner AvatarSpawner => _npcSpawner;
        public CharacterExpressionController ExpressionController => _expression;
        public CampPartnerPerformanceDirector PerformanceDirector => _performanceDirector;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            PartyCharacterSwitcher switcher,
            CharacterAvatarSpawner npcSpawner,
            CharacterBaseSO deepSeekSo,
            CharacterBaseSO claudeSo,
            Transform lookAtPlayer,
            CombatEventBus eventBus = null)
        {
            _partySwitcher = switcher;
            _npcSpawner = npcSpawner;
            _deepSeekSo = deepSeekSo;
            _claudeSo = claudeSo;
            _lookAtPlayer = lookAtPlayer;
            if (eventBus != null) _eventBus = eventBus;
        }
#endif

        private void Awake()
        {
            _restingRotation = transform.rotation;
            _expression = GetComponent<CharacterExpressionController>();
            _performanceDirector = GetComponent<CampPartnerPerformanceDirector>();
        }

        private void OnEnable()
        {
            if (_expression == null) _expression = GetComponent<CharacterExpressionController>();
            if (_partySwitcher != null) _partySwitcher.CharacterSwitched += HandlePlayerSwitched;
            if (_eventBus == null) _eventBus = FindAnyObjectByType<CombatEventBus>();
            if (_eventBus != null)
            {
                _eventBus.DialogueLineRequested += HandleDialogueLineRequested;
                if (_expression != null) _expression.BindEventBus(_eventBus);
            }
        }

        private void Start() => RefreshPartnerVisual();

        private void OnDisable()
        {
            if (_partySwitcher != null) _partySwitcher.CharacterSwitched -= HandlePlayerSwitched;
            if (_eventBus != null) _eventBus.DialogueLineRequested -= HandleDialogueLineRequested;
        }

        public void SetCampModeVisible(bool visible)
        {
            _isCampVisible = visible;
            if (_npcSpawner != null) _npcSpawner.gameObject.SetActive(visible);
            if (_performanceDirector != null) _performanceDirector.enabled = visible;
            if (_expression != null) _expression.enabled = visible;
            if (visible) RefreshPartnerVisual();
        }

        private void HandlePlayerSwitched(int _, CharacterBaseSO activeCharacter)
        {
            if (_isCampVisible) RefreshPartnerVisual();
        }

        private void HandleDialogueLineRequested(DialogueLine line)
        {
            if (!_isCampVisible || line == null) return;
            if (!string.Equals(line.SpeakerId, _currentPartnerId, StringComparison.OrdinalIgnoreCase)) return;

            if (_performanceDirector == null) _performanceDirector = GetComponent<CampPartnerPerformanceDirector>();
            if (_expression == null) _expression = GetComponent<CharacterExpressionController>();
            if (_expression != null && _eventBus != null) _expression.BindEventBus(_eventBus);

            float duration = Mathf.Max(1.6f, line.DisplaySeconds);
            // Expression lip-flap & emotion are driven directly by CharacterExpressionController.BindEventBus (no double trigger).
            if (_performanceDirector != null) _performanceDirector.NotifyDialogueStarted(duration, driveExpression: false);
        }

        private void RefreshPartnerVisual()
        {
            if (!_isCampVisible || _npcSpawner == null) return;
            string activeId = _partySwitcher != null && _partySwitcher.CurrentCharacter != null
                ? _partySwitcher.CurrentCharacter.CharacterId
                : CharacterIds.DeepSeek;

            bool activeIsDeepSeek = string.Equals(activeId, CharacterIds.DeepSeek, StringComparison.Ordinal);
            CharacterBaseSO partnerSo = activeIsDeepSeek ? _claudeSo : _deepSeekSo;
            _currentPartnerId = activeIsDeepSeek ? CharacterIds.Claude : CharacterIds.DeepSeek;

            if (partnerSo != null && (_npcSpawner.CharacterData != partnerSo || _npcSpawner.SpawnedInstance == null))
            {
                _npcSpawner.SetCharacterAndRespawn(partnerSo);
            }

            if (_expression == null) _expression = GetComponent<CharacterExpressionController>();
            if (_expression != null && _eventBus != null) _expression.BindEventBus(_eventBus);
            if (_performanceDirector == null) _performanceDirector = GetComponent<CampPartnerPerformanceDirector>();
            if (_performanceDirector != null)
            {
                _performanceDirector.Configure(_expression, _lookAtPlayer);
                _performanceDirector.RefreshForPartner(_npcSpawner.SpawnedInstance, _currentPartnerId);
            }
        }

        private void Update()
        {
            if (!_isCampVisible || _lookAtPlayer == null) return;
            Vector3 toPlayer = _lookAtPlayer.position - transform.position;
            toPlayer.y = 0f;
            float sqrDist = toPlayer.sqrMagnitude;
            bool chattingOrGreeting = _performanceDirector != null
                && (_performanceDirector.CurrentState == CampPerformanceState.Chatting
                    || _performanceDirector.CurrentState == CampPerformanceState.Greeting);

            if (chattingOrGreeting || sqrDist <= TurnTowardDistance * TurnTowardDistance)
            {
                _facingPlayer = true;
            }
            else if (sqrDist >= ReturnToDeskDistance * ReturnToDeskDistance)
            {
                _facingPlayer = false;
            }

            Quaternion targetRot = (_facingPlayer && sqrDist > 0.16f)
                ? Quaternion.LookRotation(toPlayer.normalized, Vector3.up)
                : _restingRotation;
            float turnSpeed = _facingPlayer ? 3.8f : 2.2f;
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 1f - Mathf.Exp(-turnSpeed * Time.deltaTime));
        }
    }
}
