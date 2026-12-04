using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    public sealed class VehicleContactIntegrationTests
    {
        [UnityTest]
        public IEnumerator ChassisContactStartsCloseToVisibleTiresAndBumpers()
        {
            Vector3 road = Vector3.up * 100f;
            GameObject first = PrototypeVehicleFactory.Create(new Pose(road, Quaternion.identity), VehicleFamilyId.Touring);
            GameObject second = PrototypeVehicleFactory.Create(new Pose(road, Quaternion.identity), VehicleFamilyId.RcTruck);
            try
            {
                var chassis = first.GetComponent<BoxCollider>();
                var other = second.GetComponent<BoxCollider>();

                Assert.That(Overlaps(chassis, other, Vector3.right * .90f), Is.False, "Gap between the tires");
                Assert.That(Overlaps(chassis, other, Vector3.forward * 1.2f), Is.False, "Gap between the bumpers");
                Assert.That(Overlaps(chassis, other, Vector3.right * .76f), Is.True, "Side bump");
                Assert.That(Overlaps(chassis, other, Vector3.forward * 1.04f), Is.True, "Bumper bump");
            }
            finally
            {
                Object.Destroy(first);
                Object.Destroy(second);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator SidewaysSuspensionIgnoresTheTrackBarrier()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var pose = new Pose(Vector3.up * 100f, Quaternion.Euler(0f, 0f, 90f));
            var car = PrototypeVehicleFactory.Create(pose);
            try
            {
                var wheel = car.transform.Find("Wheel_FL").GetComponent<WheelCollider>();
                car.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
                wall.transform.SetPositionAndRotation(wheel.transform.position - wheel.transform.up * .27f,
                    wheel.transform.rotation);
                wall.transform.localScale = new Vector3(4f, .1f, 4f);
                Physics.SyncTransforms();
                for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
                Assert.That(wheel.GetGroundHit(out var hit), Is.True);
                Assert.That(hit.collider, Is.SameAs(wall.GetComponent<Collider>()));

                wall.layer = LayerMask.NameToLayer("TrackBarrier");
                Physics.SyncTransforms();
                for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
                Assert.That(wheel.GetGroundHit(out _), Is.False);
            }
            finally
            {
                Object.Destroy(car);
                Object.Destroy(wall);
            }
        }

        [UnityTest]
        public IEnumerator SuspensionUsesRoadWhenItPassesOverAnotherChassis()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(10f, 1f, 10f);
            GameObject passer = PrototypeVehicleFactory.Create(new Pose(road + new Vector3(.9f, .48f, 0f), Quaternion.identity));
            GameObject neighbor = PrototypeVehicleFactory.Create(new Pose(road, Quaternion.identity));
            try
            {
                // Place the other chassis between a suspension ray and the deck, as on a ramp transition.
                var hull = neighbor.GetComponent<BoxCollider>();
                var neighborBody = neighbor.GetComponent<Rigidbody>();
                neighborBody.isKinematic = true;
                neighborBody.position = road + new Vector3(0f, .3f - hull.center.y - hull.size.y * .5f, .1f);
                passer.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
                var wheel = passer.transform.Find("Wheel_FL").GetComponent<WheelCollider>();
                Physics.SyncTransforms();
                Assert.That(hull.Raycast(new Ray(wheel.transform.position, Vector3.down), out _, .35f), Is.True,
                    $"Wheel at {wheel.transform.position} should pass over chassis bounds {hull.bounds}.");

                for (int i = 0; i < 5; i++) yield return new WaitForFixedUpdate();

                foreach (var suspension in passer.GetComponentsInChildren<WheelCollider>())
                {
                    Assert.That(suspension.GetGroundHit(out WheelHit hit), Is.True, suspension.name);
                    Assert.That(hit.collider, Is.SameAs(floor.GetComponent<Collider>()), suspension.name);
                }
            }
            finally
            {
                Object.Destroy(passer);
                Object.Destroy(neighbor);
                Object.Destroy(floor);
            }
        }

        [UnityTest]
        public IEnumerator FastLandingSettlesWithoutLosingSteeringOrMomentum()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(80f, 1f, 100f);
            GameObject car = PrototypeVehicleFactory.Create(new Pose(road + Vector3.up * 1.8f, Quaternion.identity));
            try
            {
                var vehicle = car.GetComponent<VehicleController>();
                var body = car.GetComponent<Rigidbody>();
                var wheels = car.GetComponentsInChildren<WheelCollider>();
                vehicle.ThrottleInput = 1f;
                body.linearVelocity = new Vector3(0f, -2f, 15f);
                Physics.SyncTransforms();

                float highestAfterContact = float.NegativeInfinity;
                float contactHeight = 0f;
                int landingSteps = 0;
                for (int i = 0; i < 100 && landingSteps < 30; i++)
                {
                    yield return new WaitForFixedUpdate();
                    bool grounded = System.Array.Exists(wheels, wheel => wheel.isGrounded);
                    if (landingSteps == 0 && !grounded) continue;
                    if (landingSteps == 0)
                    {
                        contactHeight = body.position.y;
                        vehicle.SteerInput = .5f;
                    }
                    landingSteps++;
                    highestAfterContact = Mathf.Max(highestAfterContact, body.position.y);
                }

                Assert.That(landingSteps, Is.EqualTo(30), "The jump must reach the road.");
                Assert.That(highestAfterContact - contactHeight, Is.LessThan(.25f), "Suspension rebound height.");
                Assert.That(System.Array.FindAll(wheels, wheel => wheel.isGrounded).Length, Is.GreaterThanOrEqualTo(2));
                Assert.That(Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude, Is.GreaterThan(10f));
                Assert.That(Vector3.SignedAngle(Vector3.forward,
                    Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), Vector3.up), Is.GreaterThan(5f));
            }
            finally
            {
                Object.Destroy(car);
                Object.Destroy(floor);
            }
        }

        private static bool Overlaps(BoxCollider first, BoxCollider second, Vector3 offset)
        {
            return Physics.ComputePenetration(first, first.transform.position, first.transform.rotation,
                second, first.transform.position + offset, first.transform.rotation, out _, out _);
        }
    }
}
