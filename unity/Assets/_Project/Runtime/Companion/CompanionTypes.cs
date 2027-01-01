using UnityEngine;

namespace ContextIsles.Runtime.Companion
{
    public enum CompanionBehaviorMode
    {
        PlayerControlled = 0,
        AutonomousCamp = 1,
        FollowingPartner = 2,
        VignetteDirected = 3
    }

    public struct DailyResidentSnapshot
    {
        public string CharacterId;
        public Vector3 Position;
        public Quaternion Rotation;
        public CompanionBehaviorMode Mode;
        public bool WasFollowing;
        public bool WasHoldingReadingPose;
    }
}
