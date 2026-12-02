using UnityEngine;

namespace Weapons
{
    public static class CombatWeaponPlacement
    {
        private const float ProbeHeadroom = .55f;
        private const float MinimumOilDropDistance = 1.85f;
        private const float OilDropClearance = .15f;

        public static bool TryResolveOil(Transform car, Vector3 flatForward, LayerMask mask, float radius,
            out Vector3 position, out Vector3 normal)
        {
            float distance = MinimumOilDropDistance;
            if (car.TryGetComponent(out BoxCollider chassis))
            {
                // Leave room for the full slick so a parked car survives its own drop.
                Vector3 rear = car.TransformPoint(chassis.center - Vector3.forward * (chassis.size.z * .5f));
                float rearOffset = Vector3.Dot(car.position - rear, flatForward);
                distance = Mathf.Max(distance, rearOffset + radius + OilDropClearance);
            }

            if (TryRoadAt(car.position - flatForward * distance, mask, out RaycastHit road))
            {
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
    }
}
