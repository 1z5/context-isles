using System.Collections.Generic;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Snapshot capture/restore helpers for preserving daily resident positions, behavior modes,
    /// reading pose, and active stroll companionship across Tide transitions.
    /// </summary>
    internal static class DailyResidentSnapshotHelper
    {
        public static IReadOnlyList<DailyResidentSnapshot> CaptureSnapshots(
            IslandResidentRegistry registry,
            IslandCharacterActor strollingPartner,
            bool isStrollActive)
        {
            var list = new List<DailyResidentSnapshot>(registry != null ? registry.Residents.Count : 0);
            if (registry == null) return list;

            for (int i = 0; i < registry.Residents.Count; i++)
            {
                IslandCharacterActor r = registry.Residents[i];
                if (r == null) continue;
                list.Add(new DailyResidentSnapshot
                {
                    CharacterId = r.CharacterId,
                    Position = r.transform.position,
                    Rotation = r.transform.rotation,
                    Mode = r.BehaviorMode,
                    WasFollowing = isStrollActive && ReferenceEquals(r, strollingPartner),
                    WasHoldingReadingPose = r.IsHoldingReadingPose
                });
            }

            return list;
        }

        public static void SetResidentsVisible(IslandResidentRegistry registry, bool visible)
        {
            if (registry == null) return;
            for (int i = 0; i < registry.Residents.Count; i++)
            {
                IslandCharacterActor r = registry.Residents[i];
                if (r != null) r.gameObject.SetActive(visible);
            }
        }

        public static void RestoreResidents(
            IslandResidentRegistry registry,
            IReadOnlyList<DailyResidentSnapshot> snapshots,
            string savedPossessedId,
            bool savedStrollActive,
            string savedPartnerId,
            out IslandCharacterActor possessedActor,
            out IslandCharacterActor strollingPartner)
        {
            possessedActor = null;
            strollingPartner = null;
            if (registry == null) return;

            for (int i = 0; i < snapshots.Count; i++)
            {
                DailyResidentSnapshot s = snapshots[i];
                IslandCharacterActor r = registry.FindById(s.CharacterId);
                if (r == null) continue;
                r.gameObject.SetActive(true);
                r.TeleportQuietly(s.Position, s.Rotation);
            }

            possessedActor = registry.FindById(savedPossessedId) ?? registry.GetAtSlot(0);
            strollingPartner = savedStrollActive ? registry.FindById(savedPartnerId) : null;
            if (ReferenceEquals(strollingPartner, possessedActor)) strollingPartner = null;

            for (int i = 0; i < snapshots.Count; i++)
            {
                DailyResidentSnapshot s = snapshots[i];
                IslandCharacterActor r = registry.FindById(s.CharacterId);
                if (r == null) continue;
                r.SetObserverTransform((possessedActor != null && !ReferenceEquals(r, possessedActor)) ? possessedActor.transform : null);
                CompanionBehaviorMode mode = ReferenceEquals(r, possessedActor)
                    ? CompanionBehaviorMode.PlayerControlled
                    : (ReferenceEquals(r, strollingPartner) ? CompanionBehaviorMode.FollowingPartner : CompanionBehaviorMode.AutonomousCamp);
                r.SetBehaviorMode(mode, preserveReadingPose: s.WasHoldingReadingPose);
            }
        }
    }
}
