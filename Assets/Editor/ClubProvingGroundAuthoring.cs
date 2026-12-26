using System.Collections.Generic;
using Core;
using Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ClubProvingGroundAuthoring
{
    private const string Id = "club-proving-ground";
    private const int CheckpointCount = 8;
    private static readonly TrackDefinition Definition = new(Id, "CLUB PROVING GROUND",
        "250 M SPEED STRAIGHT, OPEN DRIFT PAD, JUMP LANES AND IMPACT TESTS",
        "CONCRETE / LOW-GRIP PAD / 8 CHECKPOINTS", 3, CheckpointCount, null,
        contentRevision: "proving-ground-v1");

    [MenuItem("Tools/ReReVolt/Tracks/Bake Club Proving Ground")]
    public static void Bake()
    {
        if (Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
            EditorSceneManager.OpenScene("Assets/Scenes/FrontEnd.unity", OpenSceneMode.Single);
        string path = Stage9CGeneratedTrackBakeCommand.Bake(Definition, (race, _, _) => new Draft(race));
        Debug.Log("[ProvingGround] Saved " + path);
    }

    private sealed class Draft : VenueTrackDraft
    {
        private const float FloorX = 177f;
        private const float FloorZ = 103f;
        private const float SouthStraight = -78f;
        private static readonly Vector3 Finish = P(-125f, SouthStraight);
        private readonly Material concrete, blue, yellow, red, rubber, ramp;

        internal Draft(RaceManager race) : base(Definition)
        {
            try
            {
                concrete = TiledFloor("Concrete apron", new Color(.30f, .34f, .35f), new Vector2(62f, 36f), 184);
                blue = Material("Blue course paint", new Color(.21f, .65f, .76f));
                yellow = Material("Amber hazard paint", new Color(.96f, .67f, .22f));
                red = Material("Impact red", new Color(.81f, .27f, .17f));
                rubber = Material("Rubber barriers", new Color(.105f, .13f, .15f));
                ramp = Material("Test ramp deck", new Color(.47f, .49f, .46f));

                BuildApron();
                BuildCircuit(race);
                BuildDriftPad();
                BuildJumps();
                BuildSlalom();
                BuildImpactLane();
                PickupPositions = new[] { P(-145f, -55f, .38f), P(-138f, -55f, .38f),
                    P(-131f, -55f, .38f), P(-124f, -55f, .38f) };
                Sign(Group("Club service bay"), "PICKUP TEST BAY", P(-135f, -51f),
                    Quaternion.identity, yellow, 12f);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static Vector3 P(float x, float z, float y = 0f) => new(x, y, z);

        private void BuildApron()
        {
            Transform area = Group("Concrete apron and flush low-grip insert");
            const float left = -25f, right = 69f, near = 25f, far = 49f;
            Floor("South apron", -FloorX, FloorX, -FloorZ, near, concrete);
            Floor("North apron", -FloorX, FloorX, far, FloorZ, concrete);
            Floor("West apron", -FloorX, left, near, far, concrete);
            Floor("East apron", right, FloorX, near, far, concrete);
            Floor("Low-grip insert", left, right, near, far, blue, .58f);
            Sign(area, "LOW GRIP", P(-23f, 52.5f), Quaternion.Euler(0f, 90f, 0f), blue, 8f);

            Transform perimeter = Group("Perimeter safety barriers");
            foreach (float side in new[] { -1f, 1f })
            {
                Barrier(perimeter, "Long perimeter barrier", P(0f, side * (FloorZ - .45f), .65f),
                    new Vector3(FloorX * 2f, 1.3f, .9f), rubber);
                Barrier(perimeter, "End perimeter barrier", P(side * (FloorX - .45f), 0f, .65f),
                    new Vector3(.9f, 1.3f, FloorZ * 2f), rubber);
                Box(perimeter, "Amber perimeter cap", P(0f, side * (FloorZ - .45f), 1.34f),
                    new Vector3(FloorX * 2f, .08f, .9f), yellow);
                Box(perimeter, "Amber end cap", P(side * (FloorX - .45f), 0f, 1.34f),
                    new Vector3(.9f, .08f, FloorZ * 2f), yellow);
            }

            void Floor(string name, float x0, float x1, float z0, float z1, Material material, float grip = 1f) =>
                Slab(area, name, P(x0, z0), P(x1, z1), material, TrackSurfaceKind.CuttingMat, grip);
        }

        private void BuildCircuit(RaceManager race)
        {
            Transform markings = Group("Timed circuit and braking distance boards");
            Route.Add(Finish);
            Line(P(125f, SouthStraight));
            Curve(P(141.5f, SouthStraight), P(155f, -64.5f), P(155f, -48f));
            Line(P(155f, 48f));
            Curve(P(155f, 64.5f), P(141.5f, 78f), P(125f, 78f));
            Line(P(76f, 78f));
            Curve(P(53f, 78f), P(46f, 57f), P(17f, 57f));
            Curve(P(-10f, 57f), P(-22f, 78f), P(-46f, 78f));
            Line(P(-125f, 78f));
            Curve(P(-141.5f, 78f), P(-155f, 64.5f), P(-155f, 48f));
            Line(P(-155f, -48f));
            Curve(P(-155f, -64.5f), P(-141.5f, SouthStraight), Finish);

            var dashes = new List<Matrix4x4>();
            float distance = 6f;
            for (int i = 1; i < Route.Count - 1; i++)
            {
                distance += Vector3.Distance(Route[i - 1], Route[i]);
                if (distance < 6f) continue;
                distance -= 6f;
                Vector3 forward = TrackRaceAuthoring.Direction(Route, i);
                Quaternion heading = Quaternion.LookRotation(forward);
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                foreach (float side in new[] { -9f, 9f })
                    dashes.Add(Matrix4x4.TRS(Route[i] + right * side + Vector3.up * .017f, heading,
                        new Vector3(.22f, .018f, 2.7f)));
            }
            RepeatedDetail(markings, "Blue outer circuit edge dashes", blue, dashes);
            foreach (int metres in new[] { 100, 75, 50, 25 })
            {
                float x = 125f - metres;
                Paint(markings, "Braking reference line", P(x, SouthStraight), new Vector2(.14f, 18f), yellow);
                Sign(markings, $"{metres} m", P(x, -89f), Quaternion.Euler(0f, 90f, 0f), yellow, 4.2f);
            }
            Sign(markings, "SPEED STRAIGHT", P(-124f, -92f), Quaternion.Euler(0f, 90f, 0f), blue, 12f);

            AuthorRace(race, Finish, new[]
            {
                new TrackRaceAuthoring.Gate(P(105f, SouthStraight), 18f),
                new TrackRaceAuthoring.Gate(P(155f, -38f), 18f),
                new TrackRaceAuthoring.Gate(P(155f, 42f), 18f),
                new TrackRaceAuthoring.Gate(P(77f, 78f), 18f),
                new TrackRaceAuthoring.Gate(P(17f, 57f), 12f),
                new TrackRaceAuthoring.Gate(P(-115f, 78f), 18f),
                new TrackRaceAuthoring.Gate(P(-155f, -43f), 18f),
                new TrackRaceAuthoring.Gate(Finish, 18f)
            });
        }

        private void BuildDriftPad()
        {
            Transform pad = Group("Open drift pad and figure eight");
            var paint = new List<Matrix4x4>();
            foreach (float x in new[] { -114f, -70f })
            foreach (float radius in new[] { 15f, 22f })
            {
                for (int mark = 0; mark < 30; mark++)
                {
                    float angle = mark * (2f * Mathf.PI / 30f);
                    Vector3 radial = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    Vector3 position = P(x, 0f, .018f) + radial * radius;
                    paint.Add(Matrix4x4.TRS(position, Quaternion.LookRotation(Vector3.Cross(Vector3.up, radial)),
                        new Vector3(.14f, .018f, 1.9f)));
                }
            }
            RepeatedDetail(pad, "Figure eight practice marks", yellow, paint);
            Sign(pad, "DRIFT PAD", P(-99f, 32f), Quaternion.identity, yellow, 10f);
        }

        private void BuildJumps()
        {
            Transform group = Group("Three jump lanes");
            JumpLane(group, -48f, "CREST", new[]
            {
                P(45f, -48f), P(47f, -48f), P(49f, -48f, .14f), P(52f, -48f, .65f)
            }, new[] { P(53.8f, -48f, .36f), P(58f, -48f) });
            JumpLane(group, -28f, "TABLETOP", new[]
            {
                P(42f, -28f), P(45f, -28f, .14f), P(50f, -28f, .88f), P(54f, -28f, 1.90f)
            }, new[]
            {
                P(54.04f, -28f, 1.22f), P(73f, -28f, 1.22f), P(80f, -28f, .82f), P(90f, -28f)
            });
            JumpLane(group, -8f, "GAP JUMP", new[]
            {
                P(40f, -8f), P(44f, -8f, .10f), P(50f, -8f, .85f), P(55f, -8f, 1.9f), P(59f, -8f, 3f)
            }, new[]
            {
                P(70f, -8f), P(79f, -8f, 1.1f), P(90f, -8f, 1.1f), P(100f, -8f, .55f), P(113f, -8f)
            });
        }

        private void JumpLane(Transform group, float z, string label, Vector3[] takeoff, Vector3[] landing = null)
        {
            Transform lane = Group(label, group);
            const float width = 12f;
            // Low-profile frame below each elevated deck makes its edges readable in a chase view.
            AddDeck(takeoff, "Takeoff");
            if (landing != null) AddDeck(landing, "Landing");
            Sign(lane, label, P(-32f, z + 9.7f), Quaternion.Euler(0f, 90f, 0f), yellow, 6.6f);
            foreach (float side in new[] { -1f, 1f })
                Paint(lane, "Jump lane paint", P(34f, z + side * 6.3f), new Vector2(142f, .15f), yellow);
            foreach (float x in new[] { -25f, -5f, 15f, 33f })
                Paint(lane, "Approach marker", P(x, z), new Vector2(.12f, 4f), LightTape);

            void AddDeck(Vector3[] profile, string name)
            {
                Deck(lane, $"{label} {name} driving surface", profile, width, ramp, TrackSurfaceKind.Metal);
                var edges = new List<Matrix4x4>();
                for (int i = 1; i < profile.Length; i++)
                {
                    Vector3 delta = profile[i] - profile[i - 1];
                    Vector3 mid = (profile[i] + profile[i - 1]) * .5f;
                    float supportHeight = Mathf.Min(profile[i - 1].y, profile[i].y) - .12f;
                    if (supportHeight > .15f)
                        Box(lane, "Deck support", new Vector3(mid.x, supportHeight * .5f, mid.z),
                            new Vector3(Mathf.Abs(delta.x) * .91f, supportHeight, 10.9f), rubber, solid: true);
                    foreach (float side in new[] { -1f, 1f })
                        edges.Add(Matrix4x4.TRS(mid + P(0f, side * 5.78f, .022f),
                            Quaternion.LookRotation(delta), new Vector3(.24f, .018f, delta.magnitude)));
                }
                RepeatedDetail(lane, $"{name} amber deck edges", yellow, edges);
            }
        }

        private void BuildSlalom()
        {
            Transform group = Group("Slalom and offset obstacle lane");
            Sign(group, "SLALOM", P(-30f, 21f), Quaternion.Euler(0f, 90f, 0f), yellow, 8f);
            for (int i = 0; i < 10; i++)
            {
                float x = -17f + i * 11f;
                float z = 12f + (i % 2 == 0 ? 2.5f : -2.5f);
                // Collidable bases have the same footprint as the visible practice markers.
                Barrier(group, "Slalom bumper", P(x, z, .29f), new Vector3(1.05f, .58f, 1.05f), rubber);
                Box(group, "High visibility slalom cap", P(x, z, .77f), new Vector3(.68f, .38f, .68f), yellow);
                Paint(group, "Slalom station tick", P(x, 18.8f), new Vector2(.19f, 1.1f), LightTape);
            }
            Paint(group, "Slalom lane edge", P(35f, 4.4f), new Vector2(130f, .14f), LightTape);
            Paint(group, "Slalom lane edge", P(35f, 19.8f), new Vector2(130f, .14f), LightTape);
        }

        private void BuildImpactLane()
        {
            Transform lane = Group("Side scrape and impact fixtures");
            Sign(lane, "IMPACT LANE", P(76f, 44f), Quaternion.Euler(0f, 90f, 0f), red, 10f);
            Barrier(lane, "Continuous scrape rail", P(112f, 29f, .57f), new Vector3(43f, 1.14f, .68f), rubber);
            Barrier(lane, "Square impact wall", P(135f, 38f, .63f), new Vector3(1.2f, 1.26f, 16f), red);
            Box(lane, "Scrape rail cap", P(112f, 29f, 1.16f), new Vector3(43f, .04f, .69f), red);
            for (int i = 0; i < 7; i++)
                Paint(lane, "Impact approach tape", P(119f + i * 1.6f, 38f), new Vector2(.18f, 10f), yellow);
        }

        private void Barrier(Transform parent, string label, Vector3 position, Vector3 size, Material material)
        {
            GameObject barrier = Box(parent, label, position, size, material, solid: true);
            barrier.layer = LayerMask.NameToLayer("TrackBarrier");
            barrier.AddComponent<TrackSurfaceMarker>().Configure(TrackSurfaceKind.Rubber);
        }

        private void Paint(Transform parent, string label, Vector3 position, Vector2 size, Material material) =>
            Box(parent, label, position + Vector3.up * .018f, new Vector3(size.x, .015f, size.y), material);

        private void Sign(Transform parent, string label, Vector3 position, Quaternion rotation, Material accent, float width)
        {
            Transform sign = TrackRaceAuthoring.Node(parent, label, position, rotation);
            Box(sign, "Field board", Vector3.up * 1.42f, new Vector3(width, 1.65f, .18f), rubber);
            Box(sign, "Painted header", Vector3.up * 2.12f, new Vector3(width, .17f, .20f), accent);
            foreach (float side in new[] { -1f, 1f })
                Box(sign, "Support", new Vector3(side * width * .42f, .67f, 0f), new Vector3(.16f, 1.34f, .17f), rubber);

            Transform glyphs = TrackRaceAuthoring.Node(sign, "Label", new Vector3(0f, 1.44f, -.10f), Quaternion.identity);
            var text = glyphs.gameObject.AddComponent<TextMesh>();
            text.text = label;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 80;
            text.fontStyle = FontStyle.Bold;
            text.characterSize = label.Length > 8 ? .09f : .112f;
            text.color = Cream;
            glyphs.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            glyphs.gameObject.AddComponent<TrackAuthoringVisual>().Configure(false, preserveMaterial: true);
        }
    }
}
