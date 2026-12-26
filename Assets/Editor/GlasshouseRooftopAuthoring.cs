using System;
using System.Collections.Generic;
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
    private const float MainNorthEdge = 42f;
    private const float NeighborSouthEdge = 48f;
    private const float NeighborNorthEdge = 66f;
    private const float NeighborRoofHeight = 3.25f;
    private const float LaunchX = -13.8f;
    private const float BridgeX = -3.4f;
    private const float TakeoffBaseZ = 39f;
    private const float TakeoffHeight = 4.68f;
    private const float BridgeWidth = 5.9f;

    internal static readonly TrackDefinition Definition = new(Id, "GLASSHOUSE ROOFTOP",
        "GLASSHOUSE CROSSOVER, ROOFTOP JUMP AND SERVICE BRIDGE",
        "TERRACOTTA / NEIGHBOR ROOF / 10 CHECKPOINTS",
        3, CheckpointCount, null, contentRevision: "rooftop-v8");

    internal static ITrackRuntime Build(RaceManager race, Transform parent, VisualStyleController style) =>
        new Draft(race);

    public static void BakeDraft()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/FrontEnd.unity", OpenSceneMode.Single);
        string path = Stage9CGeneratedTrackBakeCommand.Bake(Definition, Build);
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
                tile.mainTextureScale = new Vector2(19, 15);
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
                    P(-33, 3, .75f), P(10, 62.5f, NeighborRoofHeight + .75f) };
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
            const float front = -27f;
            float depth = MainNorthEdge - front;
            float centerZ = (MainNorthEdge + front) * .5f;
            Box(terrace, "Terracotta terrace", P(1, centerZ, -.28f), new Vector3(86, .56f, depth), tile,
                drive: TrackSurfaceKind.CuttingMat);
            AddParapet(terrace, -42f, 44f, -26.7f, 0f);
            AddParapet(terrace, -42f, 44f, MainNorthEdge - .3f, 0f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = 1 + side * 42.7f;
                Box(terrace, "Stone parapet", P(x, centerZ, .48f), new Vector3(.65f, 1.56f, depth), cream, true);
                Box(terrace, "Continuous parapet base flashing", P(x, centerZ, .030f),
                    new Vector3(.70f, .070f, depth - .02f), slate);
                Box(terrace, "Parapet cap", P(x, centerZ, 1.29f), new Vector3(.85f, .15f, depth), slate);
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
            Box(city, "Street below the club", P(0, 45, -15.43f), new Vector3(220, .12f, 6), slate);
            for (int side = 0; side < 3; side++)
            for (int i = 0; i < 9; i++)
            {
                float height = 10 + (i * 7 + side * 11) % 15;
                float x = -62 + i * 15.7f;
                Vector3 position = P(x, side == 0 ? 83 : side == 1 ? -58 : 104, height * .5f - 15);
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
            Box(city, "Building below the terrace", P(1, centerZ, -7.97f),
                new Vector3(86, 15.35f, depth), plaster);
        }

        private void AddParapet(Transform parent, float x0, float x1, float z, float height)
        {
            float width = x1 - x0, center = (x0 + x1) * .5f;
            Box(parent, "Stone parapet", P(center, z, height + .48f),
                new Vector3(width, 1.56f, .65f), cream, true);
            Box(parent, "Continuous parapet base flashing", P(center, z, height + .027f),
                new Vector3(width - .02f, .064f, .70f), slate);
            Box(parent, "Parapet cap", P(center, z, height + 1.29f), new Vector3(width, .15f, .85f), slate);
        }

        private void BuildCourse()
        {
            Transform road = Group("Race route and raised potting wing");
            route.Add(P(-4, -19));
            Line(P(28, -19));
            Curve(P(40.5f, -19), P(40.5f, -2), P(28, -2));
            Line(P(22, -2));
            Curve(P(15, -2), P(5, -3.3f), P(-6, -2));
            Line(P(-24, -2));
            Curve(P(-31, -2), P(-34, .5f), P(-34, 5));
            Line(P(-34, 12, ClimbHeight));

            int platformFirst = route.Count - 1;
            Curve(P(-34, 17, ClimbHeight), P(-31, 20, ClimbHeight), P(-26, 20, ClimbHeight));
            int platformLast = route.Count - 1;
            Vector3 upperClimb = P(-18.1f, 19.2f, RoofHeight);
            Line(upperClimb);
            int runwayFirst = route.Count - 1;
            Curve(P(-15.73f, 19.2f, RoofHeight), P(LaunchX, 21.13f, RoofHeight), P(LaunchX, 23.5f, RoofHeight));
            Line(P(LaunchX, TakeoffBaseZ, RoofHeight));
            int runwayLast = route.Count - 1;
            Line(P(LaunchX, MainNorthEdge, TakeoffHeight));
            int lip = route.Count - 1;

            // Guidance spans the alley in a straight line. There is no mesh or collider over the gap.
            Line(P(LaunchX, NeighborSouthEdge, NeighborRoofHeight));
            Line(P(LaunchX, 58f, NeighborRoofHeight));
            Curve(P(LaunchX, 61.8f, NeighborRoofHeight), P(-10.9f, 62.5f, NeighborRoofHeight),
                P(-7, 62.5f, NeighborRoofHeight));
            Line(P(15, 62.5f, NeighborRoofHeight));
            Curve(P(23.8f, 62.5f, NeighborRoofHeight), P(23.8f, 54.5f, NeighborRoofHeight),
                P(15, 54.5f, NeighborRoofHeight));
            Line(P(.5f, 54.5f, NeighborRoofHeight));
            Curve(P(-2.5f, 54.5f, NeighborRoofHeight), P(BridgeX, 51f, NeighborRoofHeight),
                P(BridgeX, NeighborSouthEdge, NeighborRoofHeight));
            int returnFirst = route.Count - 1;
            Line(P(BridgeX, MainNorthEdge, NeighborRoofHeight));
            int bridgeEnd = route.Count - 1;
            Line(P(BridgeX, 34f, RoofHeight));
            Curve(P(BridgeX, 26f, RoofHeight), P(-8, 22f, RoofHeight), P(-8, 15f, RoofHeight));
            int returnLast = route.Count - 1;
            Line(P(-8, -9, RoofHeight));
            Line(P(-8, -17));
            Curve(P(-8, -18.5f), P(-6.5f, -19), P(-4, -19));

            DeckRibbon(road, "Crate platform", platformFirst, platformLast, RaisedDeckWidth, wood);
            props.Ramp(road, "Ramp 1 • lower crate deck", P(-34, 5), P(-34, 12, ClimbHeight), RaisedDeckWidth);
            props.Ramp(road, "Ramp 2 • roof access", P(-26, 20, ClimbHeight), upperClimb, RaisedDeckWidth);
            for (int i = 0; i < 4; i++)
            {
                details.Crate(road, P(-35.65f + i % 2 * 3.3f, 12 + i / 2 * 3.15f),
                    new Vector3(3.1f, ClimbHeight - .19f, 2.75f));
                details.Crate(road, P(-25 + i / 2 * 3.7f, 18.35f + i % 2 * 3.3f),
                    new Vector3(3.24f, 1.04f + i / 2 * 1.45f, 3.1f));
            }

            BuildCrossings(road, runwayFirst, runwayLast, lip, returnFirst, bridgeEnd, returnLast);
            Box(road, "Small potting building with a solid side-wing roof", P(-8.75f, 3f, RoofHeight - .19f),
                new Vector3(12.9f, .38f, 24f), slate, drive: TrackSurfaceKind.Metal);
            for (int i = 0; i < 10; i++)
                Box(road, "Standing seam", P(-13.7f + 1.03f * i, 3f, RoofHeight + .005f),
                    new Vector3(.035f, .011f, 23.8f), green);
            DressUnderpass(road);
            Box(road, "West roof edge curb", P(-14.8f, 3.6f, RoofHeight + .21f),
                new Vector3(.22f, .42f, 25.1f), cream, true);
            Box(road, "East roof edge curb", P(-2.7f, 3.95f, RoofHeight + .21f),
                new Vector3(.22f, .42f, 25.8f), cream, true);
            props.Ramp(road, "Wide roof drop and landing", P(-8, -9, RoofHeight), P(-8, -17), 8.55f);

            for (int i = 0; i < 20; i++)
            for (int row = 0; row < 2; row++)
                Box(road, "Start tape checker", P(4 + row * .46f, PassingRightEdge + .40f + i * .52f, .018f),
                    new Vector3(.46f, .020f, .52f), (i + row) % 2 == 0 ? cream : charcoal);
            Vector3[] turnCues = { P(13,-19), P(31,-18), P(36,-9), P(26,-2), P(15,-2.55f),
                P(0,-2.8f), P(-17,-2), P(-31,0), P(-34,8.4f,.51f), P(LaunchX,28f,RoofHeight),
                P(LaunchX,34f,RoofHeight), P(0,62.5f,NeighborRoofHeight), P(14,54.5f,NeighborRoofHeight),
                P(-8,10,RoofHeight), P(-8,-5,RoofHeight) };
            foreach (Vector3 cue in turnCues) Arrow(road, cue);

            DressHairpin(road);
            DressOutsideTurn(road);
            DressRoofAndDrop(road);
        }

        private void BuildCrossings(Transform road, int runwayFirst, int runwayLast, int lip,
            int returnFirst, int bridgeEnd, int returnLast)
        {
            Transform crossing = Group("Separate jump and return bridge", road);
            DeckRibbon(crossing, "Long flat acceleration deck", runwayFirst, runwayLast, RaisedDeckWidth, slate);
            props.Ramp(crossing, "Takeoff wedge at the end of the runway",
                P(LaunchX, TakeoffBaseZ, RoofHeight), P(LaunchX, MainNorthEdge, TakeoffHeight), RaisedDeckWidth);
            GuardRoute(crossing, runwayFirst, lip, "Runway edge guard");
            DeckRibbon(crossing, "Solid return service bridge", returnFirst, bridgeEnd, BridgeWidth, wood);
            DeckRibbon(crossing, "Raised return from bridge to potting wing", bridgeEnd, returnLast, BridgeWidth, slate);
            GuardRoute(crossing, bridgeEnd, returnLast, "Raised return edge guard", BridgeWidth * .5f - .12f);
            for (int side = -1; side <= 1; side += 2)
                AddGuard(crossing, "Service bridge edge guard",
                    P(BridgeX + side * (BridgeWidth * .5f - .12f), NeighborSouthEdge, NeighborRoofHeight),
                    P(BridgeX + side * (BridgeWidth * .5f - .12f), MainNorthEdge, NeighborRoofHeight));
            for (float z = 24; z < MainNorthEdge; z += 4.2f)
            for (int side = -1; side <= 1; side += 2)
                Box(crossing, "Runway support on main terrace", P(LaunchX + side * 2.99f, z, 1.97f),
                    new Vector3(.46f, 3.94f, .49f), green, true);
            foreach (float z in new[] { 24f, 29f, 34f, 39.5f })
                Box(crossing, "Raised return support", P(z > 28f ? BridgeX : -6.2f, z, 1.6f),
                    new Vector3(.62f, 3.2f, .69f), green, true);

            Transform neighbor = Group("Adjacent roof and extended landing apron", road);
            const float facadeDepth = NeighborNorthEdge - NeighborSouthEdge;
            Box(neighbor, "Neighbor building", P(1, 57, -6.1f), new Vector3(52, 17.5f, facadeDepth), cream, true);
            Box(neighbor, "Neighbor drivable roof", P(1, 57, NeighborRoofHeight - .30f),
                new Vector3(52, .60f, facadeDepth), slate, drive: TrackSurfaceKind.Metal);
            AddParapet(neighbor, -25, 27, NeighborNorthEdge - .25f, NeighborRoofHeight);
            AddParapet(neighbor, -25, -19.65f, NeighborSouthEdge + .25f, NeighborRoofHeight);
            AddParapet(neighbor, -7.95f, -6.58f, NeighborSouthEdge + .25f, NeighborRoofHeight);
            AddParapet(neighbor, .05f, 27, NeighborSouthEdge + .25f, NeighborRoofHeight);
            foreach (float x in new[] { -24.75f, 26.75f })
                Box(neighbor, "Neighbor side parapet", P(x, 57, NeighborRoofHeight + .52f),
                    new Vector3(.48f, 1.04f, facadeDepth), cream, true);

            Material landing = Mat("Gold landing markings", new Color(.94f, .69f, .21f));
            for (int x = 0; x < 9; x++)
                Box(neighbor, "Striped landing apron", P(LaunchX - 5.24f + x * 1.31f, 48.95f, NeighborRoofHeight + .02f),
                    new Vector3(.91f, .02f, .67f), x % 2 == 0 ? landing : cream,
                    rotation: Quaternion.Euler(0, 24f, 0));
            for (int row = 0; row < 17; row++)
            foreach (float z in new[] { 60f, 56.1f })
                Box(neighbor, "Neighbor loop edge marker", P(-5f + row * 1.28f, z, NeighborRoofHeight + .020f),
                    new Vector3(.66f, .016f, .13f), cream);
            Box(neighbor, "Continuous planted median", P(8.0f, 58.5f, NeighborRoofHeight + .37f),
                new Vector3(20f, .74f, 1.69f), green, true);
            var glazing = new List<Matrix4x4>();
            for (int i = 0; i < 10; i++)
            {
                details.Plants(neighbor, P(-1f + i * 1.97f, 58.5f, NeighborRoofHeight + .70f), .88f, i + 177);
                glazing.Add(Matrix4x4.TRS(P(-21.1f + i * 4.84f, 47.98f, -.42f), Quaternion.identity,
                    new Vector3(1.83f, 2.37f, .075f)));
            }
            CombineTrim(neighbor, "Recessed neighbor windows", glazing, charcoal, false);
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

            float passingCenter = (PassingLeftEdge + PassingRightEdge) * .5f;
            float passingWidth = PassingLeftEdge - PassingRightEdge;
            TrackRaceAuthoring.Build(Root.transform, race, route, new[]
            {
                new TrackRaceAuthoring.Gate(P(22,-19), passingWidth, lateralOffset: -19f - passingCenter),
                new TrackRaceAuthoring.Gate(P(32,-2.8f), 8.4f),
                new TrackRaceAuthoring.Gate(P(20.7f,-2.06f), 8.15f),
                new TrackRaceAuthoring.Gate(P(-17.8f,-2), 8.0f),
                new TrackRaceAuthoring.Gate(P(-33.8f,3.5f), 7.0f),
                new TrackRaceAuthoring.Gate(P(-28.5f,19.5f,ClimbHeight), RaisedDeckWidth),
                new TrackRaceAuthoring.Gate(P(LaunchX,38.65f,RoofHeight), RaisedDeckWidth,
                    recovery: P(LaunchX,24.4f,RoofHeight)),
                new TrackRaceAuthoring.Gate(P(LaunchX,55f,NeighborRoofHeight), 10.9f),
                new TrackRaceAuthoring.Gate(P(-8,13f,RoofHeight), 8.1f),
                new TrackRaceAuthoring.Gate(P(4.23f,-19), passingWidth, lateralOffset: -19f - passingCenter)
            }, Checkpoints, (parent, width) =>
            {
                for (int i = 0; i < 7; i++)
                for (int j = 0; j < 2; j++)
                    Box(parent, "Masking tape at checkpoint", P((i + .5f) * width / 7f - width * .5f,
                            j == 0 ? -.18f : .18f, .03f),
                        new Vector3(width / 7f * .72f, .015f, .105f), cream);
            });
        }

        private void Line(Vector3 to) => TrackRaceAuthoring.Line(route, to);
        private void Curve(Vector3 first, Vector3 second, Vector3 end) =>
            TrackRaceAuthoring.Curve(route, first, second, end);
        private int Nearest(Vector3 position) => TrackRaceAuthoring.Nearest(route, position);
        private Vector3 Direction(int i) => TrackRaceAuthoring.Direction(route, i);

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
