using System.Collections.Generic;
using ContextIsles.Domain.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Combat
{
    /// <summary>
    /// Tracks active ChargeOrb visuals, DeepSeek Q FieldZones, and in-flight HomingMissile projectiles,
    /// ensuring clean disposal on handoff, natural detonation, or F5/Expedition reset.
    /// </summary>
    public sealed class CombatOrbVisualTracker
    {
        private readonly Dictionary<int, ChargeOrbVisual> _visuals = new Dictionary<int, ChargeOrbVisual>();
        private readonly Dictionary<int, FieldZoneVisual> _zones = new Dictionary<int, FieldZoneVisual>();
        private readonly Dictionary<int, Vector3> _positions = new Dictionary<int, Vector3>();
        private readonly List<HomingMissileVisual> _missiles = new List<HomingMissileVisual>();

        public void Spawn(ContextPayload payload, Vector3 worldPos, float goldenMin = CombatBalanceDefaults.GoldenWindowMin, float goldenMax = CombatBalanceDefaults.GoldenWindowMax)
        {
            _positions[payload.Id] = worldPos;
            _visuals[payload.Id] = CombatVfxPrimitives.SpawnChargeOrb(worldPos, payload, goldenMin, goldenMax);
        }

        public void SpawnZone(ContextPayload payload, Vector3 worldPos, float radius)
        {
            _positions[payload.Id] = worldPos;
            _zones[payload.Id] = CombatVfxPrimitives.SpawnFieldZone(worldPos, payload, radius);
        }

        public bool TryGetAnchor(int payloadId, out Vector3 position) => _positions.TryGetValue(payloadId, out position);

        public void TrackMissile(HomingMissileVisual missile)
        {
            for (int i = _missiles.Count - 1; i >= 0; i--)
            {
                if (_missiles[i] == null) _missiles.RemoveAt(i);
            }

            if (missile != null) _missiles.Add(missile);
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

            if (_zones.TryGetValue(payloadId, out FieldZoneVisual zone))
            {
                _zones.Remove(payloadId);
                if (zone != null) Object.Destroy(zone.gameObject);
            }

            return pos;
        }

        public void ClearAll()
        {
            foreach (ChargeOrbVisual visual in _visuals.Values)
            {
                if (visual != null) Object.Destroy(visual.gameObject);
            }

            foreach (FieldZoneVisual zone in _zones.Values)
            {
                if (zone != null) Object.Destroy(zone.gameObject);
            }

            for (int i = 0; i < _missiles.Count; i++)
            {
                if (_missiles[i] != null) _missiles[i].CancelAndDestroy();
            }

            _visuals.Clear();
            _zones.Clear();
            _positions.Clear();
            _missiles.Clear();
        }
    }
}
