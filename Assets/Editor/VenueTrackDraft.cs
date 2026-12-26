using System;
using System.Collections.Generic;
using Core;
using Presentation;
using UnityEditor;
using UnityEngine;
using Vehicle;
using Object = UnityEngine.Object;

/// <summary>Shared geometry and race-anchor authoring for editable venue scenes.</summary>
internal abstract class VenueTrackDraft : ITrackRuntime
{
    protected static readonly Color Cream = new(.94f, .89f, .72f);
    protected static readonly Color Charcoal = new(.17f, .21f, .21f);
    private readonly List<Object> ownedAssets = new();
    private readonly Dictionary<PrimitiveType, Mesh> primitives = new();
    protected readonly List<Vector3> Route = new();
    protected readonly TrackSceneryLibrary Props = new();
    protected readonly Material LightTape;
    protected readonly Material DarkTape;
    private readonly string id;
    public GameObject Root { get; }
    public Transform[] Grid { get; } = new Transform[4];
    public RaceCheckpoint[] Checkpoints { get; }
    public IReadOnlyList<Vector3> PickupPositions { get; protected set; }
    public LayerMask DrivableMask => 1 << PrototypeCircuitBuilder.DrivableLayer;

    protected VenueTrackDraft(TrackDefinition definition)
    {
        id = definition.Id;
        Root = new GameObject(definition.DisplayName);
        Checkpoints = new RaceCheckpoint[definition.OrderedCheckpointCount];
        LightTape = Material("Cream cloth tape", Cream);
        DarkTape = Material("Charcoal cloth tape", Charcoal);
    }

    protected Transform Group(string name, Transform parent = null) =>
        TrackRaceAuthoring.Node(parent != null ? parent : Root.transform, name, Vector3.zero, Quaternion.identity);

    protected void Line(Vector3 end) => TrackRaceAuthoring.Line(Route, end);
    protected void Curve(Vector3 a, Vector3 b, Vector3 end) => TrackRaceAuthoring.Curve(Route, a, b, end);

    protected void AuthorRace(RaceManager race, Vector3 finish, TrackRaceAuthoring.Gate[] gates)
    {
        Quaternion heading = Quaternion.LookRotation(TrackRaceAuthoring.Direction(Route, 0));
        for (int i = 0; i < Grid.Length; i++)
        {
            Vector3 pad = finish + heading * new Vector3(i % 2 == 0 ? -1.5f : 1.5f, 0f, -2.65f * (1 + i / 2));
            Grid[i] = TrackRaceAuthoring.Node(Root.transform, $"Grid {i + 1}", pad + Vector3.up * .58f, heading);
            Box(Root.transform, "Grid tape", pad + Vector3.up * .019f, new Vector3(1.45f, .018f, .13f),
                LightTape, heading);
        }

        float width = gates[^1].Width;
        const int columns = 18;
        for (int i = 0; i < columns; i++)
        for (int row = 0; row < 2; row++)
        {
            Vector3 p = finish + heading * new Vector3((i + .5f) * width / columns - width * .5f,
                .02f, (row - .5f) * .38f);
            Box(Root.transform, "Finish checker", p, new Vector3(width / columns, .018f, .38f),
                (i + row) % 2 == 0 ? LightTape : DarkTape, heading);
        }
        TrackRaceAuthoring.Build(Root.transform, race, Route, gates, Checkpoints, MarkGate);
    }

    protected void MarkGate(Transform parent, float width)
    {
        const int pieces = 7;
        for (int i = 0; i < pieces; i++)
        for (int row = 0; row < 2; row++)
            Box(parent, "Checkpoint stripe", new Vector3((i + .5f) * width / pieces - width * .5f,
                    .03f, row == 0 ? -.18f : .18f),
                new Vector3(width / pieces * .72f, .015f, .105f), LightTape);
    }

    protected void TurnArrow(Transform parent, Vector3 at)
    {
        int index = TrackRaceAuthoring.Nearest(Route, at);
        Quaternion rotation = Quaternion.LookRotation(TrackRaceAuthoring.Direction(Route, index));
        var arrow = TrackRaceAuthoring.Node(parent, "Turn tape", Route[index] + Vector3.up * .03f, rotation);
        Box(arrow, "Tape shaft", Vector3.zero, new Vector3(.13f, .018f, 1.15f), LightTape);
        for (int side = -1; side <= 1; side += 2)
            Box(arrow, "Tape head", new Vector3(side * .19f, 0f, .39f), new Vector3(.13f, .018f, .6f),
                LightTape, Quaternion.Euler(0f, side * -43f, 0f));
    }

    protected GameObject Box(Transform parent, string name, Vector3 position, Vector3 size,
        Material material, Quaternion rotation = default, bool solid = false,
        TrackSurfaceKind drive = TrackSurfaceKind.Unclassified, float grip = 1f) =>
        Piece(parent, name, PrimitiveType.Cube, position, size, material, rotation, solid, drive, grip);

    protected GameObject Piece(Transform parent, string name, PrimitiveType primitive, Vector3 position,
        Vector3 size, Material material, Quaternion rotation = default, bool solid = false,
        TrackSurfaceKind drive = TrackSurfaceKind.Unclassified, float grip = 1f)
    {
        GameObject item = GameObject.CreatePrimitive(primitive);
        item.name = name;
        item.transform.SetParent(parent, false);
        item.transform.SetLocalPositionAndRotation(position, rotation == default ? Quaternion.identity : rotation);
        item.transform.localScale = size;
        item.GetComponent<Renderer>().sharedMaterial = material;
        if (drive != TrackSurfaceKind.Unclassified) SetDrive(item, drive, grip);
        else if (!solid) Object.DestroyImmediate(item.GetComponent<Collider>());
        item.AddComponent<TrackAuthoringVisual>().Configure(solid && drive == TrackSurfaceKind.Unclassified);
        return item;
    }

    protected void Slab(Transform parent, string name, Vector3 a, Vector3 b, Material material,
        TrackSurfaceKind kind, float grip = 1f)
    {
        Vector3 center = (a + b) * .5f + Vector3.down * .16f;
        Box(parent, name, center, new Vector3(Mathf.Abs(a.x - b.x), .32f, Mathf.Abs(a.z - b.z)), material,
            drive: kind, grip: grip);
    }

    private static void SetDrive(GameObject surface, TrackSurfaceKind kind, float grip = 1f)
    {
        surface.layer = PrototypeCircuitBuilder.DrivableLayer;
        surface.AddComponent<TrackSurfaceMarker>().Configure(kind);
        if (!Mathf.Approximately(grip, 1f)) surface.AddComponent<RoadGripSurface>().Configure(grip);
    }

    protected Material Material(string name, Color color, float smoothness = .19f)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, color = color };
        material.enableInstancing = true;
        material.SetFloat("_Smoothness", smoothness);
        ownedAssets.Add(material);
        return material;
    }

    protected Material TiledFloor(string name, Color color, Vector2 repeat, int seed)
    {
        var texture = new Texture2D(128, 128, TextureFormat.RGB24, true)
        {
            name = name, wrapMode = TextureWrapMode.Repeat, anisoLevel = 8
        };
        var random = new System.Random(seed);
        var pixels = new Color32[128 * 128];
        for (int y = 0; y < 128; y++)
        for (int x = 0; x < 128; x++)
        {
            int row = y / 32, col = (x + (row % 2) * 16) / 32;
            bool grout = y % 32 < 2 || (x + (row % 2) * 16) % 32 < 2;
            float tone = 1f + .11f * Mathf.Sin(row * 13f + col * 5f) +
                         ((float)random.NextDouble() - .5f) * .105f;
            pixels[y * 128 + x] = grout ? Color.Lerp(color, Color.black, .30f) : color * tone;
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        AssetDatabase.CreateAsset(texture, $"{SceneTrackManifest.SceneFolder}/{id}/{name}.asset");
        Material result = Material(name, Color.white, .32f);
        result.mainTexture = texture;
        result.mainTextureScale = repeat;
        return result;
    }

    protected void Deck(Transform parent, string name, IReadOnlyList<Vector3> line, float width, Material material,
        TrackSurfaceKind surface)
    {
        var vertices = new Vector3[line.Count * 2];
        var uv = new Vector2[vertices.Length];
        var triangles = new int[(line.Count - 1) * 6];
        float distance = 0f;
        for (int i = 0; i < line.Count; i++)
        {
            if (i > 0) distance += Vector3.Distance(line[i], line[i - 1]);
            Vector3 right = Right(line, i) * (width * .5f);
            vertices[i * 2] = line[i] - right;
            vertices[i * 2 + 1] = line[i] + right;
            uv[i * 2] = new Vector2(0f, distance * .42f);
            uv[i * 2 + 1] = new Vector2(1f, distance * .42f);
            if (i < line.Count - 1) PutQuad(triangles, i * 6, i * 2, i * 2 + 2, i * 2 + 3, i * 2 + 1);
        }
        GameObject deck = MeshObject(parent, name, vertices, triangles, material, true, uv);
        SetDrive(deck, surface);
    }

    protected void Kerbs(Transform parent, IReadOnlyList<Vector3> line, Func<Vector3, float> halfWidth,
        Material material, Func<Vector3, int, bool> opening = null)
    {
        foreach (int side in new[] { -1, 1 })
        {
            var vertices = new Vector3[line.Count * 4];
            var triangles = new List<int>((line.Count - 1) * 18);
            for (int i = 0; i < line.Count; i++)
            {
                Vector3 right = Right(line, i);
                Vector3 middle = line[i] + right * (side * halfWidth(line[i]));
                Vector3 inset = right * .19f;
                vertices[i * 4] = middle - inset;
                vertices[i * 4 + 1] = middle + inset;
                vertices[i * 4 + 2] = middle + inset + Vector3.up * .48f;
                vertices[i * 4 + 3] = middle - inset + Vector3.up * .48f;
                if (i == line.Count - 1 || (opening != null && opening(line[i], side))) continue;
                int a = i * 4, b = a + 4;
                triangles.AddRange(new[]
                {
                    a, b + 3, a + 3, a, b, b + 3,
                    a + 3, b + 2, a + 2, a + 3, b + 3, b + 2,
                    a + 2, b + 1, a + 1, a + 2, b + 2, b + 1
                });
            }
            GameObject kerb = MeshObject(parent, "Continuous taped kerb " + side, vertices,
                triangles.ToArray(), material, true);
            kerb.AddComponent<TrackSurfaceMarker>().Configure(TrackSurfaceKind.Foam);
        }
    }

    protected void RepeatedDetail(Transform parent, string name, Material material,
        IReadOnlyList<Matrix4x4> poses, PrimitiveType shape = PrimitiveType.Cube, bool outline = false)
    {
        if (poses.Count == 0) return;
        if (!primitives.TryGetValue(shape, out Mesh primitive))
        {
            if (shape == PrimitiveType.Sphere)
            {
                // The same low-poly rounded profile serves produce and distant shrub clusters.
                primitive = GardenPropMeshes.Lathe("Lightweight rounded detail", new[]
                {
                    new Vector2(0f, -.5f), new Vector2(.35f, -.35f), new Vector2(.5f, 0f),
                    new Vector2(.35f, .35f), new Vector2(0f, .5f)
                }, 10);
                ownedAssets.Add(primitive);
            }
            else
            {
                GameObject template = GameObject.CreatePrimitive(shape);
                primitive = template.GetComponent<MeshFilter>().sharedMesh;
                Object.DestroyImmediate(template);
            }
            primitives.Add(shape, primitive);
        }
        var instances = new CombineInstance[poses.Count];
        for (int i = 0; i < poses.Count; i++)
            instances[i] = new CombineInstance { mesh = primitive, transform = poses[i] };
        var mesh = new Mesh { name = name };
        mesh.CombineMeshes(instances, true, true);
        ownedAssets.Add(mesh);
        var item = new GameObject(name);
        item.transform.SetParent(parent, false);
        item.AddComponent<MeshFilter>().sharedMesh = mesh;
        item.AddComponent<MeshRenderer>().sharedMaterial = material;
        item.AddComponent<TrackAuthoringVisual>().Configure(outline);
    }

    private GameObject MeshObject(Transform parent, string name, Vector3[] vertices, int[] triangles,
        Material material, bool solid, Vector2[] uv = null)
    {
        var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
        if (uv != null) mesh.uv = uv;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        ownedAssets.Add(mesh);
        var item = new GameObject(name);
        item.transform.SetParent(parent, false);
        item.AddComponent<MeshFilter>().sharedMesh = mesh;
        item.AddComponent<MeshRenderer>().sharedMaterial = material;
        item.AddComponent<TrackAuthoringVisual>().Configure(false);
        if (solid) item.AddComponent<MeshCollider>().sharedMesh = mesh;
        return item;
    }

    private static Vector3 Right(IReadOnlyList<Vector3> line, int index) =>
        Vector3.Cross(Vector3.up, line[Mathf.Min(index + 1, line.Count - 1)] -
                                   line[Mathf.Max(index - 1, 0)]).normalized;

    private static void PutQuad(int[] target, int index, int a, int b, int c, int d)
    {
        target[index] = a; target[index + 1] = b; target[index + 2] = c;
        target[index + 3] = a; target[index + 4] = c; target[index + 5] = d;
    }

    public void Dispose()
    {
        if (Root != null) Object.DestroyImmediate(Root);
        foreach (Object asset in ownedAssets)
            if (asset != null) Object.DestroyImmediate(asset);
    }
}
