using UnityEngine;

namespace Vehicle
{
    public enum WallImpactKind { None, Grind, Pivot, Stop }

    /// <summary>Arcade response for upright, static obstacles. Impact angle is measured from the wall plane.</summary>
    public static class ArcadeGlancingCollision
    {
        private const float GrindApproach = .707107f; // 45 degrees from the wall plane.
        private const float SquareApproach = .9961947f; // Within 5 degrees of a perpendicular hit.

        public static bool TryRestore(Vector3 before, Vector3 after, Vector3 contactNormal,
            out Vector3 restored)
        {
            Resolve(before, after, contactNormal, out restored);
            return restored != after;
        }

        public static WallImpactKind Resolve(Vector3 before, Vector3 after, Vector3 contactNormal,
            out Vector3 restored) => Resolve(before, after, contactNormal, Vector3.up, out restored);

        public static WallImpactKind Resolve(Vector3 before, Vector3 after, Vector3 contactNormal,
            Vector3 roadNormal, out Vector3 restored)
        {
            restored = after;
            if (Mathf.Abs(Vector3.Dot(contactNormal, roadNormal)) > .4f) return WallImpactKind.None;
            Vector3 normal = Vector3.ProjectOnPlane(contactNormal, roadNormal).normalized;
            Vector3 incoming = Vector3.ProjectOnPlane(before, roadNormal);
            Vector3 normalVelocity = Vector3.Project(after, roadNormal);
            float speed = incoming.magnitude;
            if (normal.sqrMagnitude < .5f || speed < .25f) return WallImpactKind.None;
            float approach = -Vector3.Dot(incoming / speed, normal);
            if (approach < -.03f) return WallImpactKind.None;
            if (approach >= SquareApproach)
            {
                restored = normalVelocity;
                return WallImpactKind.Stop;
            }

            bool grinding = approach <= GrindApproach;
            Vector3 incomingTangent = Vector3.ProjectOnPlane(incoming, normal);
            Vector3 tangent = incomingTangent.normalized;
            Vector3 outgoing = Vector3.ProjectOnPlane(after, roadNormal);
            float retention = grinding
                ? Mathf.Lerp(1f, .91f, Mathf.Clamp01(approach / GrindApproach))
                : Mathf.Lerp(.91f, .36f, Mathf.InverseLerp(GrindApproach, SquareApproach, approach));
            float alongWall = Mathf.Max(Vector3.Dot(outgoing, tangent), incomingTangent.magnitude * retention);
            float separation = Mathf.Max(0f, Vector3.Dot(outgoing, normal));
            Vector3 corrected = Vector3.ClampMagnitude(tangent * alongWall + normal * separation, speed);
            restored = corrected + normalVelocity;
            return grinding ? WallImpactKind.Grind : WallImpactKind.Pivot;
        }

        /// <summary>Turns the chassis toward the retained travel with bounded yaw acceleration.</summary>
        public static Vector3 AlignWallYaw(Vector3 before, Vector3 after, Vector3 facing, Vector3 wallHeading,
            Vector3 roadNormal, float deltaSeconds)
        {
            float error = Vector3.SignedAngle(Vector3.ProjectOnPlane(facing, roadNormal), wallHeading, roadNormal);
            float targetYaw = Mathf.Clamp(error * Mathf.Deg2Rad * 6f, -3.6f, 3.6f);
            float yaw = Mathf.MoveTowards(Vector3.Dot(before, roadNormal), targetYaw, 54f * deltaSeconds);
            return Vector3.ProjectOnPlane(after, roadNormal) + roadNormal * yaw;
        }

        /// <summary>Limits only lift introduced by a grounded side impact, not existing jump velocity.</summary>
        public static Vector3 LimitImpactLift(Vector3 before, Vector3 after, Vector3 roadNormal)
        {
            float maximumLift = Mathf.Max(0f, Vector3.Dot(before, roadNormal)) + .6f;
            float excess = Mathf.Max(0f, Vector3.Dot(after, roadNormal) - maximumLift);
            return after - roadNormal * excess;
        }

        /// <summary>Limits collision-induced roll/pitch without suppressing a turn or existing rotation.</summary>
        public static Vector3 LimitImpactTilt(Vector3 before, Vector3 after, Vector3 roadNormal)
        {
            Vector3 tiltDelta = Vector3.ProjectOnPlane(after - before, roadNormal);
            return after + (Vector3.ClampMagnitude(tiltDelta, 1.5f) - tiltDelta);
        }
    }
}
