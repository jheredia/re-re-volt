using System;
using System.Linq;
using UnityEditor;
using Core;
using Presentation;
using UnityEngine;

/// <summary>Checkout sprint, optional produce jump, shelf chicane and low-grip freezer return.</summary>
internal sealed class MarketAisleDashAuthoring : VenueTrackDraft
{
    internal static readonly TrackDefinition Definition = new(TrackCatalog.MarketAislesId, "MARKET AISLE DASH",
        "CHECKOUT SPRINT, PRODUCE JUMP AND FREEZER SLALOM", "GROCERY TILE / LOW-GRIP FREEZERS / 6 CHECKPOINTS",
        3, 6, null, contentRevision: "market-v5");

    private readonly Material shelf, frost, red, frame;
    private readonly Material[] goods;
    private const float LayoutScale = 1.15f;
    private const float UnitsPerSketchUnit = .127f * LayoutScale;
    private static Vector3 P(float x, float y, float height = 0f) =>
        new((x - 472f) * UnitsPerSketchUnit, height, (422f - y) * UnitsPerSketchUnit);

    internal static ITrackRuntime Build(RaceManager race, Transform parent, VisualStyleController style)
    {
        var draft = new MarketAisleDashAuthoring();
        try { draft.BuildStore(race); return draft; }
        catch { draft.Dispose(); throw; }
    }

    private MarketAisleDashAuthoring() : base(Definition)
    {
        shelf = Material("Powder coated shelf trim", new Color(.32f, .36f, .30f));
        frost = Material("Tracked frost on grocery tiles", new Color(.44f, .70f, .78f), .58f);
        red = Material("Faded checkout orange", new Color(.81f, .33f, .16f));
        frame = Material("Linen tile and wall trim", new Color(.79f, .72f, .62f));
        goods = new[]
        {
            Material("Ochre and orange packages", new Color(.94f, .50f, .12f)),
            Material("Teal cartons", new Color(.17f, .57f, .61f)),
            Material("Tomato red labels", new Color(.81f, .22f, .17f)),
            Material("Cereal and cream labels", Cream),
            Material("Basil green labels", new Color(.41f, .62f, .24f))
        };
    }

    private void BuildStore(RaceManager race)
    {
        Vector3 finish = P(520, 598);
        Route.Add(finish);
        Line(P(713, 598));
        Curve(P(775, 598), P(810, 575), P(810, 536));
        Curve(P(810, 503), P(769, 489), P(769, 455));
        Line(P(769, 417));
        Curve(P(769, 386), P(819, 375), P(819, 339));
        Line(P(819, 303));
        Curve(P(819, 262), P(786, 226), P(744, 226));
        Line(P(669, 226));
        Curve(P(620, 226), P(598, 252), P(598, 302));
        Line(P(598, 386));
        Curve(P(598, 435), P(566, 456), P(518, 456));
        Curve(P(470, 456), P(443, 432), P(443, 380));
        Line(P(443, 302));
        Curve(P(443, 243), P(399, 218), P(342, 218));
        Line(P(274, 218));
        Curve(P(189, 218), P(131, 251), P(131, 320));
        Curve(P(131, 356), P(110, 373), P(110, 395));
        Curve(P(110, 423), P(143, 432), P(143, 461));
        Curve(P(143, 488), P(126, 509), P(126, 534));
        Curve(P(126, 575), P(169, 598), P(221, 598));
        Line(P(285, 598));
        Curve(P(310, 598), P(319, 575), P(342, 575));
        Line(P(395, 575));
        Curve(P(423, 575), P(432, 598), P(461, 598));
        Line(finish);

        BuildFloor();
        BuildFixtures(Root.transform);
        BuildProduce();
        BuildFreezers();
        BuildCheckout();
        BuildLighting();

        Transform arrows = Group("Tape directions at aisle ends");
        foreach (Vector3 spot in new[] { P(745,598), P(810,540), P(769,430), P(799,250),
                     P(610,263), P(565,450), P(443,380), P(406,230), P(174,240), P(126,530) })
            TurnArrow(arrows, spot);

        // The lower produce chicane offers a pickup. The shortcut trades that pickup for time.
        PickupPositions = new[] { P(369,552,1.92f), P(769,429,.77f), P(705,599,.77f), P(167,391,1.47f) };
        AuthorRace(race, finish, new[]
        {
            new TrackRaceAuthoring.Gate(P(819,323), 13.0f, height: 4f, lateralOffset: 3.1f),
            new TrackRaceAuthoring.Gate(P(598,343), 13.4f),
            new TrackRaceAuthoring.Gate(P(518,456), 12.4f),
            new TrackRaceAuthoring.Gate(P(312,218), 13.4f),
            new TrackRaceAuthoring.Gate(P(125,427), 18.5f, lateralOffset: 1.0f),
            new TrackRaceAuthoring.Gate(finish, 19f, height: 5f)
        });
    }

    private void BuildFloor()
    {
        Transform root = Group("Grocery tile and chilled aisle");
        const float left = 47, right = 929, back = 151, front = 730;
        Material dry = TiledFloor("Worn grocery tiles", new Color(.64f, .60f, .50f), new Vector2(15, 10), 632);
        Slab(root, "Retail floor", P(187, back), P(right, front), dry, TrackSurfaceKind.CuttingMat);
        Material sideTile = Material("Grocery perimeter tile", new Color(.60f, .55f, .46f), .32f);
        Slab(root, "Back left floor", P(left, back), P(187, 307), sideTile, TrackSurfaceKind.CuttingMat);
        Slab(root, "Checkout corner floor", P(left, 516), P(187, front), sideTile, TrackSurfaceKind.CuttingMat);
        Slab(root, "Ice under open freezers", P(left, 307), P(187, 516), frost, TrackSurfaceKind.Metal, .78f);
        foreach (float x in new[] { left, right })
            Box(root, "Grocery wall", P(x, 440.5f, 4f), new Vector3(.44f, 8f, 579f * UnitsPerSketchUnit), frame, solid: true);
        foreach (float y in new[] { back, front })
            Box(root, "Grocery wall", P(488, y, 4f), new Vector3(882f * UnitsPerSketchUnit, 8f, .44f), frame, solid: true);
        // The underside encloses the store at car height and leaves the layout visible from above.
        Piece(root, "Market ceiling", PrimitiveType.Quad, P(488, 440.5f, 8f),
            new Vector3(882f * UnitsPerSketchUnit, 579f * UnitsPerSketchUnit, 1f), frame,
            Quaternion.Euler(-90f, 0f, 0f));
        Box(root, "Rear painted wall stripe", P(488, back + 2f, 1.98f),
            new Vector3(874f * UnitsPerSketchUnit, .25f, .052f), red);

    }

    internal const string FixtureFolder = "Assets/Art/Models/MarketFixtures";

    internal static void BuildFixtures(Transform parent)
    {
        var meshes = AssetDatabase.LoadAllAssetsAtPath(FixtureFolder + "/MarketFixtures.fbx")
            .Concat(AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Models/MarketDepartments/MarketDepartments.fbx"))
            .OfType<Mesh>().ToDictionary(mesh => mesh.name);
        var palette = AssetDatabase.LoadAssetAtPath<Material>(FixtureFolder + "/MarketPalette.mat");
        var coldCases = AssetDatabase.LoadAssetAtPath<Material>(FixtureFolder + "/MarketColdCases.mat");
        if (palette == null || coldCases == null) throw new InvalidOperationException("Missing supermarket fixture materials.");
        Transform fixtures = TrackRaceAuthoring.Node(parent, "Market fixtures", Vector3.zero, Quaternion.identity);

        // The four underlying slabs retain their distinct grip and drivable colliders.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Quad);
        floor.name = "Worn tile and freezer frost";
        floor.transform.SetParent(fixtures, false);
        floor.transform.SetLocalPositionAndRotation(P(488, 440.5f, .002f), Quaternion.Euler(90, 0, 0));
        floor.transform.localScale = new Vector3(882 * UnitsPerSketchUnit, 579 * UnitsPerSketchUnit, 1);
        UnityEngine.Object.DestroyImmediate(floor.GetComponent<Collider>());
        floor.GetComponent<MeshRenderer>().sharedMaterial =
            AssetDatabase.LoadAssetAtPath<Material>(FixtureFolder + "/MarketFloor.mat");
        floor.AddComponent<TrackAuthoringVisual>().Configure(false);
        foreach (string name in new[] { "Retail floor", "Back left floor", "Checkout corner floor", "Ice under open freezers" })
            parent.Find("Grocery tile and chilled aisle/" + name).GetComponent<MeshRenderer>().enabled = false;

        // Dimensions are in world metres. Each shared Blender mesh has a floor-level pivot.
        void Place(string name, Vector3 at, float yaw, Vector3 size, bool solid = true)
        {
            size = Vector3.Scale(size, new Vector3(LayoutScale, 1f, LayoutScale));
            Mesh mesh = meshes[name];
            var item = new GameObject(name);
            item.transform.SetParent(fixtures, false);
            Vector3 bounds = mesh.bounds.size;
            item.transform.localScale = new Vector3(size.x / bounds.x, size.y / bounds.y, size.z / bounds.z);
            item.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            Vector3 foot = mesh.bounds.center - Vector3.up * bounds.y * .5f;
            item.transform.localPosition = at - item.transform.localRotation * Vector3.Scale(foot, item.transform.localScale);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            item.AddComponent<MeshRenderer>().sharedMaterial = name == "PolarFreezer" ? coldCases : palette;
            item.AddComponent<TrackAuthoringVisual>().Configure(solid, width: .012f);
            if (solid)
            {
                var collider = item.AddComponent<BoxCollider>();
                collider.center = mesh.bounds.center;
                collider.size = bounds;
            }
        }

        // Long gondolas divide the aisles. Their endcaps sit outside the steering arcs.
        foreach (float y in new[] { 290f, 355f, 420f, 485f })
            Place("PantryGondola", P(266,y), 0, new Vector3(14.8f,5.3f,3.25f));
        foreach (float y in new[] { 317f, 394f, 471f })
            Place("PantryGondola", P(350,y), 90, new Vector3(9.9f,5.3f,5.3f));
        foreach (float y in new[] { 225f, 297f, 369f })
            Place("PantryGondola", P(507,y), 90, new Vector3(9.3f,5.3f,4.8f));
        Place("DeliveryPallet", P(507,174), 0, new Vector3(5.5f,2.35f,3.8f));
        foreach (float y in new[] { 282f, 375f, 468f })
            Place("PantryGondola", P(680,y), 90, new Vector3(12f,5.3f,6.4f));
        foreach (float y in new[] { 375f, 444f })
            Place("PantryGondola", P(725,y), 0, new Vector3(5.5f,5.3f,3.2f));
        foreach (float x in new[] { 410f, 480f, 550f, 620f, 658f })
            Place("PantryGondola", P(x,521), 0, new Vector3(9f,5.3f,3.2f));

        string[] harvest = { "CitrusBin", "OrchardBin", "AppleBin" };
        for (int i = 0; i < 10; i++)
            Place(harvest[i % 3], P(895,221+39*i), -90, new Vector3(4.9f,1.7f,2.65f));
        for (int i = 0; i < 4; i++)
            Place(harvest[i % 3], P(832,394+i*27), 90, new Vector3(3.45f,1.35f,4.2f));

        foreach (float y in new[] { 329f, 368f, 407f, 446f, 485f })
        {
            Place("PolarFreezer", P(65,y), 90, new Vector3(5.05f,5.0f,1.75f));
            Place("PolarFreezer", P(201,y), -90, new Vector3(5.05f,5.0f,1.75f));
        }
        foreach (float y in CheckoutRows)
            Place("CheckoutBelt", P(369,y), 90, new Vector3(7.6f,1.15f,2.6f), false);
        for (int i = 0; i < 4; i++)
        {
            Place("WireTrolley", P(716+i*16,553+i%2*3), 90, new Vector3(1.55f,2.05f,2.24f));
            Place("WireTrolley", P(817+i*15,679+i%2*4), 12, new Vector3(1.55f,2.05f,2.24f));
        }
        foreach (float y in new[] { 548f, 601f, 654f })
            Place("PetDisplay", P(66,y), -90, new Vector3(6.8f,4.2f,2.3f));
        foreach (float y in new[] { 201f, 248f, 288f })
            Place("ButcherDisplay", P(64,y), -90, new Vector3(6f,4.2f,2.3f));
        foreach (float y in new[] { 610f, 637f })
            Place("DoorstepPalm", P(906,y), 0, new Vector3(2.55f,3.1f,2.55f));

        foreach (float x in new[] { 201f, 296f, 378f, 493f, 595f, 740f, 845f })
            Place("DeliveryPallet", P(x,171), 0, new Vector3(4.3f,2.35f,2.85f));
        Place("ButcherSign", P(126,160,5.55f), 0, new Vector3(8f,1.8f,.35f), false);
        Place("ToySign", P(360,160,5.55f), 0, new Vector3(8f,1.8f,.35f), false);
        Place("PetSign", P(343,715,5.55f), 180, new Vector3(8f,1.8f,.35f), false);
        foreach (float x in new[] { 110f, 155f })
            Place("ButcherDisplay", P(x,177), 0, new Vector3(6f,4.2f,2.3f));
        foreach (float x in new[] { 318f, 363f })
            Place("ToyDisplay", P(x,177), 0, new Vector3(6f,4.2f,2.3f));
        foreach (float x in new[] { 300f, 345f, 390f })
            Place("PetDisplay", P(x,707), 180, new Vector3(6f,4.2f,2.3f));
        Place("HarvestBoard", P(904,424), -90, new Vector3(6,4.65f,.34f));
        Place("PolarBoard", P(58,405), 90, new Vector3(6,4.45f,.34f));
        Place("TillBoard", P(474,709), 0, new Vector3(7,4.8f,.34f));
        foreach (var corner in new[] { P(78,189), P(894,186), P(889,675), P(91,668) })
            Place("DoorstepPalm", corner, 0, new Vector3(2.85f,3.55f,2.85f));
        for (int i = 0; i < 4; i++)
        {
            Place("MarketPendant", P(918,268+94*i,3.05f), 90, new Vector3(1.65f,1.2f,2.1f), false);
            Place("MarketPendant", P(59,267+94*i,3.05f), -90, new Vector3(1.65f,1.2f,2.1f), false);
        }
        foreach (float x in new[] { 156f, 301f, 446f, 591f, 736f, 881f })
        {
            Place("MarketPendant", P(x,164,3.05f), 180, new Vector3(1.65f,1.2f,2.1f), false);
            Place("ClubBunting", P(x-37,156,2.55f), 0, new Vector3(13,1.05f,.12f), false);
        }
    }

    private void BuildProduce()
    {
        Transform root = Group("Produce shortcut and chicane");
        const float width = 4.9f;
        Props.Ramp(root, "Produce takeoff", P(866,509), P(866,468,1.10f), width);
        Slab(root, "Raised produce landing deck", P(866,460,1.10f) - new Vector3(width / 2f, 0, 0),
            P(866,380,1.10f) + new Vector3(width / 2f, 0, 0), shelf, TrackSurfaceKind.WorkbenchWood);
        Box(root, "Produce deck crate fascia", P(866,420,.39f),
            new Vector3(width, .78f, 80f * UnitsPerSketchUnit), goods[0], solid: true);
        Props.Ramp(root, "Produce descent toward checkpoint", P(866,380,1.10f), P(852,342), width);
        Props.Crate(root, P(821,472), new Vector3(2.55f, .8f, 3f));
        Props.Crate(root, P(821,448), new Vector3(2.55f, .8f, 3f));
    }

    private static readonly float[] CheckoutRows = { 552f, 598f, 639f };

    private void BuildCheckout()
    {
        Transform root = Group("Checkout lanes and jumps");
        foreach (float y in CheckoutRows)
        {
            const float width = 3.35f;
            Props.Ramp(root, "Checkout approach", P(320,y), P(339,y,1.15f), width);
            Box(root, "Checkout belt driving surface", P(369,y,1.05f),
                new Vector3(60f * UnitsPerSketchUnit,.2f,width), DarkTape, drive: TrackSurfaceKind.WorkbenchWood);
            Box(root, "Checkout belt cabinet collider", P(369,y,.475f),
                new Vector3(60f * UnitsPerSketchUnit,.95f,width), shelf, solid: true);
            Props.Ramp(root, "Checkout launch", P(399,y,1.15f), P(418,y,1.65f), width);
        }
    }

    private void BuildFreezers()
    {
        Transform root = Group("Freezer spills and jump lines");
        Props.Ramp(root, "Left freezer entrance jump", P(92,305), P(92,326,.72f), 3.1f);
        Props.Ramp(root, "Right freezer jump", P(167,366), P(167,392,.70f), 3.1f);
        Props.Ramp(root, "Left freezer exit jump", P(94,454), P(94,476,.72f), 3.1f);
        foreach (var spill in new[]
        {
            (X: 87, Y: 337), (X: 167, Y: 406), (X: 174, Y: 421), (X: 92, Y: 487)
        })
        {
            Box(root, "Fallen frozen product", P(spill.X,spill.Y,.14f), new Vector3(1.4f,.28f,.86f),
                goods[1], Quaternion.Euler(0, 21f, 0), solid: true);
            Box(root, "Spilled frozen product", P(spill.X + 8,spill.Y + 4,.19f), new Vector3(.9f,.38f,1.06f),
                goods[2], Quaternion.Euler(0, -23f, 0), solid: true);
        }
    }

    private void BuildLighting()
    {
        Transform root = Group("Market section lighting");
        foreach (var (name, position, color, range, intensity) in new[]
        {
            ("Checkout", P(340, 616, 7.3f), new Color(1f, .85f, .71f), 24f, 1.72f),
            ("Produce", P(826, 410, 7.3f), new Color(1f, .93f, .80f), 24f, 1.85f),
            ("Pantry", P(570, 300, 7.3f), new Color(1f, .97f, .88f), 25f, 1.62f),
            ("Toys", P(360, 205, 7.3f), new Color(1f, .90f, .72f), 18f, 1.56f),
            ("Freezers", P(130, 410, 7.3f), new Color(.56f, .77f, 1f), 24f, 2.15f)
        })
        {
            GameObject lamp = new GameObject(name + " light");
            lamp.transform.SetParent(root, false);
            lamp.transform.localPosition = position;
            Light light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }
    }
}
