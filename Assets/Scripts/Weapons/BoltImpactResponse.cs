using UnityEngine;

namespace Weapons
{
    /// <summary>Shared local/host Bolt response. A hit sheds speed without reversing the victim.</summary>
    public static class BoltImpactResponse
    {
        public const float MaximumSpeedLoss = 5f;
        public const float DisruptionSeconds = 1.15f;
        public const float MotorMultiplier = .2f;

        public static Vector3 VelocityAfterHit(Vector3 velocity, float maximumSpeedLoss)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
            float speed = horizontal.magnitude;
            if (speed < .001f) return velocity;
            float loss = Mathf.Min(Mathf.Max(0f, maximumSpeedLoss), speed * .55f);
            return velocity - horizontal * (loss / speed);
        }
    }
}
