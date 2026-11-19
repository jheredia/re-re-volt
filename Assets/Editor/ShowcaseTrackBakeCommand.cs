using System;
using System.Collections.Generic;
using AI;
using Core;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Builds two editable showcase scenes through the existing track authoring contract.</summary>
public static class ShowcaseTrackBakeCommand
{
    private const int SamplesPerLeg = 16;
    private const float RoadWidth = 9f;
    private const float TextureRepeatMetres = 8f;
    private const string GardenId = "glasshouse-rooftop";
    private const string FreightId = "canal-freight-yard";
    private const string Revision = "showcase-v1";

    private static readonly Vector2[] GardenRoute =
    {
        new(-24, -8), new(-24, 15), new(-13, 28), new(7, 29), new(24, 19),
        new(21, 4), new(29, -8), new(16, -24), new(-6, -29), new(-24, -24)
    };

    private static readonly Vector2[] FreightRoute =
    {
        new(-32, -7), new(-32, 20), new(-18, 29), new(3, 27), new(26, 27),
        new(37, 11), new(38, -9), new(27, -24), new(4, -21), new(-14, -31), new(-32, -25)
    };

    public static void BakeBoth()
    {
        if (!Application.isBatchMode)
            throw new InvalidOperationException("Bake the showcase tracks in an isolated batch project.");

        var created = new List<string>(2);
        try
        {
            Bake(false);
            Bake(true);
        }
        catch
        {
            foreach (string folder in created) AssetDatabase.DeleteAsset(folder);
            throw;
        }

        void Bake(bool freight)
        {
            string id = freight ? FreightId : GardenId;
            EditorSceneManager.OpenScene("Assets/Scenes/FrontEnd.unity", OpenSceneMode.Single);
            var definition = new TrackDefinition(id, freight ? "Canal Freight Yard" : "Glasshouse Rooftop",
                freight ? "Dockside straights and a loading ramp" : "Garden sweepers and a rooftop jump",
                freight ? "Ribbed steel and concrete" : "Terracotta and planted rooftops", 3,
                (freight ? FreightRoute : GardenRoute).Length, null, contentRevision: Revision);
            string path = Stage9CGeneratedTrackBakeCommand.Bake(definition,
                (race, _, _) => Build(race, id, freight));
            created.Add(SceneTrackManifest.SceneFolder + "/" + id);
            Debug.Log("[ShowcaseTracks] Saved " + path);
        }
    }

    private static Course Build(RaceManager race, string id, bool freight)
    {
        var course = new Course(id);
        try
        {
            Vector2[] route = freight ? FreightRoute : GardenRoute;
            Vector3[] points = SampleRoute(route, freight);
            float[] distance = MeasureRoute(points);
            Color chalk = freight ? new Color(.98f, .79f, .26f) : new Color(1f, .91f, .73f);
            Color edge = freight ? new Color(.93f, .38f, .10f) : new Color(.79f, .25f, .14f);
            Material road = course.Swatch("Road surface", Color.white, freight ? .28f : .14f);
            road.mainTexture = CreateTexture(id, "Road", freight, false);
            Material floor = course.Swatch("Venue flooring", Color.white, .18f);
            floor.mainTexture = CreateTexture(id, "Floor", freight, true);
            floor.mainTextureScale = new Vector2(12, 11);
            Material line = course.Swatch("Painted road edge", chalk);
            Material curbs = course.Swatch("Corner curb", edge);
            Material dark = course.Swatch("Dark trim", new Color(.10f, .14f, .17f));

            course.Box(course.Root.transform, "Venue floor", new Vector3(0, -.52f, 0),
                new Vector3(115, .5f, 110), floor, true);
            course.Ribbon("Road", points, distance, -RoadWidth * .5f, RoadWidth * .5f, 0f, road, true,
                freight ? TrackSurfaceKind.Metal : TrackSurfaceKind.CuttingMat);
            for (int side = -1; side <= 1; side += 2)
            {
                float inner = side * (RoadWidth * .5f - .24f);
                float outer = side * (RoadWidth * .5f - .07f);
                course.Ribbon(side < 0 ? "Left edge" : "Right edge", points, distance,
                    Mathf.Min(inner, outer), Mathf.Max(inner, outer), .014f, line, false, default);
                for (int bend = 1; bend < route.Length; bend++)
                {
                    int center = bend * SamplesPerLeg;
                    for (int segment = center - 2; segment < center + 3; segment++)
                    {
                        Vector3 point = Vector3.Lerp(points[segment], points[segment + 1], .5f);
                        Vector3 tangent = points[segment + 1] - points[segment];
                        Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;
                        course.Box(course.Root.transform, "Corner paint",
                            point + right * side * (RoadWidth * .5f - .49f) + Vector3.up * .022f,
                            new Vector3(.35f, .025f, tangent.magnitude * .86f),
                            segment % 2 == 0 ? curbs : line, rotation: Quaternion.LookRotation(tangent));
                    }
                }
            }

            // The first straight has a short launch crest and a broad, continuous landing.
            // Slower cars can follow the surface, while faster cars can leave the crest.
            for (int row = 0; row < 3; row++)
            {
                int sample = 5 + row;
                Vector3 tangent = points[sample + 1] - points[sample];
                for (int side = -1; side <= 1; side += 2)
                    course.Box(course.Root.transform, "Ramp approach marking",
                        points[sample] + Vector3.Cross(Vector3.up, tangent).normalized * (side * 2.9f)
                            + Vector3.up * .028f,
                        new Vector3(1.25f, .018f, .3f), line, rotation: Quaternion.LookRotation(tangent));
            }

            Quaternion startRotation = Quaternion.LookRotation(Direction(points, 0));
            for (int column = 0; column < 12; column++)
            for (int row = 0; row < 2; row++)
            {
                Vector3 offset = new((column - 5.5f) * .64f, .026f, (row - .5f) * .56f);
                course.Box(course.Root.transform, "Start checker", points[0] + startRotation * offset,
                    new Vector3(.64f, .018f, .56f), (column + row) % 2 == 0 ? line : dark,
                    rotation: startRotation);
            }

            Transform[] grid = new Transform[4];
            for (int i = 0; i < grid.Length; i++)
            {
                float behind = 3.15f + i / 2 * 3.2f;
                Vector3 position = PositionAtDistance(points, distance, distance[^1] - behind,
                    out Quaternion rotation);
                position += rotation * Vector3.right * (i % 2 == 0 ? -1.42f : 1.42f);
                grid[i] = course.Node("Grid " + (i + 1), position + Vector3.up * .62f, rotation);
                course.Box(course.Root.transform, "Grid marker", position + Vector3.up * .021f,
                    new Vector3(1.75f, .018f, .13f), line, rotation: rotation);
            }

            var checkpoints = new RaceCheckpoint[route.Length];
            for (int i = 0; i < checkpoints.Length; i++)
            {
                int sample = i * SamplesPerLeg;
                Quaternion rotation = Quaternion.LookRotation(Direction(points, sample));
                Transform recovery = course.Node($"Recovery {i:00}", points[sample], rotation);
                Transform trigger = course.Node($"Checkpoint {i:00}", points[sample] + Vector3.up * 1.7f,
                    rotation);
                BoxCollider volume = trigger.gameObject.AddComponent<BoxCollider>();
                volume.isTrigger = true;
                volume.size = new Vector3(RoadWidth - .22f, 3.8f, 1f);
                checkpoints[i] = trigger.gameObject.AddComponent<RaceCheckpoint>();
                checkpoints[i].Configure(race, i, recovery);

                var guide = new Vector3[SamplesPerLeg + 1];
                for (int j = 0; j < guide.Length; j++)
                {
                    int guideIndex = (sample - SamplesPerLeg + j + points.Length - 1) % (points.Length - 1);
                    guide[j] = points[guideIndex];
                }
                trigger.gameObject.AddComponent<AIBakedRacingLine>().Configure(guide);
            }

            Vector3[] pickups = new Vector3[4];
            for (int i = 0; i < pickups.Length; i++)
            {
                float position = distance[^1] * (.18f + i * .21f);
                pickups[i] = PositionAtDistance(points, distance, position, out Quaternion rotation)
                    + rotation * Vector3.right * (i % 2 == 0 ? -1.25f : 1.25f) + Vector3.up * .76f;
            }

            if (freight) DressFreightYard(course, line, dark);
            else DressRooftop(course, floor, curbs, dark);
            course.Configure(grid, checkpoints, pickups);
            return course;
        }
        catch
        {
            course.Dispose();
            throw;
        }
    }

    private static Vector3[] SampleRoute(Vector2[] route, bool freight)
    {
        var points = new Vector3[route.Length * SamplesPerLeg + 1];
        for (int leg = 0; leg < route.Length; leg++)
        {
            Vector2 from = route[leg];
            Vector2 to = route[(leg + 1) % route.Length];
            Vector2 incoming = (to - route[(leg + route.Length - 1) % route.Length]) * .5f;
            Vector2 outgoing = (route[(leg + 2) % route.Length] - from) * .5f;
            for (int sample = 0; sample < SamplesPerLeg; sample++)
            {
                float t = sample / (float)SamplesPerLeg;
                float square = t * t;
                float cube = square * t;
                Vector2 point = (2 * cube - 3 * square + 1) * from + (cube - 2 * square + t) * incoming
                    + (-2 * cube + 3 * square) * to + (cube - square) * outgoing;
                float height = 0f;
                if (leg == 0)
                {
                    // Round the approach and runout. The change in slope at the crest creates the jump.
                    float ramp = t <= .56f ? Mathf.Clamp01((t - .17f) / .39f)
                        : Mathf.Clamp01((.96f - t) / .40f);
                    height = ramp * ramp * (freight ? 1.35f : 1.1f);
                }
                points[leg * SamplesPerLeg + sample] = new Vector3(point.x, height, point.y);
            }
        }
        points[^1] = points[0];
        return points;
    }

    private static float[] MeasureRoute(Vector3[] points)
    {
        var distances = new float[points.Length];
        for (int i = 1; i < points.Length; i++)
            distances[i] = distances[i - 1] + Vector3.Distance(points[i - 1], points[i]);
        return distances;
    }

    private static Vector3 Direction(Vector3[] points, int index)
    {
        int count = points.Length - 1;
        Vector3 tangent = points[(index + 1) % count] - points[(index + count - 1) % count];
        tangent.y = 0;
        return tangent.normalized;
    }

    private static Vector3 PositionAtDistance(Vector3[] points, float[] distance, float metres, out Quaternion heading)
    {
        int next = 1;
        while (next < distance.Length - 1 && distance[next] < metres) next++;
        heading = Quaternion.LookRotation(Direction(points, next - 1));
        return Vector3.Lerp(points[next - 1], points[next], Mathf.InverseLerp(distance[next - 1], distance[next], metres));
    }

    private static Texture2D CreateTexture(string id, string name, bool freight, bool floor)
    {
        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = name,
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear,
            anisoLevel = 8
        };
        var pixels = new Color32[size * size];
        var random = new System.Random(freight ? 163 : 419);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float noise = (float)random.NextDouble();
            float broad = Mathf.Sin(x * Mathf.PI / 32f) * Mathf.Cos(y * Mathf.PI / 64f);
            Color color;
            if (floor && !freight)
            {
                int row = y / 64;
                int brickX = (x + row * 32) % 64;
                bool mortar = brickX < 2 || y % 64 < 2;
                float brick = Mathf.Sin((x + row * 32) / 64 * 8 + row * 3) * .055f;
                color = mortar ? new Color(.65f, .56f, .46f)
                    : new Color(.62f + brick, .35f + brick, .26f + brick);
            }
            else if (!floor && freight)
            {
                bool seam = y % 64 < 2;
                int stitchX = x % 16;
                int stitchY = (y + (x / 16 % 2) * 8) % 16;
                bool tread = stitchY < 2 && stitchX > 2 && stitchX < 11;
                color = seam ? new Color(.25f, .29f, .30f)
                    : new Color(.38f, .43f, .45f) * (tread ? 1.12f : 1f);
            }
            else if (floor)
            {
                color = x < 2 || y < 2 ? new Color(.43f, .44f, .39f)
                    : new Color(.64f, .62f, .54f);
            }
            else
            {
                // Worn tire lanes provide direction without competing with edge markings.
                float wear = Mathf.Exp(-Mathf.Pow((x - 68) / 24f, 2))
                    + Mathf.Exp(-Mathf.Pow((x - 187) / 24f, 2));
                color = new Color(.27f, .32f, .33f) * (1f - wear * .15f);
            }
            float variation = (noise - .5f) * .105f + broad * .023f;
            pixels[y * size + x] = new Color(color.r + variation, color.g + variation, color.b + variation, 1);
        }
        texture.SetPixels32(pixels);
        texture.Apply(true, false);
        AssetDatabase.CreateAsset(texture, $"{SceneTrackManifest.SceneFolder}/{id}/{name}.asset");
        return texture;
    }

    private static void DressRooftop(Course course, Material tile, Material brick, Material dark)
    {
        Transform root = course.Node("Rooftop garden and city", Vector3.zero, Quaternion.identity);
        Material cream = course.Swatch("Warm painted trim", new Color(.87f, .79f, .59f));
        Material frame = course.Swatch("Greenhouse frame", new Color(.16f, .28f, .22f));
        Material glass = course.Swatch("Greenhouse glazing", new Color(.39f, .69f, .59f), .5f);
        Material leaf = course.Swatch("Broad leaves", new Color(.25f, .47f, .20f));
        Material lightLeaf = course.Swatch("New growth", new Color(.51f, .60f, .23f));
        Material petals = course.Swatch("Garden blooms", new Color(.94f, .44f, .39f));
        Material window = course.Swatch("Skyline windows", new Color(.39f, .51f, .55f), .55f);

        Transform greenhouse = course.Node("Glasshouse", new Vector3(-3, 0, 11), Quaternion.identity, root);
        course.Box(greenhouse, "Tile foundation", new Vector3(0, .08f, 0), new Vector3(13, .65f, 9), tile);
        course.Box(greenhouse, "Green glass", new Vector3(0, 2.13f, 0), new Vector3(11.6f, 3.7f, 7.8f), glass);
        for (int i = -3; i <= 3; i++)
        {
            float x = i * 1.93f;
            for (int side = -1; side <= 1; side += 2)
                course.Box(greenhouse, "Window mullion", new Vector3(x, 2.15f, side * 3.94f),
                    new Vector3(.13f, 3.8f, .16f), frame);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Quaternion tilt = Quaternion.Euler(22f * side, 0, 0);
            course.Box(greenhouse, "Pitched glass roof", new Vector3(0, 4.62f, 2f * side),
                new Vector3(12.7f, .19f, 4.5f), glass, rotation: tilt);
            course.Box(greenhouse, "Eave", new Vector3(0, 3.86f, 4.05f * side),
                new Vector3(12.9f, .19f, .20f), frame);
        }
        course.Box(greenhouse, "Ridge cap", new Vector3(0, 5.41f, 0), new Vector3(13, .21f, .24f), frame);

        for (int i = 0; i < 8; i++)
        {
            float x = (i % 4 - 1.5f) * 4.5f;
            float z = -8f - i / 4 * 7.5f;
            Transform bed = course.Node("Terracotta herb bed", new Vector3(x, 0, z), Quaternion.identity, root);
            course.Box(bed, "Planter", new Vector3(0, .25f, 0), new Vector3(3.4f, 1.05f, 2.2f), brick);
            course.Box(bed, "Soil", new Vector3(0, .8f, 0), new Vector3(3.1f, .08f, 1.9f), dark);
            for (int plant = -1; plant <= 1; plant++)
            {
                Vector3 position = new(plant, 1.16f, .13f * plant);
                course.Prop(bed, "Leaves", position, new Vector3(1.15f, .95f, 1.08f),
                    (i + plant) % 2 == 0 ? leaf : lightLeaf, PrimitiveType.Sphere);
                if (i % 2 == 0)
                    course.Prop(bed, "Bloom", position + Vector3.up * .42f, Vector3.one * .43f,
                        petals, PrimitiveType.Sphere);
            }
        }
        for (int i = 0; i < 11; i++)
        {
            float x = -54f + i * 10.5f;
            float height = 6 + (i * 11 % 13);
            Transform skyline = course.Node("City building", new Vector3(x, 0, 48 + i % 2 * 4f),
                Quaternion.identity, root);
            course.Box(skyline, "Building", new Vector3(0, height * .5f - 3, 0),
                new Vector3(8, height, 6), i % 3 == 0 ? brick : cream);
            for (int storey = 1; storey < height / 2; storey++)
                course.Box(skyline, "Ribbon windows", new Vector3(0, storey * 2 - 3, -3.02f),
                    new Vector3(6.7f, .54f, .10f), window);
        }
        course.Box(root, "Roof parapet", new Vector3(0, .51f, 41.5f), new Vector3(106, 1.65f, .65f), cream);
    }

    private static void DressFreightYard(Course course, Material yellow, Material dark)
    {
        Transform root = course.Node("Canal and cargo terminal", Vector3.zero, Quaternion.identity);
        Material water = course.Swatch("Canal water", new Color(.16f, .43f, .49f), .55f);
        Material ripple = course.Swatch("Canal glints", new Color(.34f, .62f, .65f), .6f);
        Material red = course.Swatch("Oxide red", new Color(.63f, .19f, .12f));
        Material blue = course.Swatch("Shipping blue", new Color(.17f, .35f, .49f));
        Material faded = course.Swatch("Warehouse wall", new Color(.64f, .61f, .49f));
        Material pale = course.Swatch("Cargo markings", new Color(.87f, .80f, .61f));
        course.Box(root, "Canal", new Vector3(57, -.14f, 1), new Vector3(18, .11f, 118), water);
        course.Box(root, "Quay coping", new Vector3(47.5f, .02f, 1), new Vector3(.65f, .34f, 110), pale);
        for (int i = 0; i < 24; i++)
            course.Box(root, "Water glint", new Vector3(49.7f + i * 5 % 16, -.076f, -51 + i * 4.4f),
                new Vector3(1.2f + i % 4, .01f, .075f), ripple);
        course.Box(root, "Barge hull", new Vector3(56, .12f, 13), new Vector3(6, 1.1f, 25), dark);
        course.Box(root, "Barge deck", new Vector3(56, .68f, 13), new Vector3(5.8f, .14f, 24.2f), red);
        course.Box(root, "Barge pilothouse", new Vector3(56, 1.46f, 21), new Vector3(3.8f, 1.65f, 4.0f), pale);

        for (int bay = 0; bay < 4; bay++)
        {
            Vector3 position = new((bay % 2 - .5f) * 12, 0, (bay / 2 - .5f) * 13 - 3);
            Container(position, bay % 2 == 0 ? blue : red);
            if (bay == 0 || bay == 3)
                Container(position + Vector3.up * 2.8f, bay == 0 ? red : blue);
        }

        for (int crane = 0; crane < 2; crane++)
        {
            Transform gantry = course.Node("Quayside crane", new Vector3(44, 0, 15 - crane * 25),
                Quaternion.identity, root);
            course.Box(gantry, "Crane plinth", new Vector3(0, .34f, 0), new Vector3(3.6f, 1f, 4.5f), dark);
            course.Box(gantry, "Crane tower", new Vector3(0, 4.9f, 0), new Vector3(1.25f, 9.4f, 1.25f), yellow);
            course.Box(gantry, "Crane boom", new Vector3(4.5f, 9.2f, 0), new Vector3(12, .66f, .9f), yellow);
            course.Box(gantry, "Lift cable", new Vector3(10, 6.2f, 0), new Vector3(.07f, 5.8f, .07f), dark);
            course.Box(gantry, "Cargo spreader", new Vector3(10, 3.25f, 0), new Vector3(2.6f, .22f, 1.1f), red);
        }
        for (int bay = 0; bay < 4; bay++)
        {
            float x = -32 + bay * 17;
            course.Box(root, "Warehouse bay", new Vector3(x, 3.4f, 43), new Vector3(16.9f, 7, 10), faded);
            course.Box(root, "Loading door", new Vector3(x, 2.35f, 37.96f), new Vector3(7.4f, 4.65f, .11f), dark);
            course.Box(root, "Warehouse roof", new Vector3(x, 7.1f, 43), new Vector3(17, .4f, 11), blue);
        }

        void Container(Vector3 position, Material color)
        {
            Transform cargo = course.Node("Ribbed shipping container", position, Quaternion.identity, root);
            course.Box(cargo, "Shell", new Vector3(0, 1.2f, 0), new Vector3(8, 2.75f, 3.6f), color);
            for (int i = -5; i <= 5; i++)
            for (int side = -1; side <= 1; side += 2)
                course.Box(cargo, "Raised rib", new Vector3(i * .65f, 1.2f, side * 1.84f),
                    new Vector3(.11f, 2.52f, .12f), color);
            for (int door = -1; door <= 1; door += 2)
                course.Box(cargo, "Door latch", new Vector3(4.04f, 1.2f, door * .95f),
                    new Vector3(.10f, 1.95f, .12f), pale);
        }
    }

    private sealed class Course : ITrackRuntime
    {
        private readonly List<Object> transientAssets = new();
        private readonly Shader shader = Shader.Find("Universal Render Pipeline/Lit");

        public Course(string name) => Root = new GameObject(name);

        public GameObject Root { get; private set; }
        public Transform[] Grid { get; private set; }
        public RaceCheckpoint[] Checkpoints { get; private set; }
        public LayerMask DrivableMask => 1 << PrototypeCircuitBuilder.DrivableLayer;
        public IReadOnlyList<Vector3> PickupPositions { get; private set; }

        public void Configure(Transform[] grid, RaceCheckpoint[] checkpoints, Vector3[] pickups)
        {
            Grid = grid;
            Checkpoints = checkpoints;
            PickupPositions = pickups;
        }

        public Material Swatch(string name, Color color, float smoothness = .22f)
        {
            if (shader == null) throw new InvalidOperationException("URP Lit is required to bake track materials.");
            var material = new Material(shader) { name = name, color = color, enableInstancing = true };
            material.SetFloat("_Smoothness", smoothness);
            transientAssets.Add(material);
            return material;
        }

        public Transform Node(string name, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            var node = new GameObject(name).transform;
            node.SetParent(parent != null ? parent : Root.transform, false);
            node.SetLocalPositionAndRotation(position, rotation);
            return node;
        }

        public void Box(Transform parent, string name, Vector3 position, Vector3 scale, Material material,
            bool solid = false, Quaternion? rotation = null)
        {
            Prop(parent, name, position, scale, material, PrimitiveType.Cube, solid, rotation,
                markOccludable: !solid && scale.y > .4f);
        }

        public void Prop(Transform parent, string name, Vector3 position, Vector3 scale, Material material,
            PrimitiveType shape, bool solid = false, Quaternion? rotation = null, bool markOccludable = true)
        {
            GameObject item = GameObject.CreatePrimitive(shape);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.SetLocalPositionAndRotation(position, rotation ?? Quaternion.identity);
            item.transform.localScale = scale;
            item.GetComponent<Renderer>().sharedMaterial = material;
            if (!solid) Object.DestroyImmediate(item.GetComponent<Collider>());
            if (markOccludable)
                item.AddComponent<NearCameraPresentationOccludable>().Configure(NearCameraOcclusionKind.Decoration);
        }

        public void Ribbon(string name, Vector3[] route, float[] distance, float left, float right,
            float elevation, Material material, bool solid, TrackSurfaceKind surface)
        {
            var vertices = new Vector3[route.Length * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(route.Length - 1) * 6];
            for (int i = 0; i < route.Length; i++)
            {
                Vector3 side = Vector3.Cross(Vector3.up, Direction(route, i));
                Vector3 center = route[i] + Vector3.up * elevation;
                vertices[2 * i] = center + side * left;
                vertices[2 * i + 1] = center + side * right;
                float along = distance[i] / TextureRepeatMetres;
                uv[2 * i] = new Vector2(0, along);
                uv[2 * i + 1] = new Vector2(1, along);
                if (i == route.Length - 1) continue;
                int start = 2 * i;
                int offset = 6 * i;
                triangles[offset] = start;
                triangles[offset + 1] = start + 2;
                triangles[offset + 2] = start + 1;
                triangles[offset + 3] = start + 1;
                triangles[offset + 4] = start + 2;
                triangles[offset + 5] = start + 3;
            }
            var mesh = new Mesh { name = name, vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            transientAssets.Add(mesh);
            GameObject ribbon = Node(name, Vector3.zero, Quaternion.identity).gameObject;
            ribbon.AddComponent<MeshFilter>().sharedMesh = mesh;
            ribbon.AddComponent<MeshRenderer>().sharedMaterial = material;
            if (!solid) return;
            ribbon.layer = PrototypeCircuitBuilder.DrivableLayer;
            ribbon.AddComponent<MeshCollider>().sharedMesh = mesh;
            ribbon.AddComponent<TrackSurfaceMarker>().Configure(surface);
        }

        public void Dispose()
        {
            if (Root != null) Object.DestroyImmediate(Root);
            Root = null;
            foreach (Object asset in transientAssets)
                if (asset != null) Object.DestroyImmediate(asset);
            transientAssets.Clear();
        }
    }
}
