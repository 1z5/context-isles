using UnityEngine;

namespace ContextIsles.Runtime.Characters
{
    /// <summary>
    /// Public character definition asset. MUST only reference logical IDs and redistributable
    /// placeholder prefabs under Assets/AssetsFree/, never Assets/AssetsRestricted/.
    /// </summary>
    [CreateAssetMenu(menuName = "ContextIsles/Characters/Character Base", fileName = "CharacterBase")]
    public sealed class CharacterBaseSO : ScriptableObject
    {
        [SerializeField] private string _characterId = string.Empty;
        [SerializeField] private string _displayName = string.Empty;
        [SerializeField] private float _targetHeightMeters = 1.60f;
        [SerializeField] private Color _placeholderColor = new Color(0.25f, 0.55f, 0.95f, 1f);
        [SerializeField] private GameObject _placeholderPrefab;

        public string CharacterId => _characterId;
        public string DisplayName => _displayName;
        public float TargetHeightMeters => _targetHeightMeters;
        public Color PlaceholderColor => _placeholderColor;
        public GameObject PlaceholderPrefab => _placeholderPrefab;

#if UNITY_EDITOR
        public void ConfigureForEditor(
            string characterId,
            string displayName,
            float targetHeightMeters,
            Color placeholderColor,
            GameObject placeholderPrefab = null)
        {
            _characterId = characterId;
            _displayName = displayName;
            _targetHeightMeters = targetHeightMeters;
            _placeholderColor = placeholderColor;
            _placeholderPrefab = placeholderPrefab;
        }
#endif
    }
}
