using UnityEngine;
using Vehicle;

namespace Weapons
{
    public readonly struct CombatWeaponLaunch
    {
        internal CombatWeaponLaunch(Vector3 position, Vector3 direction, TrackProjectileFlight flight = null,
            UtilityCombatWeapon utility = null)
        {
            Position = position;
            Direction = direction;
            Flight = flight;
            Utility = utility;
        }

        public Vector3 Position { get; }
        public Vector3 Direction { get; }
        public TrackProjectileFlight Flight { get; }
        public UtilityCombatWeapon Utility { get; }
    }

    public static class CombatWeaponPlacement
    {
        private const float ProbeHeadroom = .55f;
        private const float MinimumDropDistance = 1.85f;
        private const float DropClearance = .15f;

        public static bool TryPrepare(VehicleController owner, WeaponKind kind, LayerMask mask,
            out CombatWeaponLaunch launch, float fireworkRadius = CombatTuning.BoltRadius,
            float fireworkSpeed = CombatTuning.BoltSpeed, float fireworkLifetime = CombatTuning.BoltLifetime,
            float oilRadius = CombatTuning.OilRadius)
        {
            launch = default;
            Transform car = owner.transform;
            Vector3 forward = Vector3.ProjectOnPlane(car.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f) return false;

            switch (WeaponCatalog.Get(kind).Deployment)
            {
                case WeaponDeployment.Projectile:
                    TrackProjectileFlight flight = kind == WeaponKind.Spinner
                        ? TrackProjectileFlight.CreateSpinner(car, forward, mask)
                        : new TrackProjectileFlight(car, forward, mask, fireworkRadius, fireworkSpeed, fireworkLifetime);
                    launch = new CombatWeaponLaunch(flight.Position, flight.Direction, flight);
                    return true;
                case WeaponDeployment.Slick:
                    if (!TryResolveOil(car, forward, mask, oilRadius, out Vector3 position, out Vector3 normal)) return false;
                    launch = new CombatWeaponLaunch(position, normal);
                    return true;
                default:
                    if (!UtilityCombatWeapon.TryCreate(kind, owner, forward, mask, out UtilityCombatWeapon utility))
                        return false;
                    launch = new CombatWeaponLaunch(utility.Position, utility.Direction, utility: utility);
                    return true;
            }
        }

        public static bool TryResolveOil(Transform car, Vector3 flatForward, LayerMask mask, float radius,
            out Vector3 position, out Vector3 normal) =>
            TryResolveDrop(car, flatForward, mask, radius, .085f, out position, out normal);

        internal static bool TryResolveDrop(Transform car, Vector3 flatForward, LayerMask mask, float radius,
            float lift, out Vector3 position, out Vector3 normal)
        {
            float distance = MinimumDropDistance;
            if (car.TryGetComponent(out BoxCollider chassis))
            {
                // Leave room for the full slick so a parked car survives its own drop.
                Vector3 rear = car.TransformPoint(chassis.center - Vector3.forward * (chassis.size.z * .5f));
                float rearOffset = Vector3.Dot(car.position - rear, flatForward);
                distance = Mathf.Max(distance, rearOffset + radius + DropClearance);
            }

            if (TryRoadAt(car.position - flatForward * distance, mask, out RaycastHit road))
            {
                normal = road.normal;
                position = road.point + normal * lift;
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
