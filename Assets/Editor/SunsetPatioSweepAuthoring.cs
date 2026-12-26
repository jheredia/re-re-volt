using System.Collections.Generic;
using Core;
using Presentation;
using UnityEngine;

/// <summary>Wide café terrace with linked drift corners and a narrow raised planter cut.</summary>
internal sealed class SunsetPatioSweepAuthoring : VenueTrackDraft
{
    internal static readonly TrackDefinition Definition = new(TrackCatalog.PatioSweepId, "SUNSET PATIO SWEEP",
        "CAFÉ PROMENADE, TIMBER CREST AND PLANTER CUT", "TERRACOTTA / TIMBER CREST / 5 CHECKPOINTS",
        3, 5, null, contentRevision: "patio-v2");

    private readonly GardenDetailLibrary garden = new();
    private readonly Material stucco, rails, cedar, foliage, metal, wicker, canvas, awningStripe, darkSoil;
    private static Vector3 P(float x, float y, float height = 0f) => new((x - 468f) * .143f, height, (411f - y) * .143f);

    internal static ITrackRuntime Build(RaceManager race, Transform parent, VisualStyleController style)
    {
        var draft = new SunsetPatioSweepAuthoring();
        try { draft.BuildPatio(race); return draft; }
        catch { draft.Dispose(); throw; }
    }

    private SunsetPatioSweepAuthoring() : base(Definition)
    {
        stucco = Material("Old patio limestone", new Color(.77f,.67f,.49f));
        rails = Material("Clay and cream terrace kerbs", new Color(.65f,.31f,.19f));
        cedar = Material("Weathered pergola and deck timber", new Color(.49f,.31f,.17f));
        foliage = Material("Café planter leaves", new Color(.24f,.46f,.17f));
        metal = Material("Worn wrought iron", new Color(.21f,.26f,.20f));
        wicker = Material("Café woven cane", new Color(.59f,.43f,.26f));
        canvas = Material("Oat-colored umbrella canvas", new Color(.93f,.78f,.57f));
        awningStripe = Material("Terracotta umbrella stripes", new Color(.72f,.39f,.29f));
        darkSoil = Material("Dry potting mix", new Color(.28f,.21f,.16f));
    }

    private void BuildPatio(RaceManager race)
    {
        Vector3 finish = P(310,610);
        Route.Add(finish);
        Line(P(672,610));
        Curve(P(776,610), P(851,556), P(851,482));
        int crestStart = Route.Count - 1;
        Curve(P(851,457,.05f), P(847,431,.56f), P(835,406,.52f));
        Curve(P(824,379,.47f), P(810,348,.13f), P(796,331));
        int crestEnd = Route.Count - 1;
        Curve(P(765,297), P(765,240), P(730,210));
        Curve(P(689,177), P(637,186), P(599,217));
        Line(P(549,259));
        Curve(P(507,293), P(460,299), P(420,273));
        Line(P(345,222));
        Curve(P(289,185), P(217,194), P(175,232));
        Curve(P(135,266), P(124,309), P(156,344));
        Curve(P(185,374), P(232,369), P(247,416));
        Curve(P(263,469), P(177,465), P(154,512));
        Curve(P(128,569), P(153,610), P(209,610));
        Line(finish);

        Transform terrace = Group("Terrace paving and broad perimeter");
        Material tile = TiledFloor("Sun-fired patio tiles", new Color(.71f,.41f,.29f), new Vector2(18,12), 212);
        Slab(terrace, "Full terracotta terrace", P(49,146), P(947,733), tile, TrackSurfaceKind.CuttingMat);
        for (int side = -1; side <= 1; side += 2)
        {
            Box(terrace, "Limestone terrace edge", P(498 + side*449, 439.5f, .75f),
                new Vector3(.49f,1.50f,83.94f), stucco, solid:true);
            Box(terrace, "Limestone terrace edge", P(498,439.5f + side*293.5f,.75f),
                new Vector3(128.4f,1.50f,.49f), stucco, solid:true);
        }
        Deck(terrace, "Low timber sweeper crest", Route.GetRange(crestStart, crestEnd - crestStart + 1),
            10.55f, cedar, TrackSurfaceKind.WorkbenchWood);
        Kerbs(terrace, Route, _ => 5.25f, rails, (point,side) =>
        {
            if (side != 1) return false;
            float mapX = point.x / .143f + 468f;
            float mapY = 411f - point.z / .143f;
            // Two openings on the north side of the S link the raised planter path.
            return (mapX > 543f && mapX < 630f && mapY is > 193f and < 265f) ||
                   (mapX > 335f && mapX < 413f && mapY is > 210f and < 268f);
        });
        BuildShortcut();
        DressTerrace();
        Transform direction = Group("Chalk turn arrows");
        foreach (Vector3 p in new[] { P(500,610), P(822,526), P(830,405,.5f), P(707,194), P(575,236),
                     P(463,287), P(253,200), P(140,302), P(244,415), P(147,553) })
            TurnArrow(direction, p);

        PickupPositions = new[] { P(580,610,.78f), P(803,350,.86f), P(473,288,.78f), P(164,504,.78f) };
        AuthorRace(race, finish, new[]
        {
            new TrackRaceAuthoring.Gate(P(846,447,.28f), 10.3f),
            new TrackRaceAuthoring.Gate(P(656,191), 10.3f),
            new TrackRaceAuthoring.Gate(P(310,204), 10.3f),
            new TrackRaceAuthoring.Gate(P(149,540), 10.3f),
            new TrackRaceAuthoring.Gate(finish, 10.3f)
        });
    }

    private void BuildShortcut()
    {
        Transform cut = Group("Concealed one-car planter cut");
        var deck = new List<Vector3> { P(602,224) };
        TrackRaceAuthoring.Curve(deck, P(588,221,.20f), P(576,206,.85f), P(555,196,1.18f));
        TrackRaceAuthoring.Line(deck, P(446,196,1.18f));
        TrackRaceAuthoring.Curve(deck, P(426,196,1.18f), P(413,207,.97f), P(391,224,.59f));
        // The end is a free drop onto the main line well before checkpoint 03.
        Deck(cut, "Hidden ramp and planter track", deck, 3.15f, cedar, TrackSurfaceKind.WorkbenchWood);
        Box(cut, "Planter chassis underneath the shortcut",
            P(499,196,.44f), new Vector3(15.7f,.88f,3.5f), cedar, solid:true);
        for (int side = -1; side <= 1; side += 2)
        {
            Transform pocket = Group("Foliage beside the narrow cut", cut);
            Box(pocket, "Raised planter side wall", P(498,196 + side*16,.62f),
                new Vector3(16.2f,1.24f,.49f), rails, solid:true);
            for (int i = 0; i < 8; i++)
                garden.Plants(pocket, P(448 + i*14.2f,196 + side*20f,1.2f), .95f, 75 + i + side);
        }
        // A single plant masks the ramp from the approach without blocking the takeoff or race line.
        garden.Planter(cut, P(573,180), 1.32f);
        garden.Planter(cut, P(421,182), 1.10f);
    }

    private void DressTerrace()
    {
        Transform plants = Group("Raised planter islands and flowering perimeter");
        RaisedBed(plants, P(350,391), 18.8f, 6.8f, 11);
        RaisedBed(plants, P(576,425), 18.4f, 8.6f, 33);
        RaisedBed(plants, P(728,448), 5.2f, 12.0f, 57);
        RaisedBed(plants, P(452,522), 22.8f, 4.7f, 91);
        for (int i = 0; i < 7; i++) garden.Planter(plants, P(109 + i*120,714), 1.42f);
        for (int i = 0; i < 6; i++) garden.Plants(plants, P(62,231 + i*70,.69f), 1.6f, 123+i);

        Transform cafe = Group("Café tables and chairs along the passing straight");
        for (int i = 0; i < 4; i++)
        {
            BistroSet(cafe, P(311 + i*94,552), i % 2 == 0);
            BistroSet(cafe, P(300 + i*103,683), true);
        }

        Transform pergola = Group("Timber pergola at the left return");
        // Open approach and exit, with feet set behind the roofed corner's kerbs.
        Vector3 center = P(175,320);
        for (int side = -1; side <= 1; side += 2)
        for (int longitudinal = -1; longitudinal <= 1; longitudinal += 2)
            Box(pergola, "Pergola post", center + new Vector3(side*6.3f,1.95f,longitudinal*3.5f),
                new Vector3(.32f,3.90f,.32f), cedar, solid:true);
        for (int side = -1; side <= 1; side += 2)
            Box(pergola, "Long pergola support", center + new Vector3(side*6.3f,4.01f,0),
                new Vector3(.29f,.35f,8.1f), cedar);
        var slats = new List<Matrix4x4>();
        for (int i = 0; i < 11; i++)
            slats.Add(Matrix4x4.TRS(center + new Vector3(0,4.24f,-4.05f + i*.81f),
                Quaternion.identity,new Vector3(13.8f,.18f,.25f)));
        RepeatedDetail(pergola, "Open pergola roof slats", cedar, slats);
    }

    private void RaisedBed(Transform parent, Vector3 center, float width, float depth, int seed)
    {
        Box(parent, "Raised bed with limestone coping", center + Vector3.up*.47f,
            new Vector3(width,.94f,depth), stucco, solid:true);
        Box(parent, "Bed surface", center + Vector3.up*.95f,
            new Vector3(width-.38f,.055f,depth-.42f), darkSoil);
        var leaves = new List<Matrix4x4>();
        int plants = Mathf.CeilToInt(width / 1.9f);
        for (int i = 0; i < plants; i++)
        {
            float x = (i+.5f)*width/plants - width*.5f;
            for (int row = 0; row < 2; row++)
                leaves.Add(Matrix4x4.TRS(center + new Vector3(x,1.15f+((i+seed)%3)*.11f,
                    (row-.5f)*depth*.54f), Quaternion.Euler(0, i*37, 0), new Vector3(1.55f,1.18f,1.35f)));
        }
        RepeatedDetail(parent, "Planting bed shrub canopy", foliage, leaves, PrimitiveType.Sphere);
    }

    private void BistroSet(Transform parent, Vector3 position, bool parasol)
    {
        Transform module = Group("Café bistro set", parent);
        module.localPosition = position;
        Piece(module, "Round timber table", PrimitiveType.Cylinder, new Vector3(0,1.59f,0),
            new Vector3(2.10f,.065f,2.10f), cedar, solid:true);
        Piece(module, "Wrought iron table base", PrimitiveType.Cylinder, new Vector3(0,.77f,0),
            new Vector3(.18f,.77f,.18f), metal, solid:true);
        var frames = new List<Matrix4x4>();
        var seats = new List<Matrix4x4>();
        for (int i = 0; i < 4; i++)
        {
            float angle = i*90f + 17f;
            Quaternion q = Quaternion.Euler(0, angle, 0);
            Vector3 x = q*Vector3.forward;
            frames.Add(Matrix4x4.TRS(x*1.92f + Vector3.up*.4f, q, new Vector3(.63f,.8f,.62f)));
            seats.Add(Matrix4x4.TRS(x*1.92f + Vector3.up*.81f, q, new Vector3(.74f,.13f,.73f)));
            seats.Add(Matrix4x4.TRS(x*2.20f + Vector3.up*1.10f, q, new Vector3(.74f,.51f,.105f)));
        }
        RepeatedDetail(module, "Chair frames", metal, frames);
        RepeatedDetail(module, "Woven seats and backs", wicker, seats);
        if (!parasol) return;
        Piece(module, "Umbrella pole", PrimitiveType.Cylinder, new Vector3(0,2.18f,0),
            new Vector3(.11f,2.18f,.11f), metal);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * 45f;
            Quaternion q = Quaternion.Euler(0, angle, 0);
            Box(module, "Overlapping umbrella fabric", q*new Vector3(0,0,.87f) + Vector3.up*3.97f,
                new Vector3(1.26f,.06f,1.94f), i % 2 == 0 ? canvas : awningStripe,
                q*Quaternion.Euler(14f,0,0));
        }
    }
}
