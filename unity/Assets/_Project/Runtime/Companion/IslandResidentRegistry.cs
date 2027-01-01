using System;
using System.Collections.Generic;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Data-driven ordered directory of independent daily AI-girl residents keyed by stable CharacterId.
    /// Avoids hardcoding resident count == 2 so future characters can join seamlessly.
    /// </summary>
    public sealed class IslandResidentRegistry : MonoBehaviour
    {
        [SerializeField] private List<IslandCharacterActor> _residents = new List<IslandCharacterActor>();

        public IReadOnlyList<IslandCharacterActor> Residents => _residents;

        public void Register(IslandCharacterActor actor)
        {
            if (actor == null) return;
            for (int i = 0; i < _residents.Count; i++)
            {
                if (ReferenceEquals(_residents[i], actor)) return;
                if (!string.IsNullOrEmpty(actor.CharacterId)
                    && _residents[i] != null
                    && string.Equals(_residents[i].CharacterId, actor.CharacterId, StringComparison.OrdinalIgnoreCase))
                {
                    _residents[i] = actor;
                    return;
                }
            }

            _residents.Add(actor);
        }

        public void ClearForTest() => _residents.Clear();

        public IslandCharacterActor FindById(string characterId)
        {
            if (string.IsNullOrEmpty(characterId)) return null;
            for (int i = 0; i < _residents.Count; i++)
            {
                IslandCharacterActor r = _residents[i];
                if (r != null && string.Equals(r.CharacterId, characterId, StringComparison.OrdinalIgnoreCase))
                {
                    return r;
                }
            }

            return null;
        }

        public IslandCharacterActor GetAtSlot(int index)
        {
            if (index < 0 || index >= _residents.Count) return null;
            return _residents[index];
        }

        public IslandCharacterActor FindPartnerOf(string characterId)
        {
            for (int i = 0; i < _residents.Count; i++)
            {
                IslandCharacterActor r = _residents[i];
                if (r != null && !string.Equals(r.CharacterId, characterId, StringComparison.OrdinalIgnoreCase))
                {
                    return r;
                }
            }

            return null;
        }
    }
}
