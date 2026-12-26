using System.Collections.Generic;
using NUnit.Framework;
using Presentation;
using UnityEditor;
using Vehicle;
using UnityEngine;
using Weapons;

namespace Tests.EditMode
{
    public sealed class FireworkFlightTests
    {
        private readonly List<GameObject> objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject item in objects) Object.DestroyImmediate(item);
            objects.Clear();
        }

        [Test]
        public void FireworkClimbsAndLevelsOutUnderAnOverpass()
        {
            AddRoad(new Vector3(200f, 0f, 0f), new Vector3(200f, 3f, 8f));
            AddRoad(new Vector3(200f, 3f, 8f), new Vector3(200f, 3f, 30f));
            AddRoad(new Vector3(200f, 5.5f, 0f), new Vector3(200f, 5.5f, 30f));
            GameObject shooter = new GameObject("Downward-facing test car");
            objects.Add(shooter);
            shooter.transform.SetPositionAndRotation(new Vector3(200f, .98f, 1f), Quaternion.Euler(38f, 0f, 0f));
            Physics.SyncTransforms();

            var rocket = new TrackProjectileFlight(shooter.transform, Vector3.forward,
                1 << PrototypeCircuitBuilder.DrivableLayer, CombatTuning.BoltRadius,
                CombatTuning.BoltSpeed, CombatTuning.BoltLifetime);
            var overlaps = new Collider[32];
            var hits = new RaycastHit[32];
            Vector3 launch = rocket.Position;
            Assert.That(rocket.Direction.y, Is.GreaterThan(.2f));

            // Measure single segments because a tick that crosses the crest can travel along two slopes.
            const float delta = .01f;
            for (int i = 0; i < 44; i++)
            {
                Vector3 previous = rocket.Position;
                Assert.That(rocket.Step(delta, overlaps, hits, out _, out _), Is.True);
                Assert.That(Vector3.Distance(previous, rocket.Position),
                    Is.EqualTo(delta * CombatTuning.BoltSpeed).Within(.002f));
            }

            Assert.That(rocket.Position.z, Is.GreaterThan(12f));
            Assert.That(rocket.Position.y, Is.GreaterThan(launch.y + 1f));
            Assert.That(rocket.Position.y, Is.InRange(3.5f, 3.75f));
            Assert.That(rocket.Direction.y, Is.EqualTo(0f).Within(.01f));
        }

        [TestCase(WeaponKind.Bolt)]
        [TestCase(WeaponKind.Spinner)]
        public void ProjectileCatchesACarRunningAtTheClubSpeedCap(WeaponKind kind)
        {
            var physicsPrefab = Resources.Load<GameObject>("ClubVehiclePhysics");
            using var vehicle = new SerializedObject(physicsPrefab.GetComponent<VehicleController>());
            float topSpeed = vehicle.FindProperty("maxSpeed").floatValue;

            var shooter = new GameObject("Test shooter");
            objects.Add(shooter);
            shooter.transform.position = new Vector3(200f, 3f, 0f);
            Collider rival = AddBlocker(9f);
            Physics.SyncTransforms();

            TrackProjectileFlight projectile = kind == WeaponKind.Spinner
                ? TrackProjectileFlight.CreateSpinner(shooter.transform, Vector3.forward, 0)
                : new TrackProjectileFlight(shooter.transform, Vector3.forward, 0, CombatTuning.BoltRadius,
                    CombatTuning.BoltSpeed, CombatTuning.BoltLifetime);
            var overlaps = new Collider[32];
            var hits = new RaycastHit[32];
            const float delta = .02f;

            // The rival has a head start and holds top speed throughout the straight.
            for (int tick = 0; tick < 65; tick++)
            {
                rival.transform.position += Vector3.forward * (topSpeed * delta);
                Physics.SyncTransforms();
                bool active = projectile.Step(delta, overlaps, hits, out Collider contact, out _);
                if (contact == null && active) continue;
                Assert.That(contact, Is.SameAs(rival));
                return;
            }
            Assert.Fail($"{kind} failed to catch a car traveling at {topSpeed * 3.6f:F0} km/h.");
        }

        [Test]
        public void BarrierBetweenCarAndMuzzleDetonatesTheShot()
        {
            var shooter = new GameObject("Test car");
            objects.Add(shooter);
            shooter.transform.position = new Vector3(200f, 3f, 0f);
            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            objects.Add(barrier);
            barrier.transform.position = new Vector3(200f, 3f, .8f);
            barrier.transform.localScale = new Vector3(3f, 2f, .1f);
            barrier.layer = PrototypeCircuitBuilder.DrivableLayer;
            Physics.SyncTransforms();

            var rocket = new TrackProjectileFlight(shooter.transform, Vector3.forward,
                1 << PrototypeCircuitBuilder.DrivableLayer, CombatTuning.BoltRadius,
                CombatTuning.BoltSpeed, CombatTuning.BoltLifetime);
            Assert.That(rocket.Step(.02f, new Collider[32], new RaycastHit[32],
                out Collider contact, out Vector3 point), Is.False);
            Assert.That(contact, Is.SameAs(barrier.GetComponent<Collider>()));
            Assert.That(point.z, Is.EqualTo(.75f).Within(.01f));
        }

        [Test]
        public void SpinnerRicochetsFiveTimesBetweenSceneryAndACar()
        {
            var shooter = new GameObject("Test shooter");
            objects.Add(shooter);
            shooter.transform.position = new Vector3(200f, 3f, 2f);
            Collider wall = AddBlocker(0f);
            Collider car = AddBlocker(6f);
            Rigidbody body = car.gameObject.AddComponent<Rigidbody>();
            body.useGravity = false;
            Physics.SyncTransforms();

            var spinner = TrackProjectileFlight.CreateSpinner(shooter.transform, Vector3.forward, 0);
            var overlaps = new Collider[32];
            var hits = new RaycastHit[32];
            int contacts = 0;
            for (int tick = 0; tick < 200; tick++)
            {
                bool active = spinner.Step(.02f, overlaps, hits, out Collider contact, out _);
                if (contact == null)
                {
                    Assert.That(active, Is.True, "The spinner expired before reaching its bounce limit.");
                    continue;
                }

                contacts++;
                bool carContact = contacts % 2 == 1;
                Assert.That(contact, Is.SameAs(carContact ? car : wall));
                Assert.That(active, Is.EqualTo(contacts <= 5));
                if (!active) break;
                Assert.That(spinner.Direction.z, Is.EqualTo(carContact ? -1f : 1f).Within(.01f));
                if (carContact)
                {
                    Assert.That(spinner.TryBump(body), Is.EqualTo(contacts == 1));
                    Assert.That(body.linearVelocity.z, Is.EqualTo(CombatTuning.SpinnerBumpSpeed).Within(.01f));
                }
            }
            Assert.That(contacts, Is.EqualTo(6));
        }

        [TestCase(0f, .42f)]
        [TestCase(.55f, .42f)]
        [TestCase(-.55f, .42f)]
        [TestCase(0f, 3f)]
        public void SpinnerTracksRoadCloseEnoughToHitALowCar(float grade, float shooterHeight)
        {
            const int roadMask = 1 << PrototypeCircuitBuilder.DrivableLayer;
            Vector3 start = new Vector3(200f, 4f, 0);
            Vector3 roadDirection = new Vector3(0f, grade, 1f);
            AddRoad(start, start + roadDirection * 22f);
            var shooter = new GameObject("Test shooter");
            objects.Add(shooter);
            shooter.transform.position = start + roadDirection + Vector3.up * shooterHeight;
            Vector3 roadNormal = Quaternion.LookRotation(roadDirection) * Vector3.up;
            AddLowCar(start + roadDirection * 5f + roadNormal * .84f, roadDirection);
            Collider lowBody = AddLowCar(start + roadDirection * 10f, roadDirection);
            Physics.SyncTransforms();

            var spinner = TrackProjectileFlight.CreateSpinner(shooter.transform, Vector3.forward, roadMask);
            var overlaps = new Collider[32];
            var hits = new RaycastHit[32];
            for (int tick = 0; tick < 40; tick++)
            {
                Vector3 previous = spinner.Position;
                Assert.That(spinner.Step(.02f, overlaps, hits, out Collider contact, out _), Is.True);
                if (contact != null)
                {
                    Assert.That(contact, Is.SameAs(lowBody), "The spinner should clear the airborne car and hit the grounded one.");
                    Assert.That(spinner.Direction.z, Is.LessThan(0f));
                    return;
                }
                Assert.That(Vector3.Distance(previous, spinner.Position),
                    Is.EqualTo(.02f * CombatTuning.SpinnerSpeed).Within(.002f));
                float roadY = start.y + grade * spinner.Position.z;
                float gap = (spinner.Position.y - roadY) / roadDirection.magnitude - CombatTuning.SpinnerRadius;
                Assert.That(gap, Is.EqualTo(.05f).Within(.008f));
            }
            Assert.Fail("The spinner passed above the low car.");
        }

        [Test]
        public void SpinnerStaysAboveTheRoadAcrossACrestAndHitsTheNextCar()
        {
            const int roadMask = 1 << PrototypeCircuitBuilder.DrivableLayer;
            Vector3 start = new Vector3(200f, 4f, 0);
            Vector3 crest = start + Vector3.forward * 8f;
            Vector3 downhill = new Vector3(0f, -.55f, 1f);
            AddRoad(start, crest);
            AddRoad(crest, crest + downhill * 12f);
            var shooter = new GameObject("Test shooter");
            objects.Add(shooter);
            shooter.transform.position = start + Vector3.forward + Vector3.up * .42f;
            Collider lowCar = AddLowCar(crest + downhill * 8f, downhill);
            Physics.SyncTransforms();

            var spinner = TrackProjectileFlight.CreateSpinner(shooter.transform, Vector3.forward, roadMask);
            var overlaps = new Collider[32];
            var hits = new RaycastHit[32];
            for (int tick = 0; tick < 70; tick++)
            {
                Assert.That(spinner.Step(.02f, overlaps, hits, out Collider contact, out _), Is.True);
                if (contact == null) continue;
                Assert.That(contact, Is.SameAs(lowCar), $"Unexpected contact at {spinner.Position}");
                return;
            }
            Assert.Fail("The spinner passed above the low car after the descent.");
        }

        private Collider AddLowCar(Vector3 position, Vector3 roadDirection)
        {
            var target = new GameObject("Low RC car");
            objects.Add(target);
            target.transform.SetPositionAndRotation(position, Quaternion.LookRotation(roadDirection));
            var body = target.AddComponent<BoxCollider>();
            body.size = new Vector3(.79f, .22f, 1.08f);
            body.center = Vector3.up * .14f;
            target.AddComponent<Rigidbody>().isKinematic = true;
            return body;
        }

        private Collider AddBlocker(float z)
        {
            var blocker = new GameObject("Test blocker");
            objects.Add(blocker);
            blocker.transform.position = new Vector3(200f, 3f, z);
            var collider = blocker.AddComponent<BoxCollider>();
            collider.size = new Vector3(4f, 2f, .15f);
            return collider;
        }

        private void AddRoad(Vector3 start, Vector3 end)
        {
            GameObject road = GameObject.CreatePrimitive(PrimitiveType.Cube);
            objects.Add(road);
            road.layer = PrototypeCircuitBuilder.DrivableLayer;
            Quaternion rotation = Quaternion.LookRotation(end - start);
            road.transform.SetPositionAndRotation((start + end) * .5f - rotation * Vector3.up * .1f, rotation);
            road.transform.localScale = new Vector3(8f, .2f, Vector3.Distance(start, end));
        }
    }
}
