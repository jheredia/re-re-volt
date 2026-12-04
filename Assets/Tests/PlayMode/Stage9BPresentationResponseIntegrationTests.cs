using System.Collections;
using AudioPresentation;
using Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    /// <summary>Focused lifecycle and ownership coverage for the local-only Stage 9B response owner.</summary>
    public sealed class Stage9BPresentationResponseIntegrationTests : InputTestFixture
    {
        private GameObject root;
        private RaceManager race;
        private VehicleManager roster;

        public override void Setup()
        {
            base.Setup();
            root = new GameObject("Stage9BPresentationTest");
            race = root.AddComponent<RaceManager>();
            roster = root.AddComponent<VehicleManager>();
            Assert.That(roster.Configure(race, null), Is.True);
        }

        public override void TearDown()
        {
            Object.DestroyImmediate(root);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator OneToFourHumansReceiveExactlyOneOwnedResponseAndReleaseCleanly()
        {
            for (int i = 0; i < 4; i++)
            {
                Gamepad pad = InputSystem.AddDevice<Gamepad>();
                Assert.That(roster.TryJoinGamepad(pad, out LocalPlayer player), Is.True);
                Assert.That(player.PresentationResponse, Is.Not.Null);
                Assert.That(player.PresentationResponse.PlayerIndex, Is.EqualTo(player.PlayerIndex));
                Assert.That(player.PresentationResponse.gameObject, Is.SameAs(player.Camera.gameObject));
                Assert.That(player.Vehicle.GetComponents<VehiclePresentationResponseOwner>(), Is.Empty);
            }

            Assert.That(roster.Players.Count, Is.EqualTo(4));
            Assert.That(roster.TryLeavePlayer(3), Is.True);
            yield return null;
            Assert.That(roster.Players.Count, Is.EqualTo(3));
        }

        [Test]
        public void GeneratedFamiliesExposeOnlyChildVisualPivotsAndKeepPhysicsRootUntouched()
        {
            foreach (VehicleFamilyId family in new[] { VehicleFamilyId.Touring, VehicleFamilyId.Buggy,
                         VehicleFamilyId.RcTruck, VehicleFamilyId.Drift })
            {
                GameObject car = PrototypeVehicleFactory.Create(new Pose(Vector3.zero, Quaternion.identity), family);
                VehicleFamilyVisual visual = car.GetComponent<VehicleFamilyVisual>();
                Assert.That(visual.PresentationPivot, Is.Not.Null);
                Assert.That(visual.PresentationPivot.parent, Is.SameAs(car.transform));
                Assert.That(car.GetComponent<Rigidbody>(), Is.Not.Null);
                Assert.That(car.GetComponentsInChildren<WheelCollider>().Length, Is.EqualTo(4));
                foreach (Renderer renderer in visual.SourceRenderers)
                    Assert.That(renderer.transform.IsChildOf(visual.PresentationPivot), Is.True);
                Object.DestroyImmediate(car);
            }
        }

        [Test]
        public void GroundedAndAirborneMotionLevelsOnlyDisplaceTheVisualPivot()
        {
            Assert.That(roster.TryJoinGamepad(InputSystem.AddDevice<Gamepad>(), out LocalPlayer player), Is.True);
            Transform car = player.Vehicle.transform;
            Transform pivot = player.FamilyVisual.PresentationPivot;
            Rigidbody body = car.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.forward;
            body.angularVelocity = Vector3.up;
            Vector3 basePosition = pivot.localPosition;
            Quaternion baseRotation = pivot.localRotation;
            Vector3 rootPosition = car.position;
            Quaternion rootRotation = car.rotation;
            Vector3 bodyPosition = body.position;
            Quaternion bodyRotation = body.rotation;
            Vector3 velocity = body.linearVelocity;
            Vector3 angularVelocity = body.angularVelocity;
            bool kinematic = body.isKinematic;
            WheelCollider[] wheels = car.GetComponentsInChildren<WheelCollider>();
            foreach (WheelCollider wheel in wheels)
            {
                wheel.motorTorque = 7f;
                wheel.brakeTorque = 3f;
                wheel.steerAngle = 5f;
            }
            Transform[] children = car.GetComponentsInChildren<Transform>();
            Vector3[] childPositions = new Vector3[children.Length];
            Quaternion[] childRotations = new Quaternion[children.Length];
            for (int i = 0; i < children.Length; i++)
            {
                childPositions[i] = children[i].localPosition;
                childRotations[i] = children[i].localRotation;
            }

            foreach (int grounded in new[] { 4, 0 })
            foreach (PresentationResponseLevel level in new[] { PresentationResponseLevel.Off,
                         PresentationResponseLevel.Reduced, PresentationResponseLevel.Full })
            {
                player.PresentationResponse.SetLevels(PresentationResponseLevel.Full, level);
                player.PresentationResponse.ApplyVisualMotion(1f, 1f, true, grounded);
                float scale = level == PresentationResponseLevel.Off ? 0f :
                    level == PresentationResponseLevel.Reduced ? .45f : 1f;
                Vector3 expected = basePosition + Vector3.down * (grounded == 0 ? .015f * .35f * scale : 0f);
                Assert.That(Vector3.Distance(pivot.localPosition, expected), Is.LessThan(.000001f));
                Assert.That(Quaternion.Angle(pivot.localRotation,
                    baseRotation * Quaternion.Euler(0f, 0f, -8f * scale)), Is.LessThan(.01f));
                Assert.That(car.position, Is.EqualTo(rootPosition));
                Assert.That(car.rotation, Is.EqualTo(rootRotation));
                // Compare the physics pose to its own baseline, allowing only tiny floating-point rounding.
                Assert.That(Vector3.Distance(body.position, bodyPosition), Is.LessThan(.000001f));
                Assert.That(Quaternion.Angle(body.rotation, bodyRotation), Is.LessThan(.001f));
                Assert.That(body.linearVelocity, Is.EqualTo(velocity));
                Assert.That(body.angularVelocity, Is.EqualTo(angularVelocity));
                Assert.That(body.isKinematic, Is.EqualTo(kinematic));
                Assert.That(car.GetComponentsInChildren<WheelCollider>(), Is.EqualTo(wheels));
                foreach (WheelCollider wheel in wheels)
                {
                    Assert.That(wheel.motorTorque, Is.EqualTo(7f));
                    Assert.That(wheel.brakeTorque, Is.EqualTo(3f));
                    Assert.That(wheel.steerAngle, Is.EqualTo(5f));
                }
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i] == pivot || children[i].IsChildOf(pivot)) continue;
                    Assert.That(children[i].localPosition, Is.EqualTo(childPositions[i]), children[i].name);
                    Assert.That(children[i].localRotation, Is.EqualTo(childRotations[i]), children[i].name);
                }
            }
        }

        [Test]
        public void FamilyReplacementRetainsTheSameVisualPivotAndDoesNotTouchWheelAuthority()
        {
            GameObject car = PrototypeVehicleFactory.Create(new Pose(Vector3.zero, Quaternion.identity), VehicleFamilyId.Touring);
            VehicleFamilyVisual visual = car.GetComponent<VehicleFamilyVisual>();
            Transform pivot = visual.PresentationPivot;
            WheelCollider[] wheels = car.GetComponentsInChildren<WheelCollider>();
            VehicleFamilyVisualReplacement replacement = PrototypeVehicleFactory.PrepareFamilyVisualReplacement(car,
                VehicleFamilyId.Drift);
            replacement.Commit();

            Assert.That(visual.PresentationPivot, Is.SameAs(pivot));
            Assert.That(car.GetComponentsInChildren<WheelCollider>(), Is.EqualTo(wheels));
            foreach (Renderer renderer in visual.SourceRenderers)
                Assert.That(renderer.transform.IsChildOf(pivot), Is.True);
            Object.DestroyImmediate(car);
        }

        [Test]
        public void ImpactPayloadPreservesDirectionalAndColliderContextWithoutPhysicsWrites()
        {
            GameObject source = new GameObject("ImpactSource");
            GameObject other = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Rigidbody body = source.AddComponent<Rigidbody>();
            Collider collider = other.GetComponent<Collider>();
            VehicleImpactPayload payload = new(2, 9f, Vector3.one, Vector3.left, collider, other.layer, Vector3.forward);
            Assert.That(payload.PlayerIndex, Is.EqualTo(2));
            Assert.That(payload.Impulse, Is.EqualTo(9f));
            Assert.That(payload.Normal, Is.EqualTo(Vector3.left));
            Assert.That(payload.OtherCollider, Is.SameAs(collider));
            Assert.That(body.linearVelocity, Is.EqualTo(Vector3.zero));
            Object.DestroyImmediate(source);
            Object.DestroyImmediate(other);
        }

        [Test]
        public void ProxyCameraRespectsAnAuthoredBoxWithClientPhysicsDisabled()
        {
            GameObject track = new("Visual Track");
            GameObject wall = new("Back Wall");
            GameObject proxy = new("Proxy Car");
            GameObject rig = new("Chase Rig");
            try
            {
                wall.transform.SetParent(track.transform);
                wall.transform.position = new Vector3(0f, 1.5f, -2f);
                BoxCollider blocker = wall.AddComponent<BoxCollider>();
                blocker.size = new Vector3(5f, 3f, .4f);
                CameraObstacleMap map = CameraObstacleMap.Capture(track.transform);
                blocker.enabled = false;

                rig.AddComponent<Camera>();
                ChaseCamera chase = rig.AddComponent<ChaseCamera>();
                chase.SetObstacleMap(map);
                chase.Initialize(proxy.transform);

                Assert.That(rig.transform.position.z, Is.InRange(-1.65f, -1.2f));
                Assert.That(blocker.enabled, Is.False);
                Assert.That(proxy.GetComponent<Rigidbody>(), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(rig);
                Object.DestroyImmediate(proxy);
                Object.DestroyImmediate(track);
            }
        }

        [UnityTest]
        public IEnumerator ProxyCameraSeparatesSpeedBandsAndRespectsMotionOff()
        {
            GameObject proxy = new("Camera Speed Sample");
            GameObject rig = new("Speed Response Camera");
            proxy.transform.position = Vector3.up * 1000f;
            Camera camera = rig.AddComponent<Camera>();
            camera.enabled = false;
            ChaseCamera chase = rig.AddComponent<ChaseCamera>();
            chase.Initialize(proxy.transform);
            try
            {
                chase.SetRemoteMotion(Vector3.forward * (40f / 3.6f));
                yield return new WaitForSecondsRealtime(.7f);
                float slowFov = camera.fieldOfView;
                chase.SetRemoteMotion(Vector3.forward * (80f / 3.6f));
                yield return new WaitForSecondsRealtime(.7f);
                float mediumFov = camera.fieldOfView;
                chase.SetRemoteMotion(Vector3.forward * (120f / 3.6f));
                yield return new WaitForSecondsRealtime(.7f);

                Assert.That(slowFov, Is.GreaterThan(chase.BaselineFieldOfView));
                Assert.That(mediumFov - slowFov, Is.GreaterThan(2f));
                Assert.That(camera.fieldOfView - mediumFov, Is.GreaterThan(2f));
                chase.SetMotionLevel(PresentationResponseLevel.Off);
                yield return null;
                Assert.That(camera.fieldOfView, Is.EqualTo(chase.BaselineFieldOfView));
                Assert.That(proxy.transform.position, Is.EqualTo(Vector3.up * 1000f));
            }
            finally
            {
                Object.Destroy(rig);
                Object.Destroy(proxy);
            }
        }

        [UnityTest]
        public IEnumerator PauseAndGridResetClearCameraCompositionWithoutWritingVehicleAuthority()
        {
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            Assert.That(roster.TryJoinGamepad(pad, out LocalPlayer player), Is.True);
            VehicleController vehicle = player.Vehicle;
            float throttleBefore = vehicle.ThrottleInput;
            player.ChaseCamera.SetPresentationResponse(Vector3.one, Vector3.up, 80f);
            roster.SetAllVehiclesEnabled(false);
            Assert.That(player.Camera.fieldOfView, Is.EqualTo(player.ChaseCamera.BaselineFieldOfView));
            Assert.That(vehicle.ThrottleInput, Is.EqualTo(throttleBefore));

            player.ChaseCamera.SetPresentationResponse(Vector3.one, Vector3.up, 80f);
            roster.ResetPlayersToGrid();
            yield return null;
            Assert.That(player.Camera.fieldOfView, Is.EqualTo(player.ChaseCamera.BaselineFieldOfView));
            Assert.That(vehicle.transform.position, Is.Not.EqualTo(Vector3.one), "Reset owns the grid pose, not presentation.");
        }
    }
}
