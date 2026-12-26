using System.Collections;
using System.Collections.Generic;
using AudioPresentation;
using Core;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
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

        [Test]
        public void JoinedCameraUsesThePackagedFeedbackAsset()
        {
            var asset = Resources.Load<CameraFeedbackTuning>("CameraFeedbackTuning");
            Assert.That(asset, Is.Not.Null);
            Assert.That(CameraFeedbackTuning.Shared, Is.SameAs(asset));
            Assert.That(roster.TryJoinGamepad(InputSystem.AddDevice<Gamepad>(), out LocalPlayer player), Is.True);
            Assert.That(player.Camera.fieldOfView, Is.EqualTo(asset.RaceFieldOfView));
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

        [UnityTest]
        public IEnumerator LookBackUsesEachPairedDeviceAndReleasesWhenControlsAreSuspended()
        {
            race.ControlsGlobalGameState = false;
            Keyboard keys = InputSystem.AddDevice<Keyboard>();
            Gamepad pad = InputSystem.AddDevice<Gamepad>();
            Assert.That(roster.TryJoinKeyboard(keys, out LocalPlayer keyboardPlayer), Is.True);
            Assert.That(roster.TryJoinGamepad(pad, out LocalPlayer gamepadPlayer), Is.True);
            keyboardPlayer.Vehicle.GetComponent<Rigidbody>().useGravity = false;
            gamepadPlayer.Vehicle.GetComponent<Rigidbody>().useGravity = false;
            keyboardPlayer.PresentationResponse.SetLevels(PresentationResponseLevel.Off, PresentationResponseLevel.Full);
            Press(keys.cKey);
            Assert.That(race.StartRace(), Is.True);
            yield return null;
            Assert.That(CameraSide(keyboardPlayer), Is.LessThan(0f));

            float deadline = Time.realtimeSinceStartup + 5f;
            while (!race.RaceRunning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(race.RaceRunning, Is.True);
            yield return WaitForCameraSide(keyboardPlayer, true);
            Assert.That(CameraSide(keyboardPlayer), Is.GreaterThan(0f));
            Assert.That(CameraSide(gamepadPlayer), Is.LessThan(0f));

            Release(keys.cKey);
            Press(pad.leftShoulder);
            yield return WaitForCameraSide(gamepadPlayer, true);
            Assert.That(CameraSide(keyboardPlayer), Is.LessThan(0f));
            Assert.That(CameraSide(gamepadPlayer), Is.GreaterThan(0f));

            roster.SetAllVehiclesEnabled(false);
            yield return WaitForCameraSide(gamepadPlayer, false);
            Assert.That(CameraSide(gamepadPlayer), Is.LessThan(0f));
        }

        private static IEnumerator WaitForCameraSide(LocalPlayer player, bool inFront)
        {
            float deadline = Time.realtimeSinceStartup + .25f;
            while ((CameraSide(player) > 0f) != inFront && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        private static float CameraSide(LocalPlayer player)
        {
            Transform car = player.Vehicle.transform;
            return Vector3.Dot(player.Camera.transform.position - car.position, car.forward);
        }

        [Test]
        public void CoursePreviewLeadsThroughTheNextGateAndRejectsDistantRoutes()
        {
            RaceCheckpoint first = CreateCameraCheckpoint(new Vector3(0f, 0f, 5f));
            RaceCheckpoint second = CreateCameraCheckpoint(new Vector3(5f, 0f, 10f));
            var track = new CameraTestTrack
            {
                Root = root,
                Grid = new[] { root.transform },
                Checkpoints = new[] { first, second }
            };
            CameraCourseGuide guide = CameraCourseGuide.Capture(track, TrackRaceFormat.PointToPoint);
            Assert.That(guide.TrySampleDirection(0, new Vector3(0f, 0f, 4f), 4f, out Vector3 bend), Is.True);
            Assert.That(bend.x, Is.GreaterThan(.4f));
            Assert.That(bend.z, Is.GreaterThan(.6f));
            Assert.That(guide.TrySampleDirection(0, Vector3.right * 16f, 4f, out _), Is.False);
        }

        private RaceCheckpoint CreateCameraCheckpoint(Vector3 position)
        {
            var gate = new GameObject("Camera Guide Gate", typeof(BoxCollider), typeof(RaceCheckpoint));
            gate.transform.SetParent(root.transform);
            gate.transform.position = position;
            return gate.GetComponent<RaceCheckpoint>();
        }

        private sealed class CameraTestTrack : ITrackRuntime
        {
            public GameObject Root { get; set; }
            public Transform[] Grid { get; set; }
            public RaceCheckpoint[] Checkpoints { get; set; }
            public LayerMask DrivableMask => default;
            public IReadOnlyList<Vector3> PickupPositions => System.Array.Empty<Vector3>();
            public void Dispose() { }
        }

        [UnityTest]
        public IEnumerator CameraReframesAtTheRespawnAndSettlesToItsBaseline()
        {
            var target = new GameObject("Recovery Camera Target");
            target.transform.SetParent(root.transform);
            target.transform.position = Vector3.up * 700f;
            var rig = new GameObject("Recovery Camera Rig", typeof(Camera));
            rig.transform.SetParent(root.transform);
            Camera camera = rig.GetComponent<Camera>();
            camera.enabled = false;
            ChaseCamera chase = rig.AddComponent<ChaseCamera>();
            chase.Initialize(target.transform);

            target.transform.position += Vector3.right * 32f;
            chase.ReframeAfterRecovery();
            Assert.That(rig.transform.position.x, Is.EqualTo(target.transform.position.x).Within(.01f));
            Assert.That(camera.fieldOfView, Is.LessThan(chase.BaselineFieldOfView));
            float startDistance = Vector3.Distance(rig.transform.position, target.transform.position);

            yield return new WaitForSecondsRealtime(.7f);
            Assert.That(camera.fieldOfView, Is.EqualTo(chase.BaselineFieldOfView).Within(.01f));
            Assert.That(Vector3.Distance(rig.transform.position, target.transform.position), Is.GreaterThan(startDistance));

            chase.SetMotionLevel(PresentationResponseLevel.Off);
            chase.ReframeAfterRecovery();
            Assert.That(camera.fieldOfView, Is.EqualTo(chase.BaselineFieldOfView).Within(.01f));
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

        [UnityTest]
        public IEnumerator ChassisPitchDistinguishesADriftFromBraking()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            Assert.That(roster.TryJoinGamepad(pad, out LocalPlayer player), Is.True);
            VehicleController vehicle = player.Vehicle;
            Assert.That(vehicle.TrySelectHandlingModel(HandlingModelId.D), Is.True);
            player.PresentationResponse.SetLevels(PresentationResponseLevel.Full, PresentationResponseLevel.Full);
            Transform pivot = player.FamilyVisual.PresentationPivot;
            Quaternion neutral = pivot.localRotation;
            Vector3 road = Vector3.up * 100f;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(root.transform);
            floor.transform.position = road - Vector3.up * .5f;
            floor.transform.localScale = new Vector3(60f, 1f, 60f);

            Assert.That(race.StartRace(), Is.True);
            float deadline = Time.realtimeSinceStartup + 6f;
            while (!race.RaceRunning && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(race.RaceRunning, Is.True);
            vehicle.Teleport(new Pose(road + Vector3.up * .48f, Quaternion.identity));
            Physics.SyncTransforms();
            var tick = new WaitForFixedUpdate();
            for (int i = 0; i < 12; i++) yield return tick;
            vehicle.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * 12f;

            var turn = new GamepadState { leftStick = new Vector2(-.65f, 0f) };
            var poweredDrift = turn;
            poweredDrift.rightTrigger = 1f;
            InputSystem.QueueStateEvent(pad, poweredDrift.WithButton(GamepadButton.South));
            for (int i = 0; i < 10; i++) yield return tick;
            yield return null;
            Assert.That(vehicle.IsDrifting, Is.True);
            Assert.That(Pitch(), Is.LessThan(-.2f), "A powered drift should pitch like acceleration.");

            InputSystem.QueueStateEvent(pad, turn);
            for (int i = 0; i < 6; i++) yield return tick;
            Assert.That(vehicle.IsDrifting, Is.True);
            InputSystem.QueueStateEvent(pad, turn.WithButton(GamepadButton.South));
            for (int i = 0; i < 10; i++) yield return tick;
            yield return null;
            Assert.That(vehicle.IsDrifting, Is.False);
            Assert.That(Pitch(), Is.GreaterThan(.2f), "A fresh brake press should dip the nose.");

            float Pitch() => Mathf.DeltaAngle(0f, (Quaternion.Inverse(neutral) * pivot.localRotation).eulerAngles.x);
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

        [UnityTest]
        public IEnumerator ProxyLandingAndCoolingFanMoveWithoutMovingRootOrWheelMounts()
        {
            Pose pose = new(new Vector3(4f, .45f, 6f), Quaternion.Euler(0f, 35f, 0f));
            GameObject proxy = PrototypeVehicleFactory.CreatePresentationProxy(pose, VehicleFamilyId.RcTruck);
            proxy.transform.SetParent(root.transform, true);
            VehicleFamilyVisual visual = proxy.GetComponent<VehicleFamilyVisual>();
            Transform wheel = proxy.transform.Find("WheelVisual");
            Transform fan = visual.PresentationPivot.Find("Detail_CoolingFanRotor");
            Assert.That(wheel, Is.Not.Null);
            Assert.That(fan, Is.Not.Null);
            Assert.That(proxy.GetComponent<Rigidbody>(), Is.Null);
            Assert.That(proxy.GetComponentsInChildren<WheelCollider>(), Is.Empty);
            Vector3 wheelMount = wheel.localPosition;
            Quaternion fanRest = fan.localRotation;

            visual.SetRemoteMechanicalState(ArcadeEngineTachometer.RedlineRpm, false, default, Vector3.up, 1f, false);
            visual.SetRemoteWheelMotion(8f, 2f);
            float deadline = Time.realtimeSinceStartup + .25f;
            while (Quaternion.Angle(fanRest, fan.localRotation) <= .01f && Time.realtimeSinceStartup < deadline)
                yield return null;

            Assert.That(visual.PresentationPivot.localPosition.y, Is.LessThan(0f));
            Assert.That(Quaternion.Angle(fanRest, fan.localRotation), Is.GreaterThan(.01f));
            Assert.That(wheel.localPosition, Is.EqualTo(wheelMount));
            Assert.That(proxy.transform.position, Is.EqualTo(pose.position));
            Assert.That(Quaternion.Angle(proxy.transform.rotation, pose.rotation), Is.LessThan(.01f));

            visual.SetRemoteMechanicalState(0f, false, default, Vector3.up, 0f, true);
            Assert.That(visual.PresentationPivot.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(Quaternion.Angle(fanRest, fan.localRotation), Is.LessThan(.01f));
            Assert.That(wheel.localRotation, Is.EqualTo(Quaternion.identity));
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
        public void ProxyGroundSampleKeepsTheBankedRoadNormalWithPhysicsDisabled()
        {
            GameObject road = new("Banked visual road");
            road.transform.SetParent(root.transform, false);
            road.transform.rotation = Quaternion.Euler(0f, 0f, 22f);
            BoxCollider blocker = road.AddComponent<BoxCollider>();
            blocker.size = new Vector3(6f, .20f, 6f);
            road.AddComponent<TrackSurfaceMarker>().Configure(TrackSurfaceKind.WorkbenchWood);
            using var map = CameraObstacleMap.Capture(road.transform);
            blocker.enabled = false;

            Assert.That(map.TryGetRoadContact(Vector3.up * .55f, 1 << road.layer, out Vector3 contact,
                out TrackSurfaceKind surface, out Vector3 normal), Is.True);
            Assert.That(Vector3.Angle(normal, road.transform.up), Is.LessThan(.01f));
            Assert.That(road.transform.InverseTransformPoint(contact).y, Is.EqualTo(.10f).Within(.001f));
            Assert.That(surface, Is.EqualTo(TrackSurfaceKind.WorkbenchWood));
            Assert.That(blocker.enabled, Is.False);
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
        public IEnumerator ProxyCameraQueriesMeshesWithoutEnablingTrackPhysics()
        {
            GameObject track = new("Visual Query Track");
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject rig = new("Query Camera");
            GameObject proxy = new("Query Proxy");
            CameraObstacleMap map = null;
            try
            {
                Vector3 origin = new(56f, 700f, 0f);
                proxy.transform.position = origin;
                wall.transform.SetParent(track.transform);
                wall.transform.position = origin + new Vector3(0f, 1.5f, -2f);
                wall.transform.localScale = new Vector3(5f, 3f, .4f);
                wall.GetComponent<BoxCollider>().enabled = false;
                MeshCollider blocker = wall.AddComponent<MeshCollider>();
                blocker.sharedMesh = wall.GetComponent<MeshFilter>().sharedMesh;
                map = CameraObstacleMap.Capture(track.transform);
                blocker.enabled = false;

                rig.AddComponent<Camera>().enabled = false;
                ChaseCamera chase = rig.AddComponent<ChaseCamera>();
                chase.SetObstacleMap(map);
                chase.Initialize(proxy.transform);
                Assert.That(rig.transform.position.z, Is.InRange(-1.65f, -1.2f));
                Assert.That(Physics.Raycast(origin + Vector3.up * 1.5f, Vector3.back, 4f), Is.False);

                map.Dispose();
                chase.SnapToTarget();
                Assert.That(rig.transform.position.z, Is.LessThan(-4.9f));
                yield return null;
            }
            finally
            {
                map?.Dispose();
                Object.Destroy(rig);
                Object.Destroy(proxy);
                Object.Destroy(track);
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
