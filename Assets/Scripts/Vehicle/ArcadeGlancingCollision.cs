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
            out Vector3 restored)
        {
            restored = after;
            if (Mathf.Abs(contactNormal.y) > .4f) return WallImpactKind.None;
            Vector3 normal = Vector3.ProjectOnPlane(contactNormal, Vector3.up).normalized;
            Vector3 incoming = Vector3.ProjectOnPlane(before, Vector3.up);
            float speed = incoming.magnitude;
            if (normal.sqrMagnitude < .5f || speed < .25f) return WallImpactKind.None;
            float approach = -Vector3.Dot(incoming / speed, normal);
            if (approach < -.03f) return WallImpactKind.None;
            if (approach >= SquareApproach)
            {
                restored = new Vector3(0f, after.y, 0f);
                return WallImpactKind.Stop;
            }

            bool grinding = approach <= GrindApproach;
            Vector3 incomingTangent = Vector3.ProjectOnPlane(incoming, normal);
            Vector3 tangent = incomingTangent.normalized;
            Vector3 outgoing = Vector3.ProjectOnPlane(after, Vector3.up);
            float retention = grinding
                ? Mathf.Lerp(1f, .84f, Mathf.Clamp01(approach / GrindApproach))
                : Mathf.Lerp(.84f, 0f, Mathf.InverseLerp(GrindApproach, SquareApproach, approach));
            float alongWall = Mathf.Max(Vector3.Dot(outgoing, tangent), incomingTangent.magnitude * retention);
            float separation = Mathf.Max(0f, Vector3.Dot(outgoing, normal));
            Vector3 corrected = Vector3.ClampMagnitude(tangent * alongWall + normal * separation, speed);
            restored = new Vector3(corrected.x, after.y, corrected.z);
            return grinding ? WallImpactKind.Grind : WallImpactKind.Pivot;
        }

        /// <summary>Limits abrupt yaw from a grind while leaving room for steering each physics step.</summary>
        public static Vector3 LimitGrindYaw(Vector3 before, Vector3 after)
        {
            after.y = Mathf.Clamp(after.y, before.y - .16f, before.y + .16f);
            return after;
        }
    }
}
