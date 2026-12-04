using System.Collections.Generic;
using UnityEngine;

namespace Weapons
{
    /// <summary>Simulates the same track-following projectile movement and contacts in local and host races.</summary>
    public sealed class TrackProjectileFlight
    {
        private const float MuzzleDistance = 1.25f;
        private const float MinimumRoadNormalY = .55f;
        private const float MaximumGrade = 1.55f;
        private const float RoadProbeDepth = 2f;
        private const float MaximumStepDistance = .65f;
        private const float ContactSkin = .025f;
        private const float SpinnerRoadGap = .05f;
        private const float SpinnerLaunchProbeDepth = 6f;

        private readonly Transform shooter;
        private Vector3 heading;
        private readonly Vector3 launchOrigin;
        private readonly LayerMask roadMask;
        private readonly float radius, speed, fuse;
        private readonly float? roadGap;
        private float clearance;
        private int bouncesRemaining;
        private Collider lastBounce;
        private HashSet<Rigidbody> bumpedBodies;
        private Vector3 impactHeading;
        private bool launchPending = true;

        public Vector3 Position { get; private set; }
        public Vector3 Direction { get; private set; }
        public float Age { get; private set; }

        public TrackProjectileFlight(Transform shooter, Vector3 flatHeading, LayerMask roadMask, float radius,
            float speed, float fuse, int maxBounces = 0, float? roadGap = null)
        {
            this.shooter = shooter;
            heading = flatHeading;
            this.roadMask = roadMask;
            this.radius = radius;
            this.speed = speed;
            this.fuse = fuse;
            bouncesRemaining = maxBounces;
            this.roadGap = roadGap;
            clearance = radius / MinimumRoadNormalY + .07f;

            launchOrigin = shooter.position + Vector3.up * .15f;
            Vector3 launch = launchOrigin + heading * MuzzleDistance;
            Direction = heading;
            float launchDepth = roadGap.HasValue ? SpinnerLaunchProbeDepth : RoadProbeDepth;
            if (TryFindRoad(shooter.position, shooter.position.y + .25f, launchDepth, out RaycastHit beneath))
            {
                launchOrigin.y = beneath.point.y + ClearanceAt(beneath);
                RaycastHit road = beneath;
                float rise = .5f * MuzzleDistance * MaximumGrade + .04f;
                for (int sample = 1; sample <= 2; sample++)
                {
                    Vector3 probe = shooter.position + heading * (.5f * MuzzleDistance * sample);
                    if (TryFindRoad(probe, road.point.y + rise, rise + RoadProbeDepth, out RaycastHit ahead))
                        road = ahead;
                }
                clearance = ClearanceAt(road);
                launch.y = road.point.y + clearance;
                float grade = -Vector3.Dot(heading, road.normal) / road.normal.y;
                Direction = (heading + Vector3.up * grade).normalized;
            }
            Position = launch;
        }

        public static TrackProjectileFlight CreateSpinner(Transform shooter, Vector3 heading, LayerMask roadMask) =>
            new TrackProjectileFlight(shooter, heading, roadMask, CombatTuning.SpinnerRadius,
                CombatTuning.SpinnerSpeed, CombatTuning.SpinnerLifetime, CombatTuning.SpinnerMaxBounces, SpinnerRoadGap);

        public bool TryBump(Rigidbody body)
        {
            if (!(bumpedBodies ??= new HashSet<Rigidbody>()).Add(body)) return false;
            body.linearVelocity += impactHeading * CombatTuning.SpinnerBumpSpeed;
            return true;
        }

        /// <summary>Returns whether the projectile survives. A surviving projectile can report a ricochet contact.</summary>
        public bool Step(float delta, Collider[] overlaps, RaycastHit[] hits, out Collider contact, out Vector3 point)
        {
            contact = null;
            point = Position;
            float travel = speed * Mathf.Min(delta, fuse - Age);
            Age = Mathf.Min(fuse, Age + delta);

            if (launchPending)
            {
                launchPending = false;
                // A barrier between the car and muzzle still intercepts a point-blank shot.
                Vector3 muzzlePath = Position - launchOrigin;
                Vector3 muzzleDirection = muzzlePath.normalized;
                if (TrySweep(launchOrigin, muzzleDirection, muzzlePath.magnitude, hits, out RaycastHit muzzleHit))
                    return Hit(launchOrigin, muzzleDirection, muzzleHit, out contact, out point);
            }

            bool separating = false;
            int count = Physics.OverlapSphereNonAlloc(Position, radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider overlap = overlaps[i];
                if (overlap == null || IsShooter(overlap)) continue;
                if (IsLastBounce(overlap))
                {
                    separating = true;
                    continue;
                }
                contact = overlap;
                Vector3 normal = Position - overlap.ClosestPoint(Position);
                return Ricochet(contact, normal, heading);
            }

            // Subdivide large ticks so the road and collision sweeps still cover ramp transitions.
            while (travel > 0f)
            {
                float distance = Mathf.Min(travel, MaximumStepDistance);
                Vector3 next = Position + heading * distance;
                float verticalLimit = distance * MaximumGrade;
                // A ceiling relative to the current road prevents a leap to a deck overhead.
                float ceiling = Position.y - clearance + verticalLimit + .04f;
                float nextClearance = clearance;
                if (TryFindRoad(next, ceiling, verticalLimit + RoadProbeDepth, out RaycastHit road))
                {
                    nextClearance = ClearanceAt(road);
                    next.y = Mathf.MoveTowards(Position.y, road.point.y + nextClearance, verticalLimit);
                }

                // Normalize the slope-adjusted movement so climbs and descents use the same speed.
                Direction = (heading + Vector3.up * ((next.y - Position.y) / distance)).normalized;
                if (TrySweep(Position, Direction, distance, hits, out RaycastHit impact))
                    return Hit(Position, Direction, impact, out contact, out point);

                Position += Direction * distance;
                clearance = nextClearance;
                if (!separating) lastBounce = null;
                travel -= distance;
            }
            point = Position;
            return Age < fuse;
        }

        private bool TrySweep(Vector3 origin, Vector3 direction, float distance, RaycastHit[] hits, out RaycastHit nearest)
        {
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, distance, ~0,
                QueryTriggerInteraction.Ignore);
            nearest = default;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || IsShooter(hit.collider) || hit.distance >= nearestDistance ||
                    (hit.distance <= ContactSkin && IsLastBounce(hit.collider))) continue;
                nearest = hit;
                nearestDistance = hit.distance;
            }
            return nearest.collider != null;
        }

        private bool Hit(Vector3 origin, Vector3 direction, RaycastHit hit, out Collider contact, out Vector3 point)
        {
            Position = origin + direction * hit.distance;
            contact = hit.collider;
            point = hit.distance == 0f ? origin : hit.point;
            if (!Ricochet(contact, hit.normal, direction)) return false;
            Position = origin + direction * Mathf.Max(0f, hit.distance - ContactSkin);
            return true;
        }

        private bool Ricochet(Collider contact, Vector3 normal, Vector3 incoming)
        {
            impactHeading = heading;
            if (bouncesRemaining == 0 || Age >= fuse) return false;
            bouncesRemaining--;
            lastBounce = contact;
            Vector3 horizontalNormal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
            heading = Vector3.Dot(heading, horizontalNormal) < -.01f
                ? Vector3.Reflect(heading, horizontalNormal).normalized : -heading;
            Direction = (heading + Vector3.up * incoming.y).normalized;
            return true;
        }

        private bool IsLastBounce(Collider collider) => lastBounce != null &&
            (collider == lastBounce || (lastBounce.attachedRigidbody != null &&
                collider.attachedRigidbody == lastBounce.attachedRigidbody));

        // Convert perpendicular clearance into a vertical offset for the sampled slope.
        private float ClearanceAt(RaycastHit road) =>
            roadGap.HasValue ? (radius + roadGap.Value) / road.normal.y : clearance;

        private bool TryFindRoad(Vector3 point, float ceiling, float depth, out RaycastHit road)
        {
            point.y = ceiling;
            return Physics.Raycast(point, Vector3.down, out road, depth, roadMask,
                QueryTriggerInteraction.Ignore) && road.normal.y >= MinimumRoadNormalY;
        }

        private bool IsShooter(Collider collider) => shooter != null && collider.transform.IsChildOf(shooter);
    }
}
