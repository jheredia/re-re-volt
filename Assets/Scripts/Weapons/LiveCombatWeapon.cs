using UnityEngine;
using Vehicle;

namespace Weapons
{
    /// <summary>Bounded physics queries and visual transform; lifetime is stepped by WeaponManager only.</summary>
    [DefaultExecutionOrder(-50)]
    public sealed class LiveCombatWeapon : MonoBehaviour
    {
        private readonly RaycastHit[] hits = new RaycastHit[32];
        private readonly Collider[] overlaps = new Collider[32];
        private readonly int[] overlapTargetSlots = new int[32];
        private WeaponManager owner;
        private TrackProjectileFlight projectile;
        private Vector3 previousPosition;
        private float previousAge;
        private float oilAge, oilLifetime, oilRadius, armingDelay, shooterGrace;
        private Transform motionPart;

        public WeaponKind Kind { get; private set; }
        public LocalPlayer Shooter { get; private set; }
        public Vector3 Direction { get; private set; }
        public Vector3 Position => projectile?.Position ?? transform.position;
        public float Age => projectile?.Age ?? oilAge;
        public bool IsArmed => Kind != WeaponKind.Oil || Age >= armingDelay;

        internal void Initialize(WeaponManager manager, LocalPlayer shooter, WeaponKind kind, Vector3 direction,
            TrackProjectileFlight flight, float seconds, float hazardRadius, float arming, float grace)
        {
            owner = manager;
            Shooter = shooter;
            Kind = kind;
            Direction = direction;
            projectile = flight;
            previousPosition = Position;
            oilLifetime = seconds;
            oilRadius = hazardRadius;
            armingDelay = arming;
            shooterGrace = grace;
        }

        internal bool Step(float delta)
        {
            if (projectile != null)
            {
                previousPosition = Position;
                previousAge = Age;
                bool active = projectile.Step(delta, overlaps, hits, out Collider contact, out Vector3 point);
                Direction = projectile.Direction;
                if (contact != null || !active)
                    Impact(contact, point, Kind != WeaponKind.Spinner || active);
                return active;
            }
            oilAge += delta;
            return Age < oilLifetime && StepOil();
        }

        private void Update()
        {
            if (projectile == null) return;
            float t = Mathf.Clamp01((float)((Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime));
            transform.position = Vector3.LerpUnclamped(previousPosition, Position, t);
            if (Kind == WeaponKind.Spinner)
                CombatWeaponArt.ShowSpinnerRotation(motionPart, Mathf.LerpUnclamped(previousAge, Age, t));
            else
                transform.rotation = CombatWeaponArt.SmoothFireworkRotation(transform.rotation, Direction, Time.deltaTime);
        }

        internal void SetMotionPart(Transform marker)
        {
            motionPart = marker;
            if (Kind == WeaponKind.Oil && motionPart != null) CombatWeaponArt.ShowOilArming(motionPart, Age, armingDelay);
        }

        private bool IsShooter(Collider collider) => Shooter.Vehicle != null && collider.transform.IsChildOf(Shooter.Vehicle.transform);

        internal bool TryDisrupt(Rigidbody body) => projectile.TryDisrupt(body);

        private void Impact(Collider collider, Vector3 point, bool canDisrupt)
        {
            LocalPlayer target = null;
            bool accepted = canDisrupt && collider != null && owner.TryHit(this, collider, out target);
            owner.NotifyWeaponResolved(this, target, point, collider, accepted);
            if (!accepted || Kind == WeaponKind.Spinner) owner.ShowBurst(point, Kind);
        }

        private bool StepOil()
        {
            if (motionPart != null)
            {
                CombatWeaponArt.ShowOilArming(motionPart, Age, armingDelay);
                if (IsArmed) motionPart = null;
            }
            if (!IsArmed) return true;
            // A shallow volume prevents hitting cars that jump over the slick.
            Vector3 center = transform.position + transform.up * .35f;
            int count = Physics.OverlapBoxNonAlloc(center,
                new Vector3(oilRadius, .5f, oilRadius), overlaps, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return false;
            for (int i = 0; i < count; i++)
                overlapTargetSlots[i] = Age < shooterGrace && IsShooter(overlaps[i])
                    ? -1 : owner.ResolveTargetSlot(overlaps[i]);
            // Stable slot ordering resolves simultaneous entrants independently of PhysX query order.
            for (int slot = 0; slot < owner.TargetSlotCount; slot++)
                for (int i = 0; i < count; i++)
                {
                    if (overlapTargetSlots[i] != slot) continue;
                    Vector3 nearest = overlaps[i].ClosestPoint(center);
                    Vector3 radial = Vector3.ProjectOnPlane(nearest - transform.position, transform.up);
                    if (radial.sqrMagnitude > oilRadius * oilRadius) continue;
                    if (owner.TryHit(this, overlaps[i], out LocalPlayer target))
                    {
                        owner.NotifyWeaponResolved(this, target, nearest, overlaps[i], true);
                        return false;
                    }
                }
            return true;
        }
    }
}
