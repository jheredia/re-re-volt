using UnityEngine;

namespace Weapons
{
    public static class CombatWeaponPlacement
    {
        private const float MuzzleDistance = 1.25f;
        private const float ProbeHeadroom = .55f;
        private const float FirstStepLookAhead = .75f;
        private static readonly float[] OilDropDistances = { 1.85f, 1.2f, 0f };

        public static Vector3 ResolveBolt(Transform car, Vector3 flatForward, LayerMask drivableMask,
            float radius, out Vector3 direction)
        {
            float grade = Mathf.Clamp(Vector3.Dot(car.forward, Vector3.up) /
                Mathf.Max(.01f, Vector3.Dot(car.forward, flatForward)), 0f, 1f);
            Vector3 muzzle = car.position + flatForward * MuzzleDistance +
                Vector3.up * (.15f + grade * MuzzleDistance);

            if (TryRoadAt(muzzle, drivableMask, out RaycastHit road))
            {
                grade = Mathf.Max(grade, UphillGrade(flatForward, road.normal));
                muzzle.y = Mathf.Max(muzzle.y, road.point.y + (radius + .08f) / road.normal.y);
            }

            Vector3 ahead = muzzle + (flatForward + Vector3.up * grade) * FirstStepLookAhead;
            if (TryRoadAt(ahead, drivableMask, out RaycastHit firstStepRoad))
                grade = Mathf.Max(grade, UphillGrade(flatForward, firstStepRoad.normal));

            direction = (flatForward + Vector3.up * grade).normalized;
            return muzzle;
        }

        public static bool TryResolveOil(Transform car, Vector3 flatForward, LayerMask mask,
            out Vector3 position, out Vector3 normal)
        {
            foreach (float distance in OilDropDistances)
            {
                Vector3 drop = car.position - flatForward * distance;
                if (!TryRoadAt(drop, mask, out RaycastHit road)) continue;
                normal = road.normal;
                position = road.point + normal * .085f;
                return true;
            }
            position = default;
            normal = Vector3.up;
            return false;
        }

        public static Quaternion OilRotation(Vector3 normal) =>
            normal.y >= .55f ? Quaternion.FromToRotation(Vector3.up, normal) : Quaternion.identity;

        private static bool TryRoadAt(Vector3 point, LayerMask mask, out RaycastHit road) =>
            Physics.Raycast(point + Vector3.up * ProbeHeadroom, Vector3.down, out road,
                2f, mask, QueryTriggerInteraction.Ignore) && road.normal.y >= .55f;

        private static float UphillGrade(Vector3 forward, Vector3 normal) =>
            Mathf.Clamp(-Vector3.Dot(forward, normal) / normal.y, 0f, 1f);
    }
}
