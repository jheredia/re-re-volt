using System;
using System.Collections.Generic;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using Weapons;

namespace ReReVolt.Online.Unity
{
    /// <summary>Snapshot-only pickup and live-weapon visuals; it owns no colliders or combat rules.</summary>
    public sealed class OnlineCombatPresentation : MonoBehaviour
    {
        private sealed class WeaponView
        {
            internal GameObject Object;
            internal Transform MotionPart;
            internal Transform Attachment;
            internal WeaponKind Kind;
            internal float Age, FromAge, ToAge;
            internal Vector3 From, To;
            internal Vector3 Direction;
            internal double ReceivedAt;
            internal float BlendSeconds;
        }

        private sealed class ImpactPulse
        {
            internal GameObject Object;
            internal double BornAt;
            internal bool Accepted;
        }

        private readonly Dictionary<uint, WeaponView> weaponViews = new Dictionary<uint, WeaponView>(16);
        private readonly List<ImpactPulse> pulses = new List<ImpactPulse>(16);
        private readonly HashSet<uint> seen = new HashSet<uint>();
        private readonly List<uint> stale = new List<uint>(16);
        private GameObject[] pickups = Array.Empty<GameObject>();
        private readonly GameObject[] wallSparks = new GameObject[8];
        private readonly double[] sparkExpiry = new double[8];
        private int nextSpark;
        private OnlineRaceMessageRouting routing;
        private VisualStyleController style;
        private GameObject root;
        private CombatWeaponArt art;
        private Material wallSparkMaterial;
        private bool host;
        private uint lastEventId;

        public int LiveWeaponViewCount => weaponViews.Count;
        public int ActivePulseCount => pulses.Count;
        public int VisiblePickupCount
        {
            get
            {
                int count = 0;
                foreach (GameObject pickup in pickups)
                    if (pickup != null && pickup.activeSelf) count++;
                return count;
            }
        }

        public void Initialize(IReadOnlyList<Vector3> pickupPositions, bool hostPeer,
            VisualStyleController visualStyle = null)
        {
            if (root != null) throw new InvalidOperationException("Combat presentation is already initialized.");
            if (pickupPositions == null)
                throw new ArgumentException("Authored pickup sites are required.", nameof(pickupPositions));
            pickups = new GameObject[pickupPositions.Count];
            host = hostPeer;
            style = visualStyle;
            try
            {
                root = new GameObject("Online Combat Presentation");
                root.transform.SetParent(transform, false);
                art = new CombatWeaponArt(style);
                if (!host)
                {
                    for (int i = 0; i < pickups.Length; i++)
                    {
                        var site = new GameObject("Client pickup " + i);
                        site.transform.SetParent(root.transform, false);
                        site.transform.position = pickupPositions[i];
                        pickups[i] = art.BuildPickup(site.transform);
                        pickups[i].SetActive(false);
                    }
                }
            }
            catch { Shutdown(); throw; }
        }

        public void Bind(OnlineRaceMessageRouting messageRouting)
        {
            if (root == null || routing != null || messageRouting == null || messageRouting.IsHost != host)
                throw new InvalidOperationException("Combat visuals require their own round's routing mode.");
            routing = messageRouting;
            if (host) routing.HostSnapshotPublished += ApplySnapshot;
            else routing.SnapshotAccepted += ApplySnapshot;
            if (!host && routing.LatestSnapshot != null) ApplySnapshot(routing.LatestSnapshot);
        }

        public void ApplySnapshot(DrivingWorldSnapshot snapshot)
        {
            if (root == null || snapshot?.Pickups == null || snapshot.Pickups.Length != pickups.Length ||
                snapshot.Weapons == null || snapshot.Weapons.Length > 16 ||
                snapshot.CombatEvents == null || snapshot.CombatEvents.Length > 16) return;
            if (!host)
                for (int i = 0; i < pickups.Length; i++)
                {
                    DrivingPickupState pickup = snapshot.Pickups[i];
                    pickups[i].SetActive(pickup.Available);
                }
            double now = Time.realtimeSinceStartupAsDouble;
            seen.Clear();
            foreach (DrivingWeaponState weapon in snapshot.Weapons)
            {
                seen.Add(weapon.Id);
                Vector3 position = new Vector3(weapon.Position.X, weapon.Position.Y, weapon.Position.Z);
                Vector3 direction = new(weapon.Direction.X, weapon.Direction.Y, weapon.Direction.Z);
                if (!weaponViews.TryGetValue(weapon.Id, out WeaponView view))
                {
                    var visual = new GameObject("Online " + weapon.Kind + " " + weapon.Id);
                    visual.transform.SetParent(root.transform, false);
                    visual.transform.SetPositionAndRotation(position, CombatWeaponArt.LiveRotation(weapon.Kind, direction));
                    Transform motionPart = art.BuildLive(visual.transform, weapon.Kind, CombatTuning.OilRadius);
                    view = new WeaponView { Object = visual, Kind = weapon.Kind, MotionPart = motionPart,
                        From = position, To = position, Age = weapon.Age };
                    if (WeaponCatalog.AttachesToCar(weapon.Kind))
                        view.Attachment = FindAttachment(weapon.ShooterId);
                    weaponViews.Add(weapon.Id, view);
                }
                if (view.Kind == WeaponKind.Oil)
                    CombatWeaponArt.ShowOilArming(view.MotionPart, weapon.Age, CombatTuning.OilArmingDelay);
                Advance(view, now);
                view.From = view.Object.transform.position;
                view.To = position;
                view.FromAge = view.Age;
                view.ToAge = weapon.Age;
                view.Direction = direction;
                view.BlendSeconds = view.ReceivedAt > 0d
                    ? Mathf.Clamp((float)(now - view.ReceivedAt), .05f, .1f) : .05f;
                view.ReceivedAt = now;
            }
            // The host's snapshot is a complete bounded set, so absent IDs expire without a separate RPC.
            stale.Clear();
            foreach (uint id in weaponViews.Keys) if (!seen.Contains(id)) stale.Add(id);
            for (int i = 0; i < stale.Count; i++) RemoveWeapon(stale[i]);
            foreach (DrivingCombatEvent effect in snapshot.CombatEvents)
            {
                if (effect.Id <= lastEventId) continue;
                lastEventId = effect.Id;
                Vector3 point = new Vector3(effect.Position.X, effect.Position.Y, effect.Position.Z);
                if (effect.Kind == DrivingCombatEventKind.WallGrind)
                {
                    ShowWallGrind(snapshot, effect.ShooterId, point, now);
                    continue;
                }
                if (pulses.Count == 16) RemovePulse(0);
                var visual = new GameObject("Online " + effect.Kind + " pulse " + effect.Id);
                visual.transform.SetParent(root.transform, false);
                visual.transform.position = point;
                visual.transform.localScale = Vector3.one * .35f;
                art.BuildBurst(visual.transform, effect.Weapon);
                pulses.Add(new ImpactPulse { Object = visual, BornAt = now,
                    Accepted = effect.Kind == DrivingCombatEventKind.Hit });
            }
        }

        private void ShowWallGrind(DrivingWorldSnapshot snapshot, uint racerId, Vector3 point, double now)
        {
            int slot = nextSpark;
            nextSpark = (nextSpark + 1) % wallSparks.Length;
            GameObject spark = wallSparks[slot];
            if (spark == null)
            {
                spark = GameObject.CreatePrimitive(PrimitiveType.Cube);
                spark.name = "Wall grind spark";
                spark.transform.SetParent(root.transform, false);
                spark.transform.localScale = new Vector3(.05f, .05f, .52f);
                Collider collider = spark.GetComponent<Collider>();
                collider.enabled = false;
                Release(collider);
                Renderer renderer = spark.GetComponent<Renderer>();
                if (wallSparkMaterial == null && renderer.sharedMaterial != null)
                    wallSparkMaterial = new Material(renderer.sharedMaterial) { color = new Color(1f, .42f, .05f) };
                if (wallSparkMaterial != null) renderer.sharedMaterial = wallSparkMaterial;
                style?.RegisterRenderer(renderer, false);
                wallSparks[slot] = spark;
            }
            Vector3 direction = Vector3.forward;
            foreach (DrivingRacerState racer in snapshot.Racers ?? Array.Empty<DrivingRacerState>())
            {
                if (racer.RacerId != racerId) continue;
                var backwards = new Vector3(-racer.Velocity.X, 0f, -racer.Velocity.Z);
                if (backwards.sqrMagnitude > .01f) direction = backwards.normalized;
                break;
            }
            spark.transform.SetPositionAndRotation(point, Quaternion.LookRotation(direction + Vector3.up * .25f));
            spark.SetActive(true);
            sparkExpiry[slot] = now + .19;
        }

        private Transform FindAttachment(uint racerId)
        {
            if (host)
            {
                OnlineRaceHostWorld world = GetComponent<OnlineRaceHostWorld>();
                return world != null && world.TryGetVehicle(racerId, out var vehicle) ? vehicle.transform : null;
            }

            OnlineRaceClientPresentation client = GetComponent<OnlineRaceClientPresentation>();
            return client != null && client.TryGetProxy(racerId, out Transform proxy) ? proxy : null;
        }

        private void LateUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (WeaponView view in weaponViews.Values)
            {
                Advance(view, now);
                if (view.Object != null && view.Attachment != null)
                    view.Object.transform.SetPositionAndRotation(
                        view.Attachment.TransformPoint(UtilityCombatWeapon.AttachmentOffset(view.Kind)), view.Attachment.rotation);
                if (view.Kind is WeaponKind.BatteryPack or WeaponKind.PoolNoodle or WeaponKind.DecoyBox)
                    CombatWeaponArt.AnimateUtility(view.MotionPart, view.Kind, view.Age);
                else if (view.Kind == WeaponKind.Spinner)
                    CombatWeaponArt.ShowSpinnerRotation(view.MotionPart, view.Age);
                else if (view.Object != null && view.Kind == WeaponKind.Bolt)
                {
                    Transform model = view.Object.transform;
                    model.rotation = CombatWeaponArt.SmoothFireworkRotation(model.rotation, view.Direction,
                        Time.unscaledDeltaTime);
                }
            }
            for (int i = 0; i < wallSparks.Length; i++)
                if (wallSparks[i] != null && wallSparks[i].activeSelf && now >= sparkExpiry[i])
                    wallSparks[i].SetActive(false);
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                float age = (float)(now - pulses[i].BornAt);
                if (age >= .4f) { RemovePulse(i); continue; }
                if (pulses[i].Object != null)
                {
                    float radius = .35f + age * (pulses[i].Accepted ? 4f : 2f);
                    pulses[i].Object.transform.localScale = Vector3.one * radius;
                }
            }
        }

        private static void Advance(WeaponView view, double now)
        {
            if (view.Object == null || view.BlendSeconds <= 0) return;
            float t = Mathf.Clamp01((float)((now - view.ReceivedAt) / view.BlendSeconds));
            view.Object.transform.position = Vector3.LerpUnclamped(view.From, view.To, t);
            view.Age = Mathf.LerpUnclamped(view.FromAge, view.ToAge, t);
        }

        private void RemoveWeapon(uint id)
        {
            WeaponView view = weaponViews[id];
            ReleaseVisual(view.Object);
            weaponViews.Remove(id);
        }

        private void RemovePulse(int index)
        {
            ImpactPulse pulse = pulses[index];
            ReleaseVisual(pulse.Object);
            pulses.RemoveAt(index);
        }

        public void Shutdown()
        {
            if (routing != null)
            {
                if (host) routing.HostSnapshotPublished -= ApplySnapshot;
                else routing.SnapshotAccepted -= ApplySnapshot;
            }
            routing = null;
            stale.Clear();
            foreach (uint id in weaponViews.Keys) stale.Add(id);
            for (int i = 0; i < stale.Count; i++) RemoveWeapon(stale[i]);
            for (int i = pulses.Count - 1; i >= 0; i--) RemovePulse(i);
            Array.Clear(wallSparks, 0, wallSparks.Length);
            Array.Clear(pickups, 0, pickups.Length);
            nextSpark = 0;
            ReleaseVisual(root);
            root = null;
            art = null;
            if (wallSparkMaterial != null) Release(wallSparkMaterial);
            wallSparkMaterial = null;
            style = null;
            seen.Clear();
            stale.Clear();
            lastEventId = 0;
        }

        private void ReleaseVisual(GameObject visual)
        {
            if (visual == null) return;
            art?.UnregisterTree(visual);
            visual.SetActive(false);
            Release(visual);
        }

        private static void Release(UnityEngine.Object value)
        {
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
