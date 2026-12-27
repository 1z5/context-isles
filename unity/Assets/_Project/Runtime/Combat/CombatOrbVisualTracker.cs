using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Tracks active ChargeOrb visual instances and world anchors by payload ID,
    /// ensuring clean disposal on handoff, natural detonation, or encounter reset.
    /// </summary>
    public sealed class CombatOrbVisualTracker
    {
        private readonly Dictionary<int, ChargeOrbVisual> _visuals = new Dictionary<int, ChargeOrbVisual>();
        private readonly Dictionary<int, Vector3> _positions = new Dictionary<int, Vector3>();

        public void Spawn(ContextPayload payload, Vector3 worldPos)
        {
            _positions[payload.Id] = worldPos;
            _visuals[payload.Id] = CombatVfxPrimitives.SpawnChargeOrb(worldPos, payload);
        }

        public Vector3 Consume(int payloadId, Vector3 fallbackPos)
        {
            Vector3 pos = _positions.TryGetValue(payloadId, out Vector3 saved) ? saved : fallbackPos;
            _positions.Remove(payloadId);
            if (_visuals.TryGetValue(payloadId, out ChargeOrbVisual visual))
            {
                _visuals.Remove(payloadId);
                if (visual != null) Object.Destroy(visual.gameObject);
            }

            return pos;
        }

        public void ClearAll()
        {
            foreach (ChargeOrbVisual visual in _visuals.Values)
            {
                if (visual != null) Object.Destroy(visual.gameObject);
            }

            _visuals.Clear();
            _positions.Clear();
        }
    }
}
