using System.Collections.Generic;
using NUnit.Framework;
using Presentation;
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

            var rocket = new FireworkFlight(shooter.transform, Vector3.forward,
                1 << PrototypeCircuitBuilder.DrivableLayer, CombatTuning.BoltRadius,
                CombatTuning.BoltSpeed, CombatTuning.BoltLifetime);
            var overlaps = new Collider[32];
            var hits = new RaycastHit[32];
            Vector3 launch = rocket.Position;
            Assert.That(rocket.Direction.y, Is.GreaterThan(.2f));

            for (int i = 0; i < 22; i++)
            {
                Vector3 previous = rocket.Position;
                Assert.That(rocket.Step(.02f, overlaps, hits, out _, out _), Is.True);
                Assert.That(Vector3.Distance(previous, rocket.Position),
                    Is.EqualTo(.02f * CombatTuning.BoltSpeed).Within(.002f));
            }

            Assert.That(rocket.Position.z, Is.GreaterThan(12f));
            Assert.That(rocket.Position.y, Is.GreaterThan(launch.y + 1f));
            Assert.That(rocket.Position.y, Is.InRange(3.5f, 3.75f));
            Assert.That(rocket.Direction.y, Is.EqualTo(0f).Within(.01f));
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

            var rocket = new FireworkFlight(shooter.transform, Vector3.forward,
                1 << PrototypeCircuitBuilder.DrivableLayer, CombatTuning.BoltRadius,
                CombatTuning.BoltSpeed, CombatTuning.BoltLifetime);
            Assert.That(rocket.Step(.02f, new Collider[32], new RaycastHit[32],
                out Collider contact, out Vector3 point), Is.False);
            Assert.That(contact, Is.SameAs(barrier.GetComponent<Collider>()));
            Assert.That(point.z, Is.EqualTo(.75f).Within(.01f));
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
