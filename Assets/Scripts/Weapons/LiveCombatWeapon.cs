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
        private UtilityCombatWeapon utility;
        private Vector3 previousPosition;
        private float previousAge;
        private float oilAge, oilLifetime, oilRadius, armingDelay, shooterGrace;
        private Transform motionPart;
        private Transform detail;

        public WeaponKind Kind { get; private set; }
        public LocalPlayer Shooter { get; private set; }
        public Vector3 Direction { get; private set; }
        public Vector3 Position => projectile?.Position ?? utility?.Position ?? transform.position;
        public float Age => projectile?.Age ?? utility?.Age ?? oilAge;
        public bool IsArmed => utility?.IsArmed ?? (Kind != WeaponKind.Oil || Age >= armingDelay);
        internal bool IsAttachment => utility?.IsAttachment == true;

        internal void Initialize(WeaponManager manager, LocalPlayer shooter, WeaponKind kind, CombatWeaponLaunch launch,
            float seconds, float hazardRadius, float arming, float grace)
        {
            owner = manager;
            Shooter = shooter;
            Kind = kind;
            Direction = launch.Direction;
            projectile = launch.Flight;
            utility = launch.Utility;
            previousPosition = Position;
            oilLifetime = seconds;
            oilRadius = hazardRadius;
            armingDelay = arming;
            shooterGrace = grace;
            utility?.SetActive(true);
        }

        internal void Release() => utility?.SetActive(false);

        private void OnDisable() => Release();

        internal bool Step(float delta)
        {
            if (projectile != null)
            {
                previousPosition = Position;
                previousAge = Age;
                bool active = projectile.Step(delta, overlaps, hits, out Collider contact, out Vector3 point);
                Direction = projectile.Direction;
                if (contact != null || !active)
                    Impact(contact, point);
                return active;
            }
            if (utility != null)
            {
                if (!utility.Step(delta)) return false;
                Direction = utility.Direction;
                return StepContacts(Position, utility.QueryContacts(overlaps));
            }
            oilAge += delta;
            return Age < oilLifetime && StepOil();
        }

        private void Update()
        {
            if (utility != null)
            {
                if (utility.IsAttachment && Shooter.Vehicle != null)
                    transform.SetPositionAndRotation(utility.Position, Shooter.Vehicle.transform.rotation);
                CombatWeaponArt.AnimateUtility(motionPart, Kind, Age);
                return;
            }
            if (projectile == null) return;
            float t = Mathf.Clamp01((float)((Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime));
            transform.position = Vector3.LerpUnclamped(previousPosition, Position, t);
            if (Kind == WeaponKind.Bolt)
                transform.rotation = CombatWeaponArt.SmoothFireworkRotation(transform.rotation, Direction, Time.deltaTime);
            CombatWeaponArt.AnimateProjectile(motionPart, detail, Kind, Direction,
                Mathf.LerpUnclamped(previousAge, Age, t));
        }

        internal void SetMotionParts(Transform marker, Transform weaponDetail)
        {
            motionPart = marker;
            detail = weaponDetail;
            if (Kind == WeaponKind.Oil)
                CombatWeaponArt.ShowOilArming(motionPart, detail, Age, armingDelay, oilRadius);
            else if (utility != null) CombatWeaponArt.AnimateUtility(motionPart, Kind, Age);
            else CombatWeaponArt.AnimateProjectile(motionPart, detail, Kind, Direction, Age);
        }

        private bool IsShooter(Collider collider) => Shooter.Vehicle != null && collider.transform.IsChildOf(Shooter.Vehicle.transform);

        internal bool TryBump(Rigidbody body) => projectile.TryBump(body);
        internal bool TryUtilityBump(Collider collider) => utility != null && utility.TryBump(collider);

        private void Impact(Collider collider, Vector3 point)
        {
            LocalPlayer target = null;
            bool accepted = collider != null && owner.TryHit(this, collider, out target);
            owner.NotifyWeaponResolved(this, target, point, collider, accepted);
            if (!accepted || Kind == WeaponKind.Spinner) owner.ShowBurst(point, Kind);
        }

        private bool StepOil()
        {
            if (motionPart != null)
            {
                CombatWeaponArt.ShowOilArming(motionPart, detail, Age, armingDelay, oilRadius);
                if (IsArmed) motionPart = null;
            }
            if (!IsArmed) return true;
            // A shallow volume prevents hitting cars that jump over the slick.
            Vector3 center = transform.position + transform.up * .35f;
            int count = Physics.OverlapBoxNonAlloc(center,
                new Vector3(oilRadius, .5f, oilRadius), overlaps, transform.rotation, ~0, QueryTriggerInteraction.Ignore);
            return StepContacts(center, count);
        }

        private bool StepContacts(Vector3 center, int count)
        {
            if (count == 0) return true;
            if (count == overlaps.Length) return utility != null;
            for (int i = 0; i < count; i++)
                overlapTargetSlots[i] = utility == null && Age < shooterGrace && IsShooter(overlaps[i])
                    ? -1 : owner.ResolveTargetSlot(overlaps[i]);
            // Stable slot ordering resolves simultaneous entrants independently of PhysX query order.
            for (int slot = 0; slot < owner.TargetSlotCount; slot++)
                for (int i = 0; i < count; i++)
                {
                    if (overlapTargetSlots[i] != slot) continue;
                    Vector3 nearest = overlaps[i].ClosestPoint(center);
                    if (utility == null &&
                        Vector3.ProjectOnPlane(nearest - transform.position, transform.up).sqrMagnitude > oilRadius * oilRadius)
                        continue;
                    if (owner.TryHit(this, overlaps[i], out LocalPlayer target))
                    {
                        owner.NotifyWeaponResolved(this, target, nearest, overlaps[i], true);
                        if (utility == null || utility.ConsumesOnHit) return false;
                        break;
                    }
                }
            return true;
        }
    }
}
