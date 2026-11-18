using UnityEngine;

namespace Vehicle
{
    /// <summary>Retains some along-wall motion after a shallow static-world impact.</summary>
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
            if (normal.sqrMagnitude < .5f || speed < 3f) return false;
            float approach = -Vector3.Dot(incoming / speed, normal);
            // Head-on wall strikes retain their physical consequence. Only shallow grazes get help.
            if (approach < .08f || approach > .6f) return false;

            Vector3 tangent = Vector3.ProjectOnPlane(incoming, normal).normalized;
            Vector3 outgoing = Vector3.ProjectOnPlane(after, Vector3.up);
            float alongWall = Vector3.Dot(outgoing, tangent);
            float minimum = Vector3.Dot(incoming, tangent) * .72f;
            if (alongWall < -.05f || alongWall >= minimum) return false;
            Vector3 corrected = Vector3.ClampMagnitude(outgoing + tangent * (minimum - alongWall), speed);
            restored = new Vector3(corrected.x, after.y, corrected.z);
            return true;
        }
    }
}
