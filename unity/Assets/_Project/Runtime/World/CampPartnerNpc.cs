using System;
using ContextIsles.Domain.Combat;
using ContextIsles.Runtime.Characters;
using UnityEngine;

namespace ContextIsles.Runtime.World
{
    /// <summary>
    /// Keeps whichever AI-girl is NOT currently controlled idling beside the Campfire Terminal
    /// during CampCasual mode (docs/03 §一), and hides cleanly when she joins the active Compute Tide party.
    /// </summary>
    public sealed class CampPartnerNpc : MonoBehaviour
    {
        [SerializeField] private PartyCharacterSwitcher _partySwitcher;
        [SerializeField] private CharacterAvatarSpawner _npcSpawner;
        [SerializeField] private CharacterBaseSO _deepSeekSo;
        [SerializeField] private CharacterBaseSO _claudeSo;
        [SerializeField] private Transform _lookAtPlayer;

        private bool _isCampVisible = true;
        private string _currentPartnerId = CharacterIds.Claude;

        public string CurrentPartnerId => _currentPartnerId;
        public bool IsCampVisible => _isCampVisible;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            PartyCharacterSwitcher switcher,
            CharacterAvatarSpawner npcSpawner,
            CharacterBaseSO deepSeekSo,
            CharacterBaseSO claudeSo,
            Transform lookAtPlayer)
        {
            _partySwitcher = switcher;
            _npcSpawner = npcSpawner;
            _deepSeekSo = deepSeekSo;
            _claudeSo = claudeSo;
            _lookAtPlayer = lookAtPlayer;
        }
#endif

        private void OnEnable()
        {
            if (_partySwitcher != null) _partySwitcher.CharacterSwitched += HandlePlayerSwitched;
        }

        private void Start() => RefreshPartnerVisual();

        private void OnDisable()
        {
            if (_partySwitcher != null) _partySwitcher.CharacterSwitched -= HandlePlayerSwitched;
        }

        public void SetCampModeVisible(bool visible)
        {
            _isCampVisible = visible;
            if (_npcSpawner != null) _npcSpawner.gameObject.SetActive(visible);
            if (visible) RefreshPartnerVisual();
        }

        private void HandlePlayerSwitched(int _, CharacterBaseSO activeCharacter)
        {
            if (_isCampVisible) RefreshPartnerVisual();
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
        }

        private void Update()
        {
            if (!_isCampVisible || _lookAtPlayer == null) return;
            Vector3 toPlayer = _lookAtPlayer.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.25f && toPlayer.sqrMagnitude < 144f)
            {
                Quaternion target = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, target, 1f - Mathf.Exp(-5f * Time.deltaTime));
            }
        }
    }
}
