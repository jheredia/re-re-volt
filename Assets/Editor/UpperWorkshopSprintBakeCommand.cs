using System;
using System.IO;
using System.Linq;
using AI;
using Core;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Vehicle;

public static class UpperWorkshopSprintBakeCommand
{
    private const string TrackId = "upper-workshop-sprint";
    internal const string ContentRevision = "upper-workshop-conveyor-v1";
    private const string LayoutFile = "docs/examples/7dccd51c7fd64d13b3e4b3810c426f7a.json";
    private const float CrossingSlope = -.92f;
    private const float StripThickness = .22f;

    [MenuItem("Tools/ReReVolt/Tracks/Bake Upper Workshop Sprint")]
    public static void Bake()
    {
        if (Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
            EditorSceneManager.OpenScene("Assets/Scenes/FrontEnd.unity");
        string path = InGameTrackSceneBakeCommand.BakeFile(Path.GetFullPath(LayoutFile), TrackId, ContentRevision,
            "ELEVATED WORKSHOP SPRINT WITH A CROSSOVER JUMP", root =>
            {
                AuthorJump(root);
                AuthorConveyor(root);
            });
        Debug.Log("Upper Workshop Sprint scene baked at " + path);
    }

    private static void AuthorJump(TrackAuthoringRoot root)
    {
        TrackAuthoringRoadPiece[] pieces = root.GetComponentsInChildren<TrackAuthoringRoadPiece>();
        TrackAuthoringRoadPiece approach = Find(4);
        TrackAuthoringRoadPiece launch = Find(5);
        TrackAuthoringRoadPiece gap = Find(6);
        TrackAuthoringRoadPiece exit = Find(13);
        TrackAuthoringRoadPiece Find(int id) => pieces.Single(piece => piece.PieceId == id);

        var start = approach.Entry.position;
        var runway = new Vector3(66f, 8.10f, 13.76f);
        var lip = new Vector3(74f, 9.80f, 6.40f);
        var landing = new Vector3(83.5f, 5.85f, lip.z + (83.5f - lip.x) * CrossingSlope);
        var landingTurn = new Vector3(90f, 5.19f, lip.z + (90f - lip.x) * CrossingSlope);
        Vector3 merge = exit.Exit.position;

        Material road = launch.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        var paint = new Material(road) { name = "Shortcut safety stripe" };
        paint.SetColor("_BaseColor", new Color(1f, .67f, .14f));
        paint.SetColor("_Color", new Color(1f, .67f, .14f));

        Vector3[] approachLine = Curve(start, runway, new(1f, .18f, 0f), new(1f, .02f, CrossingSlope));
        Vector3[] takeoffLine = Curve(runway, lip, new(1f, .02f, CrossingSlope), new(1f, .72f, CrossingSlope));
        var flightLine = new Vector3[21];
        for (int i = 0; i < flightLine.Length; i++)
            flightLine[i] = Vector3.Lerp(lip, landing, i / (float)(flightLine.Length - 1));
        Vector3[] landingLine = Curve(landing, landingTurn, new(1f, -.16f, CrossingSlope),
            new(1f, -.10f, CrossingSlope));
        Vector3[] exitLine = Curve(landingTurn, merge, new(1f, -.10f, CrossingSlope), Vector3.right, 32);
        Vector3[] returnLine = landingLine.Concat(exitLine.Skip(1)).ToArray();

        var course = root.GetComponent<AIBranchCourse>();
        var progress = root.GetComponent<TrackProgressGuide>();
        Rebuild(approach, "004 Uphill shortcut approach", approachLine, 4f, 5.4f);
        Rebuild(launch, "005 Takeoff ramp", takeoffLine, 5.4f, 5.4f);
        Rebuild(gap, "006 Air gap across main road", flightLine, 7f, 8f, true);
        Rebuild(exit, "013 Landing ramp and merge", returnLine, 6.6f, 7f);

        // Give the wide line room to swing around the workshop floor on either side of the crossover.
        // The gap crosses between these bends, and both approaches still share piece 12 and its split.
        foreach (int id in new[] { 8, 9, 10, 11 })
        {
            TrackAuthoringRoadPiece turn = Find(id);
            Vector3 begin = turn.Entry.position;
            Vector3 end = turn.Exit.position;
            if (id == 8) end.z -= 12f;
            if (id == 9) begin.z -= 12f;
            if (id == 10) end.z += 12f;
            if (id == 11) begin.z += 12f;
            Vector3[] mainLine = Curve(begin, end, Vector3.right, Vector3.right, 32);
            Rebuild(turn, $"{id:D3} Wide road bend", mainLine, 7f, 7f);
            MovePickupPads(mainLine);
        }
        RaceCheckpoint afterMerge = root.GetComponentsInChildren<RaceCheckpoint>()
            .Single(gate => gate.CheckpointIndex == 1);
        if (!course.RebuildMainLine(1, afterMerge.GetComponent<AIBakedRacingLine>()))
            throw new InvalidOperationException("The new wide road needs a complete main racing line.");

        Transform takeoff = Marker(launch.transform, "Takeoff", lip, new Vector3(1f, .72f, CrossingSlope));
        Transform touchdown = Marker(exit.transform, "Landing", landing, new Vector3(1f, -.16f, CrossingSlope));
        course.ConfigureJumps(new[] { new AIBranchCourse.Jump(3, 6, takeoff, touchdown, 32f, 48f) });
        AddStripe(launch.transform, takeoffLine[^3], takeoffLine[^1], 5.4f, paint, "Takeoff stripe");
        AddStripe(exit.transform, landingLine[0], landingLine[2], 6.6f, paint, "Landing stripe");
        AuthorReplayShots(root);

        void MovePickupPads(Vector3[] line)
        {
            foreach (TrackAuthoringAnchor anchor in root.GetComponentsInChildren<TrackAuthoringAnchor>())
            {
                if (anchor.Kind != TrackAnchorKind.Pickup) continue;
                float x = anchor.transform.position.x;
                if (x <= line[0].x || x >= line[^1].x) continue;
                int sample = Array.FindIndex(line, point => point.x >= x);
                float t = Mathf.InverseLerp(line[sample - 1].x, line[sample].x, x);
                Vector3 before = anchor.transform.position;
                float delta = Mathf.Lerp(line[sample - 1].z, line[sample].z, t) - before.z;
                anchor.transform.position += Vector3.forward * delta;
                Transform pad = root.transform.Find("PickupPad_" + (anchor.Index + 1));
                if (pad != null) pad.position += Vector3.forward * delta;
            }
        }

        void Rebuild(TrackAuthoringRoadPiece piece, string name, Vector3[] line, float startWidth,
            float endWidth, bool airborne = false)
        {
            foreach (MeshFilter filter in piece.GetComponentsInChildren<MeshFilter>())
                UnityEngine.Object.DestroyImmediate(filter.gameObject);
            piece.name = name;
            piece.Entry.SetPositionAndRotation(line[0], Quaternion.LookRotation(line[1] - line[0], Vector3.up));
            piece.Exit.SetPositionAndRotation(line[^1], Quaternion.LookRotation(line[^1] - line[^2], Vector3.up));
            piece.Configure(piece.PieceId, piece.BranchId, piece.KitId, piece.Entry, piece.Exit, startWidth, endWidth);
            if (!airborne) AddStrip(piece.transform, "Deck", line, startWidth, endWidth, road, true);
            Vector3[] rootLocal = Array.ConvertAll(line, root.transform.InverseTransformPoint);
            course.SetRoadLine(piece.PieceId, rootLocal);
            progress.SetRoadGeometry(piece.PieceId, rootLocal, startWidth, endWidth, airborne ? 5f : 0f);
        }
    }

    internal static void AuthorReplayShots(TrackAuthoringRoot root)
    {
        var group = new GameObject("Trackside Replay Cameras");
        group.transform.SetParent(root.transform, false);
        var replay = group.AddComponent<TracksideReplay>();
        replay.Configure(new[]
        {
            Shot("Fork", new Vector3(40f, 9f, -8.5f), new Vector3(32f, 4.5f, 3f),
                new Vector3(20f, 5f, 16f), 48f),
            Shot("Jump", new Vector3(72f, 16f, -12f), new Vector3(76.5f, 10.3f, 4f),
                new Vector3(15f, 6.6f, 18f), 49f),
            Shot("Landing", new Vector3(97f, 8.5f, -14f), new Vector3(88.5f, 7f, -7.5f),
                new Vector3(13f, 4.8f, 12f), 43f),
            Shot("Finish", new Vector3(147f, 7f, -8.7f), new Vector3(139.5f, 4.4f, 1f),
                new Vector3(17f, 5f, 14f), 44f)
        });

        TracksideReplay.Shot Shot(string label, Vector3 position, Vector3 center, Vector3 size, float fieldOfView)
        {
            Transform camera = Marker(group.transform, label, group.transform.TransformPoint(position),
                group.transform.TransformDirection(center - position));
            return new TracksideReplay.Shot(camera, new Bounds(center, size), fieldOfView);
        }
    }

    internal static TrackConveyor AuthorConveyor(TrackAuthoringRoot root)
    {
        TrackAuthoringRoadPiece straight = root.GetComponentsInChildren<TrackAuthoringRoadPiece>()
            .Single(piece => piece.PieceId == 14);
        var belt = new GameObject("Workshop conveyor");
        belt.transform.SetParent(straight.transform, false);
        Vector3 forward = (straight.Exit.position - straight.Entry.position).normalized;
        Vector3 deck = straight.Entry.position + forward * 4.8f + Vector3.up * (StripThickness * .5f);
        belt.transform.SetPositionAndRotation(deck, Quaternion.LookRotation(forward, Vector3.up));
        var trigger = belt.AddComponent<BoxCollider>();
        trigger.center = new Vector3(0f, .62f, 0f);
        trigger.size = new Vector3(6.9f, 1.4f, 7.2f);

        Material source = straight.GetComponentInChildren<MeshRenderer>().sharedMaterial;
        Material rubber = Paint("Conveyor rubber", new Color(.075f, .105f, .115f));
        Material yellow = Paint("Conveyor safety yellow", new Color(1f, .68f, .14f));
        Plate(belt.transform, "Rubber belt", new Vector3(0f, .014f, 0f), new Vector3(6.85f, .026f, 7.2f), rubber);
        foreach (float side in new[] { -3.32f, 3.32f })
            Plate(belt.transform, "Edge stripe", new Vector3(side, .033f, 0f),
                new Vector3(.16f, .016f, 7.2f), yellow);

        var arrows = new GameObject("Moving direction chevrons").transform;
        arrows.SetParent(belt.transform, false);
        foreach (float z in new[] { -3f, -1.4f, .2f, 1.8f })
        {
            Plate(arrows, "Chevron left", new Vector3(-.43f, .042f, z),
                new Vector3(1.02f, .016f, .16f), yellow).localRotation = Quaternion.Euler(0f, -30f, 0f);
            Plate(arrows, "Chevron right", new Vector3(.43f, .042f, z),
                new Vector3(1.02f, .016f, .16f), yellow).localRotation = Quaternion.Euler(0f, 30f, 0f);
        }
        TrackConveyor conveyor = belt.AddComponent<TrackConveyor>();
        conveyor.Configure(arrows);
        return conveyor;

        Material Paint(string label, Color color)
        {
            var paint = new Material(source) { name = label };
            paint.SetColor("_BaseColor", color);
            paint.SetColor("_Color", color);
            return paint;
        }

        Transform Plate(Transform parent, string label, Vector3 position, Vector3 size, Material material)
        {
            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(plate.GetComponent<BoxCollider>());
            plate.name = label;
            plate.transform.SetParent(parent, false);
            plate.transform.localPosition = position;
            plate.transform.localScale = size;
            plate.GetComponent<MeshRenderer>().sharedMaterial = material;
            plate.AddComponent<TrackAuthoringVisual>().Configure(false, true);
            return plate.transform;
        }
    }

    private static Vector3[] Curve(Vector3 start, Vector3 end, Vector3 firstSlope, Vector3 lastSlope, int samples = 20)
    {
        float length = end.x - start.x;
        Vector3 p1 = start + firstSlope * (length / 3f);
        Vector3 p2 = end - lastSlope * (length / 3f);
        var curve = new Vector3[samples + 1];
        for (int i = 0; i <= samples; i++)
        {
            float t = i / (float)samples;
            float s = 1f - t;
            curve[i] = s * s * s * start + 3f * s * s * t * p1 + 3f * s * t * t * p2 + t * t * t * end;
        }
        return curve;
    }

    private static Transform Marker(Transform parent, string label, Vector3 position, Vector3 direction)
    {
        var marker = new GameObject(label).transform;
        marker.SetParent(parent, false);
        marker.SetPositionAndRotation(position, Quaternion.LookRotation(direction, Vector3.up));
        return marker;
    }

    private static void AddStripe(Transform parent, Vector3 start, Vector3 end, float width, Material paint, string label)
    {
        Vector3 offset = Vector3.up * (StripThickness * .5f + .015f);
        AddStrip(parent, label, new[] { start + offset, end + offset }, width, width, paint, false);
    }

    private static void AddStrip(Transform parent, string name, Vector3[] line, float startWidth,
        float endWidth, Material material, bool driveable)
    {
        var strip = new GameObject(name);
        strip.transform.SetParent(parent, false);
        var vertices = new Vector3[line.Length * 2];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[(line.Length - 1) * 6];
        for (int i = 0; i < line.Length; i++)
        {
            Vector3 tangent = line[Mathf.Min(i + 1, line.Length - 1)] - line[Mathf.Max(0, i - 1)];
            Vector3 halfWidth = Vector3.Cross(Vector3.up, tangent).normalized *
                (Mathf.Lerp(startWidth, endWidth, i / (float)(line.Length - 1)) * .5f);
            Vector3 center = line[i] + Vector3.up * (driveable ? StripThickness * .5f : 0f);
            vertices[2 * i] = strip.transform.InverseTransformPoint(center - halfWidth);
            vertices[2 * i + 1] = strip.transform.InverseTransformPoint(center + halfWidth);
            uv[2 * i] = new Vector2(0f, i / (float)(line.Length - 1));
            uv[2 * i + 1] = new Vector2(1f, i / (float)(line.Length - 1));
            if (i == line.Length - 1) continue;
            int vertex = i * 2;
            int triangle = i * 6;
            triangles[triangle] = vertex;
            triangles[triangle + 1] = vertex + 2;
            triangles[triangle + 2] = vertex + 1;
            triangles[triangle + 3] = vertex + 1;
            triangles[triangle + 4] = vertex + 2;
            triangles[triangle + 5] = vertex + 3;
        }
        var mesh = new Mesh { name = parent.name + " " + name, vertices = vertices, uv = uv, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        strip.AddComponent<MeshFilter>().sharedMesh = mesh;
        strip.AddComponent<MeshRenderer>().sharedMaterial = material;
        if (!driveable) return;
        strip.layer = InGameTrackRuntimeBuilder.DrivableLayer;
        strip.AddComponent<MeshCollider>().sharedMesh = mesh;
        strip.AddComponent<TrackSurfaceMarker>().Configure(TrackSurfaceKind.CuttingMat);
    }
}
