using System;
using System.Collections.Generic;
using AI;
using Core;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Authors the approved rooftop layout. The saved scene is the editable race asset.</summary>
public static partial class GlasshouseRooftopAuthoring
{
    private const string Id = TrackCatalog.GlasshouseRooftopId;
    private const float RoofHeight = 4.1f;
    private const float ClimbHeight = 1.05f;
    private const float LaneWidth = 6.6f;
    private const float RaisedDeckWidth = LaneWidth + .54f;
    private const float PassingLeftEdge = -15.35f;
    private const float PassingRightEdge = -26.28f;
    private const int CheckpointCount = 10;

    public static void BakeDraft()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/FrontEnd.unity", OpenSceneMode.Single);
        var definition = new TrackDefinition(Id, "Glasshouse Rooftop", "Outdoor hairpin and roof drop",
            "Terracotta and box ramps", 3, CheckpointCount, null, contentRevision: "rooftop-v7");
        string path = Stage9CGeneratedTrackBakeCommand.Bake(definition, (race, _, _) => new Draft(race));
        Debug.Log("[Glasshouse] Saved " + path);
    }

    private static Vector3 P(float x, float z, float y = 0f) => new(x, y, z);

    private sealed partial class Draft : ITrackRuntime
    {
        private readonly List<Object> transientAssets = new();
        private readonly List<Vector3> route = new();
        private readonly Material tile, wood, slate, green, cream, glass, charcoal, flower;
        private readonly TrackSceneryLibrary props;
        private readonly GardenDetailLibrary details;

        public GameObject Root { get; }
        public Transform[] Grid { get; } = new Transform[4];
        public RaceCheckpoint[] Checkpoints { get; } = new RaceCheckpoint[CheckpointCount];
        public IReadOnlyList<Vector3> PickupPositions { get; }
        public LayerMask DrivableMask => 1 << PrototypeCircuitBuilder.DrivableLayer;

        internal Draft(RaceManager race)
        {
            Root = new GameObject("Glasshouse rooftop");
            try
            {
                props = new TrackSceneryLibrary();
                details = new GardenDetailLibrary();
                tile = Mat("Terracotta terrace", Color.white);
                tile.mainTexture = FloorTexture(out Texture2D relief);
                tile.mainTextureScale = new Vector2(19, 11);
                tile.SetTexture("_BumpMap", relief);
                tile.SetFloat("_BumpScale", .45f);
                tile.EnableKeyword("_NORMALMAP");
                wood = Mat("Weathered plywood", new Color(.63f, .42f, .23f));
                slate = Mat("Seamed roof membrane", new Color(.24f, .31f, .31f));
                green = Mat("Green painted joinery", new Color(.21f, .34f, .25f));
                cream = Mat("Ivory tape and masonry", new Color(.97f, .90f, .69f));
                charcoal = Mat("Charcoal", new Color(.11f, .15f, .14f));
                flower = Mat("Pale purple flowers", new Color(.63f, .40f, .71f));
                glass = Mat("Old horticultural glass", new Color(.76f, .88f, .83f, .62f));
                glass.mainTexture = GlassTexture();
                glass.SetFloat("_Smoothness", .88f);
                SetTranslucent(glass);

                BuildVenue();
                BuildCourse();
                PickupPositions = new[] { P(11, -19, .75f), P(11, -3.7f, .75f),
                    P(-33, 3, .75f), P(-8.8f, 5, RoofHeight + .75f) };
                AuthorRace(race);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void BuildVenue()
        {
            Transform terrace = Group("Terrace and parapets");
            Box(terrace, "Terracotta terrace", P(1, 0, -.28f), new Vector3(86, .56f, 54), tile,
                drive: TrackSurfaceKind.CuttingMat);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(terrace, "Stone parapet", P(1, side * 26.7f, .48f),
                    new Vector3(86, 1.56f, .65f), cream, true);
                Box(terrace, "Stone parapet", P(1 + side * 42.7f, 0, .48f),
                    new Vector3(.65f, 1.56f, 54), cream, true);
                Box(terrace, "Continuous parapet base flashing", P(1, side * 26.7f, .027f),
                    new Vector3(85.98f, .064f, .70f), slate);
                Box(terrace, "Continuous parapet base flashing", P(1 + side * 42.7f, 0, .030f),
                    new Vector3(.70f, .070f, 53.98f), slate);
                Box(terrace, "Parapet cap", P(1, side * 26.7f, 1.29f),
                    new Vector3(86, .15f, .85f), slate);
                Box(terrace, "Parapet cap", P(1 + side * 42.7f, 0, 1.29f),
                    new Vector3(.85f, .15f, 54), slate);
            }
            DressParapetVines(terrace);

            Transform greenhouse = Group("Glasshouse and open service doors");
            const float westDoor = -2.45f;
            const float eastDoor = 21f;
            const float length = eastDoor - westDoor;
            const float center = (eastDoor + westDoor) * .5f;
            Material interiorPaving = Mat("Fired clay greenhouse paving", new Color(1f, .83f, .68f));
            interiorPaving.mainTexture = tile.mainTexture;
            interiorPaving.mainTextureScale = new Vector2(length / 4.45f, 13f / 4.45f);
            Box(greenhouse, "Interior clay floor", P(center, -2, .012f),
                new Vector3(length, .024f, 13), interiorPaving);
            for (int side = -1; side <= 1; side += 2)
            {
                float z = -2 + 6.5f * side;
                Box(greenhouse, "Low masonry sill", P(center, z, .27f), new Vector3(length, .54f, .4f), cream, true);
                Box(greenhouse, "Tinted wall glazing", P(center, z, 2.22f),
                    new Vector3(length - .1f, 3.4f, .08f), glass);
                Box(greenhouse, "Eave beam", P(center, z, 3.92f), new Vector3(length + .1f, .18f, .2f), green);
                Box(greenhouse, "Roof glass", P(center, -2 + 3.22f * side, 4.91f),
                    new Vector3(length + .1f, .10f, 6.86f), glass, rotation: Quaternion.Euler(17 * side, 0, 0));
                for (int i = 0; i <= 7; i++)
                {
                    float x = westDoor + i * length / 7;
                    Box(greenhouse, "Window mullion", P(x, z, 2.15f),
                        new Vector3(.14f, 3.8f, .23f), green);
                    Box(greenhouse, "Roof rib", P(x, -2 + 3.22f * side, 4.94f),
                        new Vector3(.13f, .16f, 6.9f), green, rotation: Quaternion.Euler(17 * side, 0, 0));
                }
            }
            Box(greenhouse, "Ridge", P(center, -2, 5.92f), new Vector3(length + .15f, .16f, .24f), green);
            foreach (float x in new[] { westDoor, eastDoor })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    float z = -2 + side * 5.35f;
                    Box(greenhouse, "Door-side pane", P(x, z, 2.01f),
                        new Vector3(.12f, 3.8f, 2.26f), glass);
                    Box(greenhouse, "Open door frame", P(x, -2 + side * 4.18f, 1.98f),
                        new Vector3(.22f, 3.96f, .22f), green);
                }
                Box(greenhouse, "Open door header", P(x, -2, 3.94f),
                    new Vector3(.3f, .24f, 8.55f), green);
            }
            DressGreenhouseFrames(greenhouse, westDoor, eastDoor);

            Transform benches = Group("Drive-up potting benches", greenhouse);
            foreach (float z in new[] { -6.87f, 2.87f })
            {
                props.Bench(benches, P(4, z), Quaternion.Euler(0, 90, 0));
                props.Ramp(benches, "Bench access ramp", P(9.3f, z), P(6.5f, z, .74f), 2.1f);
                props.Ramp(benches, "Bench return ramp", P(1.5f, z, .74f), P(-1.3f, z), 2.1f);
                details.Planter(benches, P(3.7f, z + (z < 0 ? -.75f : .75f), .74f), .63f);
            }
            DressInterior(greenhouse);

            Transform pots = Group("Terrace gardens");
            for (int row = 0; row < 2; row++)
            for (int i = 0; i < 7; i++)
            {
                float x = -32 + i * 10.7f;
                float z = row == 0 ? 24.4f : 12.9f;
                if (row == 1 && x < 0) continue;
                Box(pots, "Raised planter", P(x, z, .43f), new Vector3(4.6f, .89f, 2.1f), green,
                    outlineWidth: .035f);
                Box(pots, "Dark soil", P(x, z, .9f), new Vector3(4.1f, .1f, 1.72f), charcoal);
                for (int bush = 0; bush < 6; bush++)
                {
                    Vector3 position = P(x - 1.66f + bush * .66f, z + (bush % 2 - .5f) * .64f, 1.23f);
                    details.Plants(pots, position - Vector3.up * .32f, .88f + bush % 3 * .12f, row * 50 + i * 6 + bush);
                    if (bush % 2 == 0) Shape(pots, "Flower cluster", PrimitiveType.Sphere,
                        position + Vector3.up * .56f, Vector3.one * .42f, flower, outlineWidth: .012f);
                }
            }
            DressOpening(pots);
            Box(pots, "Tool shed", P(30, 12.5f, 1.58f), new Vector3(5.6f, 3.1f, 4.8f), green);
            Box(pots, "Shed roof", P(30, 12.5f, 3.23f),
                new Vector3(6f, .17f, 5.2f), slate);
            Box(pots, "Shed door", P(30, 10.07f, 1.28f), new Vector3(1.3f, 2.55f, .12f), cream);
            for (int i = 0; i < 4; i++)
                details.Crate(pots, P(23.3f + i * 1.1f, 16.3f), new Vector3(.96f, .65f, .96f));

            Transform pits = Group("Club pit table");
            Box(pits, "Folding table", P(-7, -24, 1.19f), new Vector3(5.4f, .18f, 2.55f), cream);
            for (int i = 0; i < 4; i++)
                Box(pits, "Table leg", P(-9.3f + i % 2 * 4.6f, -24.85f + i / 2 * 1.7f, .57f),
                    new Vector3(.16f, 1.15f, .16f), charcoal);
            Box(pits, "Tool box", P(-8.5f, -24.3f, 1.58f), new Vector3(1.65f, .65f, 1), green);
            Box(pits, "Radio case", P(-5.9f, -23.9f, 1.45f), new Vector3(1.2f, .42f, .68f), charcoal);
            PlantBed(pits, "Pit table end planter", -11.35f, -23.02f, 3.45f, 4.62f);
            Box(pits, "Pit supply chest below table", P(-7, -24, .40f),
                new Vector3(5.35f, .80f, 2.35f), green, true);
            DressClubPits(pits);

            Transform city = Group("Surrounding city blocks");
            Material brick = Mat("Muted city brick", new Color(.62f, .44f, .33f));
            Material plaster = Mat("Sunlit stucco", new Color(.73f, .67f, .51f));
            Material window = Mat("City window blue", new Color(.33f, .44f, .47f));
            var windows = new List<Matrix4x4>();
            Box(city, "City ground", P(0, 11, -16), new Vector3(300, 1, 270),
                Mat("City ground stone", new Color(.44f, .43f, .38f)));
            Box(city, "Street below the club", P(0, -39, -15.43f), new Vector3(220, .12f, 18), slate);
            for (int side = 0; side < 3; side++)
            for (int i = 0; i < 9; i++)
            {
                float height = 10 + (i * 7 + side * 11) % 15;
                float x = -62 + i * 15.7f;
                Vector3 position = P(x, side == 0 ? 54 : side == 1 ? -58 : 90, height * .5f - 15);
                Box(city, "Townhouse", position, new Vector3(11.8f, height, 13),
                    (i + side) % 2 == 0 ? plaster : brick);
                Vector3 cap = position + Vector3.up * (height * .5f);
                Box(city, "Masonry cornice", cap, new Vector3(12.05f, .24f, 13.24f), cream);
                Box(city, "Rooftop stair enclosure", cap + new Vector3(i % 3 - 1.3f, 1.1f, 2.25f),
                    new Vector3(2.8f, 2.3f, 2.6f), i % 2 == 0 ? brick : plaster);
                for (int row = 1; row < height / 3; row++)
                for (int column = 0; column < 5; column++)
                    windows.Add(Matrix4x4.TRS(position + new Vector3((column - 2) * 1.93f,
                        row * 3 - height * .5f, -6.52f), Quaternion.identity, new Vector3(.96f, 1.14f, .07f)));
            }
            CombineTrim(city, "Recessed windows", windows, window, false);
            Box(city, "Building below the terrace", P(1, 0, -7.97f), new Vector3(86, 15.35f, 54), plaster);
        }

        private void BuildCourse()
        {
            Transform road = Group("Race route and raised potting wing");
            // East along the outside wall, return west through the open greenhouse, then turn north.
            route.Add(P(-4, -19));
            Line(P(28, -19));
            Curve(P(38, -19), P(38, -2), P(28, -2));
            Line(P(22, -2));
            Curve(P(15, -2), P(5, -3.3f), P(-6, -2));
            Line(P(-24, -2));
            Curve(P(-31, -2), P(-34, .5f), P(-34, 5));
            Line(P(-34, 12, ClimbHeight));

            int platformFirst = route.Count - 1;
            Curve(P(-34, 17, ClimbHeight), P(-31, 20, ClimbHeight), P(-26, 20, ClimbHeight));
            int platformLast = route.Count - 1;
            Line(P(-15, 20, RoofHeight));
            Line(P(-12, 20, RoofHeight));
            Curve(P(-8, 20, RoofHeight), P(-8, 18, RoofHeight), P(-8, 15, RoofHeight));
            Line(P(-8, -9, RoofHeight));
            Line(P(-8, -17));
            Curve(P(-8, -18.5f), P(-6.5f, -19), P(-4, -19));

            DeckRibbon(road, "Crate platform", platformFirst, platformLast, RaisedDeckWidth, wood);
            props.Ramp(road, "Ramp 1 • lower crate deck", P(-34, 5), P(-34, 12, ClimbHeight), RaisedDeckWidth);
            props.Ramp(road, "Ramp 2 • roof access", P(-26, 20, ClimbHeight), P(-15, 20, RoofHeight), RaisedDeckWidth);
            for (int i = 0; i < 4; i++)
            {
                details.Crate(road, P(-35.65f + i % 2 * 3.3f, 12 + i / 2 * 3.15f),
                    new Vector3(3.1f, ClimbHeight - .19f, 2.75f));
                details.Crate(road, P(-24 + i / 2 * 4.2f, 18.35f + i % 2 * 3.3f),
                    new Vector3(3.65f, 1.08f + i / 2 * .66f, 3.1f));
            }

            Box(road, "Solid potting wing roof deck", P(-8.75f, 7.15f, RoofHeight - .19f),
                new Vector3(12.9f, .38f, 32.3f), slate, drive: TrackSurfaceKind.Metal);
            for (int i = 0; i < 10; i++)
                Box(road, "Standing seam", P(-13.7f + 1.03f * i, 7.1f, RoofHeight + .005f),
                    new Vector3(.035f, .011f, 31.1f), green);
            DressUnderpass(road);
            Box(road, "West roof edge curb", P(-14.8f, 3.6f, RoofHeight + .21f),
                new Vector3(.22f, .42f, 25.1f), cream, true);
            Box(road, "East roof edge curb", P(-2.7f, 6.65f, RoofHeight + .21f),
                new Vector3(.22f, .42f, 31.2f), cream, true);
            Box(road, "Far edge bumper", P(-8.9f, 23.22f, RoofHeight + .18f),
                new Vector3(12.2f, .36f, .25f), cream, true);
            props.Ramp(road, "Roof drop and landing", P(-8, -9, RoofHeight), P(-8, -17), RaisedDeckWidth);

            for (int i = 0; i < 20; i++)
            for (int row = 0; row < 2; row++)
                Box(road, "Start tape checker", P(4 + row * .46f, PassingRightEdge + .40f + i * .52f, .018f),
                    new Vector3(.46f, .020f, .52f), (i + row) % 2 == 0 ? cream : charcoal);
            Vector3[] turnCues = { P(13,-19), P(31,-18), P(34,-9), P(26,-2), P(15,-2.55f),
                P(0,-2.8f), P(-17,-2), P(-31,0), P(-34,8.4f,.51f),
                P(-21,20,Mathf.Lerp(ClimbHeight, RoofHeight, 5f / 11f)),
                P(-9,18.8f, RoofHeight), P(-8,10, RoofHeight), P(-8,-5, RoofHeight), P(-8,-15,RoofHeight * .25f) };
            foreach (Vector3 cue in turnCues) Arrow(road, cue);

            DressHairpin(road);
            DressOutsideTurn(road);
            DressRoofAndDrop(road);
        }

        private void AuthorRace(RaceManager race)
        {
            for (int i = 0; i < Grid.Length; i++)
            {
                Vector3 pad = P(1 - i / 2 * 2.65f, -19 + (i % 2 == 0 ? -1.39f : 1.39f));
                Grid[i] = Node($"Grid {i + 1}", pad + Vector3.up * .58f, Quaternion.Euler(0, 90, 0));
                Box(Root.transform, "Grid tape", pad + Vector3.up * .015f,
                    new Vector3(.11f, .016f, 1.6f), cream);
            }
            // The last gate sits at the finish tape. All guides follow the route forward.
            Vector3[] gates = { P(9.2f,-19), P(22,-19), P(32,-2.8f), P(13,-2.52f), P(-18,-2),
                P(-34,3), P(-28.5f,19.5f,ClimbHeight), P(-8,15,RoofHeight),
                P(-8,0,RoofHeight), P(4.23f,-19) };
            int[] samples = Array.ConvertAll(gates, Nearest);
            for (int i = 0; i < Checkpoints.Length; i++)
            {
                int point = samples[i];
                Quaternion heading = Quaternion.LookRotation(Direction(point));
                Transform recovery = Node($"Recovery {i + 1:00}", route[point], heading);
                Transform trigger = Node($"Checkpoint {i + 1:00}", route[point] + Vector3.up * 1.22f, heading);
                var collider = trigger.gameObject.AddComponent<BoxCollider>();
                collider.isTrigger = true;
                collider.size = new Vector3(LaneWidth + .1f, 2.7f, .85f);
                if (i is 0 or 1 or 9)
                {
                    // These gates face east. Keep the entire widened passing lane inside lap authority.
                    float passingCenter = (PassingLeftEdge + PassingRightEdge) * .5f;
                    trigger.position += Vector3.forward * (passingCenter - trigger.position.z);
                    collider.size = new Vector3(PassingLeftEdge - PassingRightEdge, 2.7f, .85f);
                }
                var checkpoint = trigger.gameObject.AddComponent<RaceCheckpoint>();
                checkpoint.Configure(race, i, recovery);
                Checkpoints[i] = checkpoint;
                int previous = samples[(i + samples.Length - 1) % samples.Length];
                int count = route.Count - 1;
                var guide = new List<Vector3> { route[previous] };
                for (int sample = (previous + 1) % count; sample != point; sample = (sample + 1) % count)
                    guide.Add(route[sample]);
                guide.Add(route[point]);
                trigger.gameObject.AddComponent<AIBakedRacingLine>().Configure(guide.ToArray());
            }
        }

        private void Line(Vector3 to)
        {
            Vector3 from = route[^1];
            int count = Mathf.CeilToInt(Vector3.Distance(from, to) / .52f);
            for (int i = 1; i <= count; i++) route.Add(Vector3.Lerp(from, to, i / (float)count));
        }

        private void Curve(Vector3 first, Vector3 second, Vector3 end)
        {
            Vector3 start = route[^1];
            int count = Mathf.CeilToInt((Vector3.Distance(start, first) + Vector3.Distance(first, second)
                + Vector3.Distance(second, end)) / .48f);
            for (int i = 1; i <= count; i++)
            {
                float t = i / (float)count, d = 1 - t;
                route.Add(d * d * d * start + 3 * d * d * t * first + 3 * d * t * t * second + t * t * t * end);
            }
        }

        private int Nearest(Vector3 position)
        {
            int found = 0;
            for (int i = 1; i < route.Count - 1; i++)
                if ((route[i] - position).sqrMagnitude < (route[found] - position).sqrMagnitude) found = i;
            return found;
        }

        private Vector3 Direction(int i)
        {
            int count = route.Count - 1;
            return Vector3.ProjectOnPlane(route[(i + 1) % count] - route[(i + count - 1) % count], Vector3.up).normalized;
        }

        private void DeckRibbon(Transform parent, string name, int first, int last, float width, Material material)
        {
            var vertices = new Vector3[(last - first + 1) * 2];
            var triangles = new int[(last - first) * 6];
            for (int i = first; i <= last; i++)
            {
                int offset = 2 * (i - first);
                Vector3 side = Vector3.Cross(Vector3.up, Direction(i)) * (width * .5f);
                vertices[offset] = route[i] - side;
                vertices[offset + 1] = route[i] + side;
                if (i == last) continue;
                int t = (i - first) * 6;
                triangles[t] = offset;
                triangles[t + 1] = offset + 2;
                triangles[t + 2] = offset + 1;
                triangles[t + 3] = offset + 1;
                triangles[t + 4] = offset + 2;
                triangles[t + 5] = offset + 3;
            }
            var mesh = new Mesh { name = name, vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            transientAssets.Add(mesh);
            GameObject deck = Group(name, parent).gameObject;
            deck.AddComponent<MeshFilter>().sharedMesh = mesh;
            deck.AddComponent<MeshRenderer>().sharedMaterial = material;
            deck.AddComponent<MeshCollider>().sharedMesh = mesh;
            Drivable(deck, TrackSurfaceKind.WorkbenchWood);
        }

        private void Arrow(Transform parent, Vector3 approximate)
        {
            int nearest = Nearest(approximate);
            Vector3 point = route[nearest] + Vector3.up * .027f;
            Vector3 forward = Direction(nearest);
            Quaternion heading = Quaternion.LookRotation(forward);
            Box(parent, "Tape arrow shaft", point, new Vector3(.12f, .018f, .8f), cream, rotation: heading);
            for (int side = -1; side <= 1; side += 2)
                Box(parent, "Tape arrow head", point + heading * new Vector3(side * .16f, 0, .34f),
                    new Vector3(.12f, .018f, .52f), cream,
                    rotation: heading * Quaternion.Euler(0, side * -41, 0));
        }

        private Transform Group(string name, Transform parent = null)
        {
            var item = new GameObject(name).transform;
            item.SetParent(parent != null ? parent : Root.transform, false);
            return item;
        }

        private Transform Node(string name, Vector3 position, Quaternion rotation)
        {
            Transform node = Group(name);
            node.SetLocalPositionAndRotation(position, rotation);
            return node;
        }

        private void Box(Transform parent, string name, Vector3 point, Vector3 size, Material material,
            bool solid = false, TrackSurfaceKind drive = TrackSurfaceKind.Unclassified, Quaternion? rotation = null,
            float outlineWidth = 0f) =>
            Shape(parent, name, PrimitiveType.Cube, point, size, material, solid, drive, rotation, outlineWidth);

        private void Shape(Transform parent, string name, PrimitiveType primitive, Vector3 point, Vector3 size,
            Material material, bool solid = false, TrackSurfaceKind drive = TrackSurfaceKind.Unclassified,
            Quaternion? rotation = null, float outlineWidth = 0f)
        {
            GameObject item = GameObject.CreatePrimitive(primitive);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.SetLocalPositionAndRotation(point, rotation ?? Quaternion.identity);
            item.transform.localScale = size;
            var renderer = item.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            if (!solid && drive == TrackSurfaceKind.Unclassified) Object.DestroyImmediate(item.GetComponent<Collider>());
            if (drive != TrackSurfaceKind.Unclassified) Drivable(item, drive);
            if (material == glass)
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                item.AddComponent<TrackAuthoringVisual>().Configure(false);
            }
            else if (outlineWidth > 0f || (solid && drive == TrackSurfaceKind.Unclassified))
                item.AddComponent<TrackAuthoringVisual>().Configure(true, width: outlineWidth);
        }

        private static void Drivable(GameObject item, TrackSurfaceKind surface)
        {
            item.layer = PrototypeCircuitBuilder.DrivableLayer;
            item.AddComponent<TrackSurfaceMarker>().Configure(surface);
        }

        private Material Mat(string name, Color color)
        {
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"))
                { name = name, color = color, enableInstancing = true };
            material.SetFloat("_Smoothness", .19f);
            transientAssets.Add(material);
            return material;
        }

        private static void SetTranslucent(Material material)
        {
            material.SetFloat("_Surface", 1);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = 3000;
        }

        private static Texture2D FloorTexture(out Texture2D relief)
        {
            const int size = 256;
            const int tileSize = size / 4;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, true)
                { name = "Hand-fired rooftop terracotta", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            relief = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
                { name = "Terracotta and recessed grout normal", wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            var pixels = new Color32[size * size];
            var normals = new Color32[pixels.Length];
            var heights = new float[pixels.Length];
            var random = new System.Random(167);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int row = y / tileSize;
                int shifted = (x + tileSize / 2 * (row % 2)) % size;
                int column = shifted / tileSize;
                int tileX = shifted % tileSize;
                int tileY = y % tileSize;
                float edge = Mathf.Min(Mathf.Min(tileX, tileSize - 1 - tileX), Mathf.Min(tileY, tileSize - 1 - tileY));
                float noise = (float)random.NextDouble() - .5f;
                float cloud = Mathf.Sin(x * Mathf.PI / 32f) * Mathf.Sin(y * Mathf.PI / 64f) * .022f;
                float fired = Mathf.Sin((row * 11 + column * 7) * 4.2f) * .046f;
                float face = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f, 4f, edge + noise * 1.1f));
                float wear = cloud + noise * .048f;
                Color clay = new(.63f + fired, .365f + fired * .8f, .272f + fired * .62f);
                Color mortar = new(.41f, .334f, .26f);
                pixels[y * size + x] = Color.Lerp(mortar, clay, face) + new Color(wear, wear, wear, 0f);
                heights[y * size + x] = face * .46f + noise * .027f;
            }
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = heights[y * size + (x + 1) % size] - heights[y * size + (x + size - 1) % size];
                float dy = heights[((y + 1) % size) * size + x] - heights[((y + size - 1) % size) * size + x];
                Vector3 vector = new Vector3(-dx, -dy, 1f).normalized;
                normals[y * size + x] = new Color(vector.x * .5f + .5f, vector.y * .5f + .5f, vector.z, 1f);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            relief.SetPixels32(normals);
            relief.Apply(true, false);
            AssetDatabase.CreateAsset(texture, $"{SceneTrackManifest.SceneFolder}/{Id}/Terracotta.asset");
            AssetDatabase.CreateAsset(relief, $"{SceneTrackManifest.SceneFolder}/{Id}/TerracottaRelief.asset");
            return texture;
        }

        public void Dispose()
        {
            if (Root != null) Object.DestroyImmediate(Root);
            foreach (Object asset in transientAssets)
                if (asset != null) Object.DestroyImmediate(asset);
        }
    }
}
