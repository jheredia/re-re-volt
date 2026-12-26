using System.Collections.Generic;
using UnityEngine;
using Vehicle;

namespace Weapons
{
    /// <summary>Shared lifetime, placement and contact rules for car attachments and the cardboard decoy.</summary>
    public sealed class UtilityCombatWeapon
    {
        private const float DecoyCenterHeight = .37f;
        private readonly VehicleController owner;
        private readonly Vector3 dropPosition, dropNormal;
        private readonly HashSet<Rigidbody> bumped;
        private readonly float lifetime;

        private UtilityCombatWeapon(WeaponKind kind, VehicleController owner, Vector3 position, Vector3 direction)
        {
            Kind = kind;
            this.owner = owner;
            dropPosition = position;
            dropNormal = direction;
            lifetime = CombatTuning.LifetimeFor(kind);
            if (kind == WeaponKind.PoolNoodle) bumped = new HashSet<Rigidbody>();
        }

        public WeaponKind Kind { get; }
        public float Age { get; private set; }
        public bool IsAttachment => WeaponCatalog.AttachesToCar(Kind);
        public bool IsArmed => Kind != WeaponKind.DecoyBox || Age >= CombatTuning.DecoyArmingDelay;
        public bool ConsumesOnHit => Kind == WeaponKind.DecoyBox;
        public Vector3 Position => IsAttachment && owner != null
            ? owner.transform.TransformPoint(AttachmentOffset(Kind))
            : dropPosition;
        public Vector3 Direction => IsAttachment && owner != null ? owner.transform.forward : dropNormal;

        public static Vector3 AttachmentOffset(WeaponKind kind) => kind == WeaponKind.BatteryPack
            ? new Vector3(0f, .36f, -.46f) : new Vector3(0f, .05f, 0f);

        public static bool TryCreate(WeaponKind kind, VehicleController owner, Vector3 flatForward, LayerMask roadMask,
            out UtilityCombatWeapon weapon)
        {
            weapon = null;
            if (owner == null) return false;
            WeaponDeployment deployment = WeaponCatalog.Get(kind).Deployment;
            Vector3 position = owner.transform.position;
            Vector3 direction = flatForward;
            if (deployment == WeaponDeployment.Decoy)
            {
                if (!CombatWeaponPlacement.TryResolveDrop(owner.transform, flatForward, roadMask,
                    CombatTuning.DecoyHalfWidth, DecoyCenterHeight, out position, out direction)) return false;

                // Reject covered drop sites before the inventory commits, including parked cars and low walls.
                Vector3 halfSize = new(CombatTuning.DecoyHalfWidth, .32f, CombatTuning.DecoyHalfWidth);
                if (Physics.CheckBox(position, halfSize, CombatWeaponPlacement.OilRotation(direction),
                    ~0, QueryTriggerInteraction.Ignore)) return false;
            }
            else if (deployment != WeaponDeployment.CarAttachment) return false;

            weapon = new UtilityCombatWeapon(kind, owner, position, direction);
            return true;
        }

        public void SetActive(bool active)
        {
            if (Kind == WeaponKind.BatteryPack && owner != null) owner.SetCombatBoost(active);
        }

        public bool Step(float delta)
        {
            Age = Mathf.Min(lifetime, Age + delta);
            return Age < lifetime && owner != null && owner.isActiveAndEnabled;
        }

        public int QueryContacts(Collider[] overlaps)
        {
            if (!IsArmed || Kind is not (WeaponKind.PoolNoodle or WeaponKind.DecoyBox)) return 0;
            bool decoy = Kind == WeaponKind.DecoyBox;
            float radius = decoy ? CombatTuning.DecoyHalfWidth : CombatTuning.NoodleRadius;
            Quaternion rotation = decoy
                ? CombatWeaponPlacement.OilRotation(Direction) * Quaternion.AngleAxis(Age * CombatTuning.DecoySpinSpeed, Vector3.up)
                : owner.transform.rotation;
            return Physics.OverlapBoxNonAlloc(Position, new Vector3(radius, decoy ? .34f : .30f, radius),
                overlaps, rotation, ~0, QueryTriggerInteraction.Ignore);
        }

        public bool TryBump(Collider collider)
        {
            if (!IsArmed || Kind is not (WeaponKind.PoolNoodle or WeaponKind.DecoyBox) || collider == null)
                return false;
            Rigidbody body = collider.attachedRigidbody;
            if (body == null || body.isKinematic) return false;
            if (Kind == WeaponKind.DecoyBox)
            {
                if (!body.TryGetComponent(out VehicleController target)) return false;
                target.LaunchVertically(CombatTuning.DecoyLaunchSpeed);
                return true;
            }

            if (body.gameObject == owner.gameObject) return false;
            Vector3 center = Position;
            Vector3 nearest = Vector3.ProjectOnPlane(collider.ClosestPoint(center) - center, owner.transform.up);
            if (nearest.sqrMagnitude > CombatTuning.NoodleRadius * CombatTuning.NoodleRadius || !bumped.Add(body))
                return false;
            Vector3 away = Vector3.ProjectOnPlane(body.worldCenterOfMass - center, Vector3.up);
            Vector3 push = away.sqrMagnitude > .001f ? away.normalized :
                Vector3.ProjectOnPlane(Direction, Vector3.up).normalized;
            body.linearVelocity += push * CombatTuning.NoodleShove;
            return true;
        }
    }
}
