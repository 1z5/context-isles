namespace ContextIsles.Domain.Combat
{
    public enum PayloadType
    {
        ChargeOrb = 0,
        FieldZone = 1,
        TargetMark = 2
    }

    public enum MarkHitOutcome
    {
        IgnoredInactive = 0,
        StackAdded = 1,
        MeleeFinisherTriggered = 2
    }

    public enum HandoffActionType
    {
        None = 0,
        RefactorDetonate = 1,
        ZoneCollapse = 2,
        HomingBarrage = 3
    }
}
