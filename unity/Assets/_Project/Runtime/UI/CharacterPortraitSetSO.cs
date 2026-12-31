using System;
using System.Collections.Generic;
using ContextIsles.Domain.Dialogue;
using UnityEngine;

namespace ContextIsles.Runtime.UI
{
    [Serializable]
    public sealed class EmotionPortraitEntry
    {
        [SerializeField] private CharacterEmotion _emotion = CharacterEmotion.Neutral;
        [SerializeField] private Sprite _portrait;

        public CharacterEmotion Emotion => _emotion;
        public Sprite Portrait => _portrait;

        public EmotionPortraitEntry(CharacterEmotion emotion, Sprite portrait)
        {
            _emotion = emotion;
            _portrait = portrait;
        }
    }

    /// <summary>
    /// Public data asset mapping a logical character ID + CharacterEmotion to optional 2D bust sprites.
    /// Public instances reference only MIT/CC0 sprites (or remain empty for 3D-only presentation).
    /// Local private overrides may store a separate instance under gitignored Assets/AssetsRestricted/.
    /// </summary>
    [CreateAssetMenu(menuName = "ContextIsles/UI/Character Portrait Set", fileName = "CharacterPortraitSet")]
    public sealed class CharacterPortraitSetSO : ScriptableObject
    {
        [SerializeField] private string _characterId = string.Empty;
        [SerializeField] private Color _accentColor = new Color(0.22f, 0.66f, 1.0f, 1f);
        [SerializeField] private Sprite _defaultPortrait;
        [SerializeField] private List<EmotionPortraitEntry> _emotionPortraits = new List<EmotionPortraitEntry>();
        [SerializeField] private List<CharacterPortraitSetSO> _nestedSets = new List<CharacterPortraitSetSO>();

        public string CharacterId => _characterId;
        public Color AccentColor => _accentColor;
        public Sprite DefaultPortrait => _defaultPortrait;
        public IReadOnlyList<EmotionPortraitEntry> EmotionPortraits => _emotionPortraits;

        public bool TryGetPortrait(CharacterEmotion emotion, out Sprite portrait, out Color accentColor)
        {
            accentColor = _accentColor;
            portrait = null;

            if (_emotionPortraits != null)
            {
                Sprite neutralFallback = null;
                for (int i = 0; i < _emotionPortraits.Count; i++)
                {
                    EmotionPortraitEntry entry = _emotionPortraits[i];
                    if (entry == null || entry.Portrait == null) continue;
                    if (entry.Emotion == emotion)
                    {
                        portrait = entry.Portrait;
                        return true;
                    }

                    if (entry.Emotion == CharacterEmotion.Neutral && neutralFallback == null)
                    {
                        neutralFallback = entry.Portrait;
                    }
                }

                if (neutralFallback != null)
                {
                    portrait = neutralFallback;
                    return true;
                }
            }

            if (_defaultPortrait != null)
            {
                portrait = _defaultPortrait;
                return true;
            }

            return false;
        }

        public bool TryResolveForCharacter(string characterId, CharacterEmotion emotion, out Sprite portrait, out Color accentColor)
        {
            portrait = null;
            accentColor = _accentColor;
            if (string.IsNullOrEmpty(characterId)) return false;

            if (string.Equals(_characterId, characterId, StringComparison.OrdinalIgnoreCase))
            {
                return TryGetPortrait(emotion, out portrait, out accentColor);
            }

            if (_nestedSets != null)
            {
                for (int i = 0; i < _nestedSets.Count; i++)
                {
                    CharacterPortraitSetSO child = _nestedSets[i];
                    if (child == null || ReferenceEquals(child, this)) continue;
                    if (string.Equals(child._characterId, characterId, StringComparison.OrdinalIgnoreCase)
                        && child.TryGetPortrait(emotion, out portrait, out accentColor))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void ConfigureRuntime(string characterId, Color accentColor, Sprite defaultPortrait = null)
        {
            _characterId = characterId ?? string.Empty;
            _accentColor = accentColor;
            _defaultPortrait = defaultPortrait;
        }

        public void SetEmotionPortrait(CharacterEmotion emotion, Sprite portrait)
        {
            if (_emotionPortraits == null) _emotionPortraits = new List<EmotionPortraitEntry>();
            for (int i = 0; i < _emotionPortraits.Count; i++)
            {
                if (_emotionPortraits[i] != null && _emotionPortraits[i].Emotion == emotion)
                {
                    _emotionPortraits[i] = new EmotionPortraitEntry(emotion, portrait);
                    return;
                }
            }

            _emotionPortraits.Add(new EmotionPortraitEntry(emotion, portrait));
        }

        public void SetNestedSetsRuntime(params CharacterPortraitSetSO[] nestedSets)
        {
            _nestedSets = nestedSets != null
                ? new List<CharacterPortraitSetSO>(nestedSets)
                : new List<CharacterPortraitSetSO>();
        }

        public void ClearEmotionPortraits()
        {
            if (_emotionPortraits == null) _emotionPortraits = new List<EmotionPortraitEntry>();
            else _emotionPortraits.Clear();
        }
    }
}
