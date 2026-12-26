using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.PlayMode
{
    public sealed class InGameTrackOrbitRoadTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        [UnityTest]
        public IEnumerator CustomForkShowsWallCutsBeforePlacementAndSupportsUndo()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            Assert.That(draft.Layout.TryAppend("straight-long", TrackRoadSurface.Standard, out string error), Is.True, error);
            Assert.That(draft.Layout.TryAppend("straight-long", TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(draft.Layout.TrySetWalls(3, TrackRoadWalls.Both), Is.True);
            var owner = new GameObject("Junction preview test");
            var editor = owner.AddComponent<InGameTrackEditorController>();
            var shape = new TrackJunctionShape(25f, 4.25f, 24f);
            Type orbitType = editor.GetType().Assembly.GetType("Presentation.InGameTrackOrbit", true);
            var orbit = (IDisposable)Activator.CreateInstance(orbitType, true);
            try
            {
                Invoke("SetDraft", draft);
                Field("store").SetValue(editor, new InGameTrackDraftStore());
                Field("inspectedPieceIndex").SetValue(editor, 1);
                Field("placementKind").SetValue(editor, Enum.Parse(Field("placementKind").FieldType, "ForkLeft"));
                Field("junctionShape").SetValue(editor, shape);
                Field("placementWalls").SetValue(editor, TrackRoadWalls.Both);
                var args = new object[2];
                Assert.That(Invoke("TryOrbitRoadPreview", args), Is.True, args[1]?.ToString());
                Assert.That(((TrackPiecePlacement)args[0]).Junction, Is.EqualTo(shape));
                Assert.That(((ICollection)Field("junctionWallCuts").GetValue(editor)).Count, Is.GreaterThan(0));
                Assert.That(draft.Layout.Route, Has.Count.EqualTo(3));

                Invoke("PlacePreview");
                Assert.That(draft.Layout.Route[^1].Junction, Is.EqualTo(shape));
                Invoke("Undo");
                Assert.That(((InGameTrackDraft)Field("draft").GetValue(editor)).Layout.Route, Has.Count.EqualTo(3));
                Invoke("Redo");
                var reopened = (InGameTrackDraft)Field("draft").GetValue(editor);
                Assert.That(reopened.Layout.Route[^1].Junction, Is.EqualTo(shape));

                orbitType.GetMethod("Rebuild", PrivateInstance).Invoke(orbit, new object[] { reopened, true });
                var pieces = (GameObject[])orbitType.GetField("roadObjects", PrivateInstance).GetValue(orbit);
                Renderer[] original = pieces[^1].GetComponentsInChildren<Renderer>();
                Field("inspectedPieceIndex").SetValue(editor, pieces.Length - 1);
                Field("reshapingJunctionId").SetValue(editor, reopened.Layout.Route[^1].PieceId);
                Field("junctionShape").SetValue(editor, new TrackJunctionShape(25f, 5f, 24f));
                Assert.That(Invoke("TryOrbitRoadPreview", args), Is.True, args[1]?.ToString());
                orbitType.GetMethod("PreviewRoad", PrivateInstance).Invoke(orbit,
                    new[] { args[0], Field("junctionPreviewDraft").GetValue(editor), Field("junctionWallOpenings").GetValue(editor) });
                Assert.That(original.Any(renderer => renderer.enabled), Is.False);
                orbitType.GetMethod("HideRoadPreview", PrivateInstance).Invoke(orbit, null);
                Assert.That(original.Any(renderer => renderer.enabled), Is.True);
                Assert.That(reopened.Layout.Route[^1].Junction, Is.EqualTo(shape));
            }
            finally
            {
                orbit.Dispose();
                UnityEngine.Object.Destroy(owner);
            }
            yield return null;

            FieldInfo Field(string name) => editor.GetType().GetField(name, PrivateInstance);
            object Invoke(string name, params object[] args) => editor.GetType().GetMethod(name, PrivateInstance).Invoke(editor, args);
        }

        [UnityTest]
        public IEnumerator MapSceneryCanUseBothJumpDecksAndCannotFloatInTheGap()
        {
            var draft = InGameTrackDraft.Create(advanced: true);
            Assert.That(draft.Layout.TryAppend("gap-jump-short", TrackRoadSurface.Standard, out string error),
                Is.True, error);
            var owner = new GameObject("Gap jump scenery test");
            var editor = owner.AddComponent<InGameTrackEditorController>();
            Type editorType = typeof(InGameTrackEditorController);
            try
            {
                editorType.GetMethod("SetDraft", PrivateInstance).Invoke(editor, new object[] { draft });

                ClickAt(27f);
                Assert.That(draft.Props, Is.Empty);
                ClickAt(20f);
                Assert.That(draft.Props, Has.Count.EqualTo(1));
                Assert.That(draft.Props[0].U, Is.LessThan(1f / 3f));

                editorType.GetField("movingProp", PrivateInstance).SetValue(editor, true);
                ClickAt(27f);
                Assert.That(draft.Props[0].U, Is.LessThan(1f / 3f));
                ClickAt(34f);
                Assert.That(draft.Props, Has.Count.EqualTo(1));
                Assert.That(draft.Props[0].U, Is.GreaterThan(2f / 3f));
            }
            finally { UnityEngine.Object.Destroy(owner); }
            yield return null;

            void ClickAt(float x) => editorType.GetMethod("PlacePropOnMap", PrivateInstance)
                .Invoke(editor, new object[] { new Vector2(x, 0f), 0f, 0f, InGameTrackRuntimeBuilder.CellSize });
        }

        [UnityTest]
        public IEnumerator StackedSocketsHaveDistinctTargetsAndExtendTheSelectedDeck()
        {
            var draft = InGameTrackDraft.Create(advanced: true, roadWidth: 7f);
            InGameTrackLayout layout = draft.Layout;
            Assert.That(layout.TryAppend("straight-long", TrackRoadSurface.Standard, out string error), Is.True, error);
            Assert.That(layout.TryFork(2, true, 4f, TrackRoadSurface.Standard, out error), Is.True, error);
            string upper = layout.ActiveBranchId;
            foreach (string id in new[] { "ramp-up", "s-bend-right", "s-bend-right", "s-bend-right" })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TrySelectBranch(InGameTrackLayout.MainBranchId), Is.True);
            foreach (string id in new[] { "straight-long", "straight-long", "straight-long", "straight-long", "straight-short" })
                Assert.That(layout.TryAppend(id, TrackRoadSurface.Standard, out error), Is.True, error);
            Assert.That(layout.TryGetOpenEnd(upper, out TrackSocket high), Is.True);
            Assert.That(layout.TryGetOpenEnd(InGameTrackLayout.MainBranchId, out TrackSocket low), Is.True);
            Assert.That(high.Level, Is.GreaterThan(low.Level));
            Assert.That(high.GridX, Is.EqualTo(low.GridX));
            Assert.That(high.GridZ, Is.EqualTo(low.GridZ));

            Type editorType = typeof(InGameTrackEditorController);
            Type orbitType = editorType.Assembly.GetType("Presentation.InGameTrackOrbit", true);
            var editorObject = new GameObject("3D building test");
            var orbit = (IDisposable)Activator.CreateInstance(orbitType, true);
            try
            {
                orbitType.GetMethod("Rebuild", PrivateInstance).Invoke(orbit, new object[] { draft, true });
                var model = (GameObject)orbitType.GetField("model", PrivateInstance).GetValue(orbit);
                var camera = (Camera)orbitType.GetField("camera", PrivateInstance).GetValue(orbit);
                camera.transform.SetPositionAndRotation(model.transform.position +
                    new Vector3(high.GridX * InGameTrackRuntimeBuilder.CellSize, 80f,
                        high.GridZ * InGameTrackRuntimeBuilder.CellSize), Quaternion.Euler(90f, 0f, 0f));

                object[] all = Sockets(null);
                Assert.That(all, Has.Length.EqualTo(2));
                Assert.That(Vector2.Distance(Field<Vector2>(all[0], "Point"), Field<Vector2>(all[1], "Point")),
                    Is.LessThan(.02f));
                Assert.That(Field<Rect>(all[0], "Button").Overlaps(Field<Rect>(all[1], "Button")), Is.False);
                Assert.That(Field<string>(Sockets(low.Level).Single(), "BranchId"), Is.EqualTo(InGameTrackLayout.MainBranchId));
                object marker = Sockets(high.Level).Single();
                Assert.That(Field<string>(marker, "BranchId"), Is.EqualTo(upper));

                var editor = editorObject.AddComponent<InGameTrackEditorController>();
                editorType.GetMethod("SetDraft", PrivateInstance).Invoke(editor, new object[] { draft });
                editorType.GetField("orbit", PrivateInstance).SetValue(editor, orbit);
                editorType.GetField("store", PrivateInstance).SetValue(editor, new InGameTrackDraftStore());
                editorType.GetField("selectedPieceId", PrivateInstance).SetValue(editor, "ramp-up");
                editorType.GetMethod("SetMapLevel", PrivateInstance).Invoke(editor, new object[] { high.Level });
                editorType.GetMethod("SelectOrbitSocket", PrivateInstance).Invoke(editor, new[] { marker });
                Assert.That(layout.ActiveBranchId, Is.EqualTo(upper));
                int count = layout.Route.Count;
                var arguments = new object[2];
                Assert.That(editorType.GetMethod("TryOrbitRoadPreview", PrivateInstance).Invoke(editor, arguments),
                    Is.True, arguments[1]?.ToString());
                var preview = (TrackPiecePlacement)arguments[0];
                Assert.That(preview.Entry, Is.EqualTo(high));
                Assert.That(preview.Exit.Level, Is.EqualTo(high.Level + 1));
                Assert.That(layout.Route, Has.Count.EqualTo(count));

                editorType.GetMethod("PlacePreview", PrivateInstance).Invoke(editor, null);
                Assert.That(layout.Route, Has.Count.EqualTo(count + 1));
                Assert.That(layout.Route[^1].BranchId, Is.EqualTo(upper));
                Assert.That(layout.Route[^1].Entry, Is.EqualTo(high));
                Assert.That(layout.TryGetOpenEnd(InGameTrackLayout.MainBranchId, out TrackSocket untouched), Is.True);
                Assert.That(untouched, Is.EqualTo(low));
                FieldInfo filter = editorType.GetField("mapLevel", PrivateInstance);
                Assert.That(filter.GetValue(editor), Is.EqualTo(high.Level + 1));
                editorType.GetMethod("Undo", PrivateInstance).Invoke(editor, null);
                Assert.That(filter.GetValue(editor), Is.EqualTo(high.Level));
                editorType.GetMethod("Redo", PrivateInstance).Invoke(editor, null);
                Assert.That(filter.GetValue(editor), Is.EqualTo(high.Level + 1));
            }
            finally
            {
                orbit.Dispose();
                UnityEngine.Object.Destroy(editorObject);
            }
            yield return null;

            object[] Sockets(int? level) => ((IEnumerable)orbitType.GetMethod("LayoutOpenSockets", PrivateInstance)
                .Invoke(orbit, new object[] { new Rect(0f, 0f, 473f, 246f), level })).Cast<object>().ToArray();
        }

        private static T Field<T>(object marker, string name) =>
            (T)marker.GetType().GetField(name, PrivateInstance).GetValue(marker);
    }
}
