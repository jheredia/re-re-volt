using System.Collections;
using System.Reflection;
using Core;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using Vehicle;

namespace Tests.PlayMode
{
    public sealed class TrackLabRampTests
    {
        private GameObject root;
        private ITrackRuntime track;
        private RaceManager race;

        [UnityTest]
        public IEnumerator AStockCarKeepsWheelContactThroughABankedWidthChange()
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-banked-right", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("corner-left-banked", TrackRoadSurface.Standard, 7f, 7f,
                TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, 7f, 7f,
                TrackWidthAlignment.Centerline, false, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            BuildRuntime(draft);
            Physics.SyncTransforms();

            const float join = 32f;
            Collider deck = track.Root.transform.Find("Roads/Road_001_straight-banked-right/Deck").GetComponent<Collider>();
            Assert.That(deck.Raycast(new Ray(new Vector3(27f, 5f, 0f), Vector3.down), out RaycastHit start, 6f), Is.True);
            Vector3 heading = Vector3.ProjectOnPlane(Vector3.right, start.normal).normalized;
            VehicleController car = CreateCar(new Pose(start.point + start.normal * .52f, Quaternion.LookRotation(heading, start.normal)));
            car.GetComponent<Rigidbody>().linearVelocity = heading * 3f;
            WheelCollider[] wheels = car.GetComponentsInChildren<WheelCollider>();
            int unsupported = 0, longestUnsupported = 0;
            for (int i = 0; i < 120 && car.transform.position.x < join + 2f; i++)
            {
                Vector3 position = car.transform.position;
                float ahead = position.x + 2.5f;
                float turn = Mathf.Clamp(ahead - join, 0f, 6f);
                var target = new Vector3(ahead, position.y, Mathf.Sqrt(64f - turn * turn) - 8f);
                Vector3 guide = car.transform.InverseTransformPoint(target);
                car.SteerInput = Mathf.Clamp(.36f * guide.x, -1f, 1f);
                car.ThrottleInput = Mathf.Clamp01((18f - car.CurrentSpeed) * .23f);
                if (Mathf.Abs(position.x - join) < .8f)
                {
                    unsupported = System.Array.TrueForAll(wheels, wheel => !wheel.isGrounded) ? unsupported + 1 : 0;
                    longestUnsupported = Mathf.Max(longestUnsupported, unsupported);
                }
                yield return new WaitForFixedUpdate();
            }
            Assert.That(car.transform.position.x, Is.GreaterThan(join + 1.5f));
            Assert.That(longestUnsupported, Is.LessThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator AStockCarKeepsWheelContactAcrossTheCompactSpiralJoin()
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("ramp-up-right", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("ramp-up-right", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            BuildRuntime(draft);
            Physics.SyncTransforms();
            const float initialAngle = .85f;
            const float radius = 8.3f;
            const float join = Mathf.PI * .5f;
            Collider first = track.Root.transform.Find("Roads/Road_001_ramp-up-right/Deck").GetComponent<Collider>();
            Assert.That(first.Raycast(new Ray(Point(initialAngle) + Vector3.up * 6f, Vector3.down), out RaycastHit start, 7f), Is.True);
            Vector3 heading = Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(initialAngle), 0f, -Mathf.Sin(initialAngle)), start.normal).normalized;
            VehicleController car = CreateCar(new Pose(start.point + start.normal * .52f, Quaternion.LookRotation(heading, start.normal)));
            car.GetComponent<Rigidbody>().linearVelocity = heading * 5f;
            WheelCollider[] wheels = car.GetComponentsInChildren<WheelCollider>();
            float angle = initialAngle;
            int unsupported = 0, longestUnsupported = 0;
            for (int i = 0; i < 160 && angle < join + .18f; i++)
            {
                Vector3 p = car.transform.position;
                angle = Mathf.Atan2(p.x - 16f, p.z + 8f);
                Vector3 guide = car.transform.InverseTransformPoint(Point(angle + .35f));
                car.SteerInput = Mathf.Clamp(.24f * guide.x, -1f, 1f);
                car.ThrottleInput = Mathf.Clamp01((23f - car.CurrentSpeed) * .2f);
                if (Mathf.Abs(angle - join) < .15f)
                {
                    unsupported = System.Array.TrueForAll(wheels, wheel => !wheel.isGrounded) ? unsupported + 1 : 0;
                    longestUnsupported = Mathf.Max(longestUnsupported, unsupported);
                }
                yield return new WaitForFixedUpdate();
            }
            Assert.That(angle, Is.GreaterThan(join + .15f), $"The car stopped at {car.transform.position}.");
            Assert.That(car.transform.position.y, Is.GreaterThan(3.9f));
            Assert.That(longestUnsupported, Is.LessThanOrEqualTo(1));

            static Vector3 Point(float angle) => new(16f + Mathf.Sin(angle) * radius, 0f, -8f + Mathf.Cos(angle) * radius);
        }

        [UnityTest]
        public IEnumerator ACarCanClimbAWideCurvedRampOnTheInsideLine()
        {
            Build(TrackRoadSurface.Standard);
            VehicleController car = CreateCar(new Pose(new Vector3(5f, .73f, 3f), Quaternion.LookRotation(Vector3.right)));
            float deadline = Time.realtimeSinceStartup + 12f;
            float highestInnerPoint = 0f;
            while (car.transform.position.z < 17f && Time.realtimeSinceStartup < deadline)
            {
                Vector3 p = car.transform.position;
                const float radius = 13f;
                float angle = Mathf.Atan2(p.x - 16f, 16f - p.z);
                Vector3 target;
                if (p.x < 12f)
                    target = new Vector3(p.x + 4f, 0f, 3f);
                else if (angle < Mathf.PI * .5f - .32f)
                {
                    float ahead = Mathf.Max(0f, angle + .32f);
                    target = new Vector3(16f + Mathf.Sin(ahead) * radius, 0f, 16f - Mathf.Cos(ahead) * radius);
                }
                else target = new Vector3(29f, 0f, Mathf.Max(p.z + 4f, 18f));
                Vector3 guide = car.transform.InverseTransformPoint(target);
                car.SteerInput = Mathf.Clamp(guide.x * .23f, -1f, 1f);
                car.ThrottleInput = Mathf.Clamp01((31f - car.CurrentSpeed) * .15f);
                if (angle > .3f && angle < 1.38f && Vector2.Distance(new Vector2(p.x, p.z), new Vector2(16f, 16f)) < 15f)
                    highestInnerPoint = Mathf.Max(highestInnerPoint, p.y);
                yield return new WaitForFixedUpdate();
            }
            Assert.That(highestInnerPoint, Is.GreaterThan(3f), $"The car left the inside lane at {car.transform.position}.");
            Assert.That(car.transform.position.z, Is.GreaterThanOrEqualTo(17f));
            Assert.That(car.transform.position.y, Is.GreaterThan(3.9f));
        }

        [UnityTest]
        public IEnumerator ConveyorOnACurvedClimbCarriesAStoppedCarAlongTheLocalTangent()
        {
            Build(TrackRoadSurface.Conveyor);
            Vector3 at = new(16f + 16f / Mathf.Sqrt(2f), 2.42f, 16f - 16f / Mathf.Sqrt(2f));
            Vector3 travel = new(1f, .22f, 1f);
            VehicleController car = CreateCar(new Pose(at, Quaternion.LookRotation(travel)));
            for (int i = 0; i < 35; i++) yield return new WaitForFixedUpdate();
            Vector3 movement = car.transform.position - at;
            Assert.That(movement.x, Is.GreaterThan(.35f));
            Assert.That(movement.z, Is.GreaterThan(.35f));
            Assert.That(movement.y, Is.GreaterThan(.05f));
        }

        [UnityTest]
        public IEnumerator AStandaloneRampLaunchesACarFromTheWorkshopFloor()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            Assert.That(draft.TryAddProp(InGameTrackPropKit.LaunchRampId, -1, 6f, 11f, 0f, out error), Is.True, error);
            BuildRuntime(draft);
            VehicleController car = CreateCar(new Pose(new Vector3(6f, .44f, 5.5f), Quaternion.identity));
            car.ThrottleInput = .5f;
            car.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * 12f;
            var wheels = car.GetComponentsInChildren<WheelCollider>();
            bool airborne = false;
            for (int i = 0; i < 75 && !airborne; i++)
            {
                yield return new WaitForFixedUpdate();
                if (car.transform.position.z < 14f || car.transform.position.y < 1.8f) continue;
                airborne = System.Array.TrueForAll(wheels, wheel => !wheel.isGrounded);
            }
            Assert.That(airborne, Is.True, $"The car reached {car.transform.position} from the workshop floor.");
        }

        private void Build(TrackRoadSurface surface)
        {
            var draft = InGameTrackDraft.Create(roadWidth: 12f, advanced: true);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TrySetRaceFormat(TrackRaceFormat.PointToPoint, out string error), Is.True, error);
            Assert.That(layout.TryAppend("ramp-up-left-wide", surface, out error), Is.True, error);
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySnapToFinish(out error), Is.True, error);
            BuildRuntime(draft);
        }

        private void BuildRuntime(InGameTrackDraft draft)
        {
            InGameTrackLayout layout = draft.Layout;
            root = new GameObject("Track Lab curved ramp race");
            race = root.AddComponent<RaceManager>();
            race.ControlsGlobalGameState = false;
            typeof(RaceManager).GetField("countdownTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(race, 0f);
            Assert.That(race.ConfigureRace(layout.LapCount, layout.CheckpointCount, layout.RaceFormat), Is.True);
            track = InGameTrackRuntimeBuilder.Build(draft, race, root.transform);
        }

        private VehicleController CreateCar(Pose pose)
        {
            GameObject vehicle = PrototypeVehicleFactory.Create(pose);
            vehicle.transform.SetParent(root.transform, true);
            Assert.That(race.RegisterRacer("ramp-car", vehicle, "Ramp car", true, 0), Is.Not.Null);
            Assert.That(race.StartRace(), Is.True);
            var car = vehicle.GetComponent<VehicleController>();
            car.SetInputEnabled(true);
            Physics.SyncTransforms();
            return car;
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            track?.Dispose();
            if (root != null) Object.Destroy(root);
            yield return null;
        }
    }
}
