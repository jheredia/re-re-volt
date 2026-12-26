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
            GameObject passer = PrototypeVehicleFactory.Create(new Pose(road + new Vector3(.65f, .48f, 0f), Quaternion.identity));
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
        public IEnumerator BroadsideImpactKeepsTheStruckWheelsOnTheRoad()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.transform.position = road + new Vector3(-.5f, .7f, 0f);
            crate.transform.localScale = new Vector3(1f, 1.4f, 8f);
            var floorCollider = floor.GetComponent<Collider>();
            var tick = new WaitForFixedUpdate();
            try
            {
                foreach (float yaw in new[] { 0f, 180f })
                {
                    var pose = new Pose(road + new Vector3(.95f, .47f, 0f), Quaternion.Euler(0f, yaw, 0f));
                    GameObject car = PrototypeVehicleFactory.Create(pose, VehicleFamilyId.Drift);
                    try
                    {
                        var hull = car.GetComponent<BoxCollider>();
                        var wheels = car.GetComponentsInChildren<WheelCollider>();
                        Physics.SyncTransforms();
                        for (int i = 0; i < 30; i++) yield return tick;
                        car.GetComponent<Rigidbody>().linearVelocity = Vector3.left * 4.5f + car.transform.forward * .65f;
                        int contactSteps = 0;
                        for (int i = 0; i < 80; i++)
                        {
                            yield return tick;
                            if (hull.bounds.min.x > .025f) continue;
                            contactSteps++;
                            foreach (var wheel in wheels)
                            {
                                if (wheel.transform.position.x > hull.bounds.center.x) continue;
                                Assert.That(wheel.GetGroundHit(out var hit), Is.True, wheel.name);
                                Assert.That(hit.collider, Is.SameAs(floorCollider), wheel.name);
                            }
                        }
                        Assert.That(contactSteps, Is.GreaterThan(2), "The chassis must reach the crate broadside.");
                    }
                    finally { Object.Destroy(car); }
                    yield return null;
                }
            }
            finally
            {
                Object.Destroy(floor);
                Object.Destroy(crate);
            }
        }

        [UnityTest]
        public IEnumerator HighSpeedSteeringKeepsTheChassisUprightAndWheelsSupported()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(250f, 1f, 250f);
            var tick = new WaitForFixedUpdate();
            try
            {
                foreach (var model in new[] { HandlingModelId.C, HandlingModelId.D })
                {
                    GameObject car = PrototypeVehicleFactory.Create(new Pose(road + Vector3.up * .48f, Quaternion.identity));
                    try
                    {
                        var vehicle = car.GetComponent<VehicleController>();
                        var body = car.GetComponent<Rigidbody>();
                        var wheels = car.GetComponentsInChildren<WheelCollider>();
                        Assert.That(vehicle.TrySelectHandlingModel(model), Is.True);
                        Physics.SyncTransforms();
                        for (int i = 0; i < 50; i++) yield return tick;

                        body.linearVelocity = Vector3.forward * (model == HandlingModelId.C ? 24f : 30f);
                        vehicle.ThrottleInput = 1f;
                        for (int i = 0; i < 85; i++)
                        {
                            vehicle.SteerInput = i < 50 ? 1f : -1f;
                            yield return tick;
                            float roll = Mathf.Abs(Vector3.Dot(body.rotation * Vector3.right, Vector3.up));
                            Assert.That(roll, Is.LessThan(.21f), $"Model {model} rolled more than 12 degrees.");
                            Assert.That(System.Array.FindAll(wheels, wheel => wheel.isGrounded).Length,
                                Is.GreaterThanOrEqualTo(3), $"Model {model} lifted two wheels.");
                        }
                    }
                    finally { Object.Destroy(car); }
                    yield return null;
                }
            }
            finally { Object.Destroy(floor); }
        }

        [UnityTest]
        public IEnumerator SustainedWallContactCarriesSpeedWithoutTurningTheCarAround()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(120f, 1f, 60f);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = road + new Vector3(18f, .57f, -3.5f);
            wall.transform.localScale = new Vector3(43f, 1.14f, .68f);
            wall.layer = LayerMask.NameToLayer("TrackBarrier");
            var tick = new WaitForFixedUpdate();
            try
            {
                foreach (var model in new[] { HandlingModelId.C, HandlingModelId.D })
                foreach (float angle in new[] { 12f, 45f })
                {
                    Vector3 forward = Quaternion.Euler(0f, 90f + angle, 0f) * Vector3.forward;
                    Vector3 start = road + new Vector3(0f, .50f, angle < 20f ? -.7f : 1.7f);
                    GameObject car = PrototypeVehicleFactory.Create(new Pose(start, Quaternion.LookRotation(forward)));
                    try
                    {
                        var vehicle = car.GetComponent<VehicleController>();
                        var body = car.GetComponent<Rigidbody>();
                        Assert.That(vehicle.TrySelectHandlingModel(model), Is.True);
                        Physics.SyncTransforms();
                        for (int i = 0; i < 25; i++) yield return tick;

                        body.linearVelocity = forward * 22f;
                        vehicle.ThrottleInput = .65f;
                        float furthestTowardWall = body.position.z;
                        for (int i = 0; i < 66; i++)
                        {
                            yield return tick;
                            furthestTowardWall = Mathf.Min(furthestTowardWall, body.position.z);
                            Assert.That(car.transform.forward.x, Is.GreaterThan(.25f),
                                $"Model {model} must keep facing along the rail after a {angle}° hit.");
                        }
                        Assert.That(furthestTowardWall, Is.InRange(-3.15f, -2.45f), "Reached the face of the rail.");
                        Assert.That(body.linearVelocity.x, Is.GreaterThan(angle < 20f ? 17f : 8f),
                            $"Model {model} must retain along-wall speed after a {angle}° hit.");
                    }
                    finally { Object.Destroy(car); }
                    yield return null;
                }
            }
            finally
            {
                Object.Destroy(wall);
                Object.Destroy(floor);
            }
        }

        [UnityTest]
        public IEnumerator LaunchRespondsToPartialThrottleAndPullsAwayUphill()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.localScale = new Vector3(60f, 1f, 60f);
            var car = PrototypeVehicleFactory.Create(new Pose(road + Vector3.up * .48f, Quaternion.identity));
            try
            {
                var vehicle = car.GetComponent<VehicleController>();
                var tick = new WaitForFixedUpdate();
                float fullThrottleSpeed = 0f;
                foreach (var (incline, throttle) in new[] { (0f, 1f), (0f, .3f), (12f, 1f) })
                {
                    Quaternion slope = Quaternion.Euler(-incline, 0f, 0f);
                    Vector3 normal = slope * Vector3.up;
                    floor.transform.SetPositionAndRotation(road - normal * .5f, slope);
                    vehicle.Teleport(new Pose(road + normal * .48f, slope));
                    vehicle.BrakeInput = 1f;
                    Physics.SyncTransforms();
                    for (int i = 0; i < 25; i++) yield return tick;

                    vehicle.BrakeInput = 0f;
                    vehicle.ThrottleInput = throttle;
                    for (int i = 0; i < 50; i++) yield return tick;
                    float speed = vehicle.CurrentSpeed;
                    if (incline > 0f)
                    {
                        Assert.That(speed, Is.GreaterThan(16f), "Pull away uphill within the first second.");
                        Assert.That(car.transform.position.z, Is.GreaterThan(2f));
                    }
                    else if (throttle == 1f)
                    {
                        fullThrottleSpeed = speed;
                        Assert.That(speed, Is.GreaterThan(25f), "Build speed promptly from a standstill.");
                    }
                    else
                    {
                        Assert.That(speed, Is.InRange(4f, fullThrottleSpeed * .5f),
                            "Part throttle should allow a controlled launch.");
                    }
                }
            }
            finally
            {
                Object.Destroy(car);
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

        [UnityTest]
        public IEnumerator HoldingThrottleThroughAJumpKeepsForwardMomentumOnLanding()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(8f, 1f, 50f);
            var launch = new Pose(road + Vector3.up * 2.33f, Quaternion.Euler(-15f, 0f, 0f));
            var car = PrototypeVehicleFactory.Create(launch);
            try
            {
                var vehicle = car.GetComponent<VehicleController>();
                var body = car.GetComponent<Rigidbody>();
                var wheels = car.GetComponentsInChildren<WheelCollider>();
                var tick = new WaitForFixedUpdate();
                foreach (var model in new[] { HandlingModelId.C, HandlingModelId.D })
                {
                    Assert.That(vehicle.TrySelectHandlingModel(model), Is.True);
                    vehicle.Teleport(launch);
                    body.linearVelocity = new Vector3(0f, 2.5f, 12.5f);
                    vehicle.ThrottleInput = 1f;
                    Physics.SyncTransforms();

                    // WheelCollider contact state refreshes on the first physics step after teleporting.
                    yield return tick;
                    int airSteps = 1;
                    while (airSteps < 80 && !System.Array.Exists(wheels, wheel => wheel.isGrounded))
                    {
                        yield return tick;
                        airSteps++;
                    }
                    Assert.That(airSteps, Is.InRange(35, 65), $"Model {model} cleared the jump.");
                    Assert.That(Vector3.Angle(body.rotation * Vector3.up, Vector3.up), Is.LessThan(12f),
                        $"Model {model} should touch down close to level with the throttle held.");
                    for (int i = 0; i < 15; i++) yield return tick;

                    Assert.That(body.linearVelocity.z, Is.GreaterThan(8f),
                        $"Model {model} should carry speed through touchdown with the throttle held.");
                    Assert.That(car.transform.up.y, Is.GreaterThan(.9f), $"Model {model} should settle upright.");
                }
            }
            finally
            {
                Object.Destroy(car);
                Object.Destroy(floor);
            }
        }

        [UnityTest]
        public IEnumerator ModelDCoastsWithLessScrubAndBrakesOnAFreshPress()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(80f, 1f, 100f);
            var car = PrototypeVehicleFactory.Create(new Pose(road + Vector3.up * .48f, Quaternion.identity));
            try
            {
                var vehicle = car.GetComponent<VehicleController>();
                var frontWheel = car.transform.Find("Wheel_FL").GetComponent<WheelCollider>();
                var tick = new WaitForFixedUpdate();
                Assert.That(vehicle.TrySelectHandlingModel(HandlingModelId.D), Is.True);
                Physics.SyncTransforms();
                for (int i = 0; i < 25; i++) yield return tick;

                car.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * 12f;
                vehicle.ThrottleInput = vehicle.BrakeInput = 1f;
                vehicle.SteerInput = -.65f;
                for (int i = 0; i < 8; i++) yield return tick;
                Assert.That(vehicle.IsDrifting, Is.True);
                float poweredGrip = frontWheel.sidewaysFriction.stiffness;

                vehicle.ThrottleInput = 0f;
                for (int i = 0; i < 4; i++) yield return tick;
                Assert.That(vehicle.IsDrifting, Is.True, "Lifting the throttle while holding drift should coast.");
                Assert.That(frontWheel.brakeTorque, Is.Zero);
                Assert.That(frontWheel.sidewaysFriction.stiffness, Is.LessThan(poweredGrip * .9f));

                vehicle.BrakeInput = 0f;
                for (int i = 0; i < 12; i++) yield return tick;
                Assert.That(vehicle.IsDrifting, Is.True, "The slide can continue after the drift button is released.");
                float speedBeforeBrake = vehicle.CurrentSpeed;

                vehicle.BrakeInput = 1f;
                yield return tick;
                Assert.That(vehicle.IsDrifting, Is.False, "A fresh brake press off power ends the drift.");
                Assert.That(frontWheel.sidewaysFriction.stiffness, Is.EqualTo(poweredGrip).Within(.01f));
                Assert.That(frontWheel.brakeTorque, Is.GreaterThan(0f));
                for (int i = 0; i < 10; i++) yield return tick;
                Assert.That(vehicle.CurrentSpeed, Is.LessThan(speedBeforeBrake - 4f));
            }
            finally
            {
                Object.Destroy(car);
                Object.Destroy(floor);
            }
        }

        [UnityTest]
        public IEnumerator ModelDContinuesItsDriftThroughTouchdown()
        {
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(80f, 1f, 120f);
            var car = PrototypeVehicleFactory.Create(new Pose(road + Vector3.up * .48f, Quaternion.identity));
            try
            {
                var vehicle = car.GetComponent<VehicleController>();
                var body = car.GetComponent<Rigidbody>();
                var wheels = car.GetComponentsInChildren<WheelCollider>();
                Assert.That(vehicle.TrySelectHandlingModel(HandlingModelId.D), Is.True);
                var tick = new WaitForFixedUpdate();
                for (int i = 0; i < 25; i++) yield return tick;

                body.linearVelocity = Vector3.forward * 18f;
                vehicle.ThrottleInput = vehicle.BrakeInput = 1f;
                vehicle.SteerInput = .62f;
                for (int i = 0; i < 10; i++) yield return tick;
                Assert.That(vehicle.IsDrifting, Is.True);

                body.position += Vector3.up * 4.5f;
                body.linearVelocity += Vector3.up * 4.2f;
                vehicle.ThrottleInput = 0f;
                vehicle.SteerInput = .88f;
                Physics.SyncTransforms();
                yield return tick;
                int flightSteps = 1;
                while (flightSteps < 100 && !System.Array.Exists(wheels, wheel => wheel.isGrounded))
                {
                    yield return tick;
                    flightSteps++;
                }

                Vector3 travel = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
                Assert.That(flightSteps, Is.InRange(40, 90));
                Assert.That(vehicle.IsDrifting, Is.True, "The drift should stay active through the jump.");
                Assert.That(Vector3.Angle(travel, Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up)),
                    Is.InRange(12f, 50f), "Touch down with a controllable slide angle.");
                float landingSpeed = travel.magnitude;
                vehicle.SteerInput = .52f;
                for (int i = 0; i < 15; i++)
                {
                    yield return tick;
                    Assert.That(vehicle.IsDrifting, Is.True);
                }
                Assert.That(Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).magnitude,
                    Is.GreaterThan(landingSpeed * .80f));

                vehicle.BrakeInput = 0f;
                yield return tick;
                vehicle.BrakeInput = 1f;
                yield return tick;
                Assert.That(vehicle.IsDrifting, Is.False, "A fresh brake press still cancels the slide.");
                Assert.That(System.Array.Exists(wheels, wheel => wheel.brakeTorque > 0f), Is.True);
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
