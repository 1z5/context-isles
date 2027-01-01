using ContextIsles.Domain.Dialogue;
using ContextIsles.Runtime.Combat;
using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    /// <summary>
    /// Situational daily-chat lookup, partner range resolution, and brief invite/dismiss response helper.
    /// </summary>
    internal static class DailyStrollDialogueHelper
    {
        public static DailyChatSituation GetChatSituationForPartner(
            IslandResidentRegistry registry,
            IslandCharacterActor possessedActor,
            IslandCharacterActor strollingPartner,
            bool isStrollActive,
            string partnerId)
        {
            IslandCharacterActor partner = registry != null ? registry.FindById(partnerId) : null;
            if (partner == null) return DailyChatSituation.CampDefault;
            if (isStrollActive && ReferenceEquals(partner, strollingPartner))
            {
                CompanionActorBrain brain = partner.GetComponent<CompanionActorBrain>();
                bool leaderMoving = possessedActor != null && possessedActor.Mover != null && possessedActor.Mover.NormalizedSpeed > 0.1f;
                bool partnerMoving = brain != null && (brain.IsMovingTowardLeader || brain.CurrentHorizontalSpeed > 0.25f);
                return (leaderMoving || partnerMoving) ? DailyChatSituation.StrollingWalking : DailyChatSituation.StrollingPaused;
            }

            float homeDist = Vector2.Distance(
                new Vector2(partner.transform.position.x, partner.transform.position.z),
                new Vector2(partner.HomePosition.x, partner.HomePosition.z));
            return homeDist > 5.0f ? DailyChatSituation.RestingAwayFromDesk : DailyChatSituation.CampDefault;
        }

        public static void PublishStrollResponse(
            LocalPresetDialogueProvider provider,
            CombatEventBus eventBus,
            bool isDailyActive,
            IslandCharacterActor partner,
            DialogueTrigger trigger)
        {
            if (!isDailyActive || provider == null || eventBus == null || partner == null) return;
            DialogueContext ctx = new DialogueContext { ActiveCharacterId = partner.CharacterId };
            DialogueLine line = provider.TryProduceLine(trigger, ctx, Time.unscaledTimeAsDouble);
            if (line == null) return;
            eventBus.PublishDialogueLine(line.WithExplicitCampChat(false));
            if (partner.PerformanceDirector != null && partner.PerformanceDirector.isActiveAndEnabled)
            {
                partner.PerformanceDirector.NotifyDialogueStarted(line.DisplaySeconds, driveExpression: false);
            }
        }

        public static IslandCharacterActor FindNearestPartnerInRange(
            IslandResidentRegistry registry,
            IslandCharacterActor possessedActor,
            float defaultRange,
            float maxDistance)
        {
            if (registry == null || possessedActor == null) return null;
            bool useInteractableCheck = maxDistance < 0f;
            float range = maxDistance > 0f ? maxDistance : defaultRange;
            IslandCharacterActor best = null;
            float bestDist = float.PositiveInfinity;
            Vector3 leaderPos = possessedActor.transform.position;

            for (int i = 0; i < registry.Residents.Count; i++)
            {
                IslandCharacterActor r = registry.Residents[i];
                if (r == null || ReferenceEquals(r, possessedActor) || !r.gameObject.activeInHierarchy) continue;
                if (useInteractableCheck && r.Interactable != null && !r.Interactable.IsPlayerInRange(leaderPos)) continue;
                float d = Vector2.Distance(
                    new Vector2(leaderPos.x, leaderPos.z),
                    new Vector2(r.transform.position.x, r.transform.position.z));
                if (d <= range && d < bestDist && Mathf.Abs(leaderPos.y - r.transform.position.y) <= 2.8f)
                {
                    best = r;
                    bestDist = d;
                }
            }

            return best;
        }
    }
}
