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
        private FireworkFlight firework;
        private Vector3 previousPosition;
        private float oilAge, oilLifetime, oilRadius, armingDelay, shooterGrace;
        private Transform oilMarker;

        public WeaponKind Kind { get; private set; }
        public LocalPlayer Shooter { get; private set; }
        public Vector3 Direction { get; private set; }
        public Vector3 Position => firework?.Position ?? transform.position;
        public float Age => firework?.Age ?? oilAge;
        public bool IsArmed => Kind == WeaponKind.Bolt || Age >= armingDelay;

        internal void Initialize(WeaponManager manager, LocalPlayer shooter, WeaponKind kind, Vector3 direction,
            FireworkFlight flight, float seconds, float hazardRadius, float arming, float grace)
        {
            owner = manager;
            Shooter = shooter;
            Kind = kind;
            Direction = direction;
            firework = flight;
            previousPosition = Position;
            oilLifetime = seconds;
            oilRadius = hazardRadius;
            armingDelay = arming;
            shooterGrace = grace;
        }

        internal bool Step(float delta)
        {
            if (firework != null)
            {
                previousPosition = Position;
                bool active = firework.Step(delta, overlaps, hits, out Collider contact, out Vector3 point);
                Direction = firework.Direction;
                return active || Impact(contact, point);
            }
            oilAge += delta;
            return Age < oilLifetime && StepOil();
        }

        private void Update()
        {
            if (firework == null) return;
            float t = Mathf.Clamp01((float)((Time.timeAsDouble - Time.fixedTimeAsDouble) / Time.fixedDeltaTime));
            transform.SetPositionAndRotation(Vector3.LerpUnclamped(previousPosition, Position, t),
                CombatWeaponArt.SmoothFireworkRotation(transform.rotation, Direction, Time.deltaTime));
        }

        internal void SetOilMarker(Transform marker)
        {
            oilMarker = marker;
            if (oilMarker != null) CombatWeaponArt.ShowOilArming(oilMarker, Age, armingDelay);
        }

        private bool IsShooter(Collider collider) => Shooter.Vehicle != null && collider.transform.IsChildOf(Shooter.Vehicle.transform);

        private bool Impact(Collider collider, Vector3 point)
        {
            LocalPlayer target = null;
            bool accepted = collider != null && owner.TryHit(this, collider, out target);
            owner.NotifyWeaponResolved(this, target, point, collider, accepted);
            if (!accepted) owner.ShowBurst(point, Kind);
            return false;
        }

        private bool StepOil()
        {
            if (oilMarker != null)
            {
                CombatWeaponArt.ShowOilArming(oilMarker, Age, armingDelay);
                if (IsArmed) oilMarker = null;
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
