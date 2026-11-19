using UnityEngine;

namespace Vehicle
{
    /// <summary>Retains along-wall momentum after oblique static-world contact.</summary>
    public static class ArcadeGlancingCollision
    {
        public static bool TryRestore(Vector3 before, Vector3 after, Vector3 contactNormal,
            out Vector3 restored)
        {
            restored = after;
            if (Mathf.Abs(contactNormal.y) > .4f) return false;
            Vector3 normal = Vector3.ProjectOnPlane(contactNormal, Vector3.up).normalized;
            Vector3 incoming = Vector3.ProjectOnPlane(before, Vector3.up);
            float speed = incoming.magnitude;
            if (normal.sqrMagnitude < .5f || speed < .25f) return false;
            float approach = -Vector3.Dot(incoming / speed, normal);
            // Leave separation and effectively head-on strikes to the collision solver.
            if (approach < -.03f || approach >= .985f) return false;

            Vector3 incomingTangent = Vector3.ProjectOnPlane(incoming, normal);
            Vector3 tangent = incomingTangent.normalized;
            Vector3 outgoing = Vector3.ProjectOnPlane(after, Vector3.up);
            float alongWall = Vector3.Dot(outgoing, tangent);
            float minimum = incomingTangent.magnitude * (1f - .55f * Mathf.Clamp01(approach));
            if (alongWall >= minimum) return false;
            float separation = Mathf.Max(0f, Vector3.Dot(outgoing, normal));
            Vector3 corrected = Vector3.ClampMagnitude(tangent * minimum + normal * separation, speed);
            restored = new Vector3(corrected.x, after.y, corrected.z);
            return true;
        }
    }
}
