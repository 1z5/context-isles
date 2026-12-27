using System;
using System.Collections.Generic;
using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    [Serializable]
    public sealed class CharacterVisualOverrideEntry
    {
        [SerializeField] private string _characterId = string.Empty;
        [SerializeField] private GameObject _modelPrefab;

        public string CharacterId => _characterId;
        public GameObject ModelPrefab => _modelPrefab;

        public CharacterVisualOverrideEntry(string characterId, GameObject modelPrefab)
        {
            _characterId = characterId;
            _modelPrefab = modelPrefab;
        }
    }

    /// <summary>
    /// Private local override asset type. Instances of this asset live strictly inside
    /// gitignored Assets/AssetsRestricted/ so public scenes and public CharacterBaseSO
    /// assets remain clean-clone safe with zero broken references.
    /// </summary>
    [CreateAssetMenu(menuName = "ContextIsles/Characters/Local Override Registry", fileName = "LocalCharacterOverrides")]
    public sealed class CharacterOverrideRegistrySO : ScriptableObject
    {
        [SerializeField] private List<CharacterVisualOverrideEntry> _entries = new List<CharacterVisualOverrideEntry>();
        [SerializeField] private RuntimeAnimatorController _defaultLocomotionController;

        public RuntimeAnimatorController DefaultLocomotionController => _defaultLocomotionController;

        public GameObject FindModelPrefab(string characterId)
        {
            if (string.IsNullOrEmpty(characterId) || _entries == null)
            {
                return null;
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                CharacterVisualOverrideEntry entry = _entries[i];
                if (entry != null
                    && string.Equals(entry.CharacterId, characterId, StringComparison.Ordinal)
                    && entry.ModelPrefab != null)
                {
                    return entry.ModelPrefab;
                }
            }

            return null;
        }

#if UNITY_EDITOR
        public void SetOverrideForEditor(string characterId, GameObject modelPrefab)
        {
            if (_entries == null)
            {
                _entries = new List<CharacterVisualOverrideEntry>();
            }

            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i] != null && string.Equals(_entries[i].CharacterId, characterId, StringComparison.Ordinal))
                {
                    _entries[i] = new CharacterVisualOverrideEntry(characterId, modelPrefab);
                    return;
                }
            }

            _entries.Add(new CharacterVisualOverrideEntry(characterId, modelPrefab));
        }

        public void SetDefaultLocomotionControllerForEditor(RuntimeAnimatorController controller)
        {
            _defaultLocomotionController = controller;
        }
#endif
    }
}
