#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Core;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using Vehicle;
using Object = UnityEngine.Object;

namespace Tests.PlayMode
{
    [TestFixture("6e9b7f51818d4592920997e3787d98ac", 4.65f, 9f, 12.6f, 38f)]
    [TestFixture("ab531ea247484d12af2042cba308fc59", 6.65f, 12f, 18f, 70f)]
    [TestFixture("0e981b7d3f694295996b0c12be88511a", 10.65f, 12f, 18f, 95f)]
    public sealed class GiardinoTrackLabTests
    {
        private readonly string draftId;
        private readonly float offset, lip, receiver, descent;

        public GiardinoTrackLabTests(string draftId, float offset, float lip, float receiver, float descent)
        {
            this.draftId = draftId;
            this.offset = offset;
            this.lip = lip;
            this.receiver = receiver;
            this.descent = descent;
        }

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject owner;
        private ITrackRuntime track;
        private InGameTrackDraft draft;

        [SetUp]
        public void Load()
        {
            var store = new InGameTrackDraftStore(storageDirectory: "docs/examples");
            Assert.That(store.TryLoad(draftId, out draft, out string error), Is.True, error);
            Assert.That(InGameTrackRouteValidator.Validate(draft), Is.Empty);
            owner = new GameObject("Garden test");
        }

        [UnityTest]
        public IEnumerator EveryJunctionHasAnOpeningInTheThreeDimensionalPreview()
        {
            var editor = owner.AddComponent<InGameTrackEditorController>();
            Type type = editor.GetType();
            Type view = type.Assembly.GetType("Presentation.InGameTrackOrbit", true);
            using var orbit = (IDisposable)Activator.CreateInstance(view, true);
            FieldInfo Field(string name) => type.GetField(name, Private);
            type.GetMethod("SetDraft", Private).Invoke(editor, new object[] { draft });
            Field("store").SetValue(editor, new InGameTrackDraftStore());
            view.GetMethod("Rebuild", Private).Invoke(orbit, new object[] { draft, true });
            var junctions = draft.Layout.Route.Where(p => p.Junction.IsCustom).ToList();
            Assert.That(junctions.Count, Is.EqualTo(6));
            foreach (var p in junctions)
            {
                Field("inspectedPieceIndex").SetValue(editor, p.PieceId - 1);
                Field("reshapingJunctionId").SetValue(editor, p.PieceId);
                Field("junctionShape").SetValue(editor, p.Junction);
                var args = new object[2];
                var valid = type.GetMethod("TryOrbitRoadPreview", Private).Invoke(editor, args);
                Assert.That(valid, Is.True, $"Piece {p.PieceId} {args[1]}");
                var cuts = (ICollection)Field("junctionWallCuts").GetValue(editor);
                Assert.That(cuts.Count, Is.Positive, $"Closed junction at {p.PieceId}");
                view.GetMethod("PreviewRoad", Private).Invoke(orbit, new[] { args[0],
                    Field("junctionPreviewDraft").GetValue(editor), Field("junctionWallOpenings").GetValue(editor) });
                view.GetMethod("Show", Private).Invoke(orbit, new object[] { 1.92f });
                view.GetMethod("LateUpdate", Private).Invoke(orbit, null);
                yield return null;
                view.GetMethod("HideRoadPreview", Private).Invoke(orbit, null);
            }
        }

        [UnityTest]
        public IEnumerator BoostedEdgeLaunchesStayOnBothReceivingStraights()
        {
            var race = owner.AddComponent<RaceManager>();
            race.ControlsGlobalGameState = false;
            Assert.True(race.ConfigureRace(draft.Layout.LapCount, draft.Layout.CheckpointCount));
            track = InGameTrackRuntimeBuilder.Build(draft, race, owner.transform);
            var sample = typeof(InGameTrackRuntimeBuilder).GetMethod("Sample", BindingFlags.Static | BindingFlags.NonPublic);
            var jumps = draft.Layout.Route.Where(p => p.Spec.Id.StartsWith("gap-jump-", StringComparison.Ordinal)).ToArray();
            Assert.That(jumps, Has.Length.EqualTo(2));
            foreach (var p in jumps)
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 At(float u) => (Vector3)sample.Invoke(null, new object[] { p, u });
                var start = At(0f);
                var forward = (At(1f) - start).normalized;
                var right = Vector3.Cross(Vector3.up, forward);
                var pose = new Pose(start - forward * 6f + right * (side * offset) + Vector3.up * .6f,
                    Quaternion.LookRotation(forward));
                var car = PrototypeVehicleFactory.Create(pose, VehicleFamilyCatalog.DefaultId);
                car.transform.SetParent(owner.transform, true);
                var driver = car.GetComponent<VehicleController>();
                var body = car.GetComponent<Rigidbody>();
                var wheels = car.GetComponentsInChildren<WheelCollider>();
                for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
                driver.SetInputEnabled(true);
                driver.SetCombatBoost(true);
                body.linearVelocity = forward * (75f / 3.6f);
                bool airborne = false, landed = false;
                for (int i = 0; i < 160; i++)
                {
                    var delta = body.position - start;
                    float station = Vector3.Dot(delta, forward);
                    Assert.Less(Mathf.Abs(Vector3.Dot(delta, right)), p.EntryWidth / 2, $"Escape at {p.PieceId}");
                    Assert.Greater(delta.y, 0f, $"Fell below the deck at {p.PieceId}");
                    if (station > lip && station < receiver && wheels.All(w => !w.isGrounded)) airborne = true;
                    if (station > receiver && wheels.Count(w => w.isGrounded) >= 2)
                    {
                        Assert.Less(station, descent, "Car reached the next slope before settling");
                        landed = true;
                        break;
                    }
                    driver.ThrottleInput = 1f;
                    driver.SteerInput = station < 6f ? side * .15f : 0f;
                    yield return new WaitForFixedUpdate();
                }
                Assert.True(airborne && landed, $"Jump {p.PieceId} side {side}");
                Object.Destroy(car);
                yield return null;
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            track?.Dispose();
            track = null;
            if (owner) Object.Destroy(owner);
            yield return null;
        }
    }
}
#endif
