using System.Collections.Generic;
using Presentation;
using UnityEditor;
using UnityEngine;

public static partial class GlasshouseRooftopAuthoring
{
    private sealed partial class Draft
    {
        private void DressGreenhouseFrames(Transform parent, float westDoor, float eastDoor)
        {
            float length = eastDoor - westDoor;
            float center = (westDoor + eastDoor) * .5f;
            Material joinery = Mat("Weathered sage greenhouse trim", new Color(.28f, .37f, .29f));
            Material hardware = Mat("Aged bronze greenhouse hardware", new Color(.42f, .31f, .18f));
            var trim = new List<Matrix4x4>();
            var doorHardware = new List<Matrix4x4>();
            foreach (int side in new[] { -1, 1 })
            {
                float wallZ = -2f + 6.5f * side;
                foreach (float height in new[] { .62f, 1.56f, 2.64f, 3.82f })
                    trim.Add(Matrix4x4.TRS(P(center, wallZ, height), Quaternion.identity,
                        new Vector3(length + .13f, .073f, .126f)));
                for (int bay = 0; bay < 7; bay++)
                {
                    float x = westDoor + length * (bay + .5f) / 7f;
                    trim.Add(Matrix4x4.TRS(P(x, wallZ, 2.19f), Quaternion.identity,
                        new Vector3(.065f, 3.27f, .10f)));
                    trim.Add(Matrix4x4.TRS(P(x, -2f + 3.22f * side, 4.97f),
                        Quaternion.Euler(17f * side, 0f, 0f), new Vector3(.059f, .075f, 6.79f)));
                }
                for (int section = 1; section <= 3; section++)
                {
                    float width = section * 1.59f;
                    trim.Add(Matrix4x4.TRS(P(center, -2f + side * width, 5.96f - width * .30f),
                        Quaternion.identity, new Vector3(length + .14f, .061f, .075f)));
                }
            }

            foreach (float door in new[] { westDoor, eastDoor })
            foreach (int side in new[] { -1, 1 })
            {
                float outward = door == westDoor ? -1f : 1f;
                Transform leaf = Group("Open framed greenhouse door", parent);
                leaf.localPosition = P(door + outward * 1.11f, -2f + 4.28f * side);
                leaf.localRotation = Quaternion.Euler(0f, outward * 88f, 0f);
                Matrix4x4 doorMatrix = parent.worldToLocalMatrix * leaf.localToWorldMatrix;
                Box(leaf, "Painted lower door panel", P(0, 0, .62f), new Vector3(2.20f, 1.13f, .10f), joinery);
                Box(leaf, "Framed door glass", P(0, 0, 2.21f), new Vector3(2.16f, 2.1f, .044f), glass);
                for (int x = -1; x <= 1; x++)
                    trim.Add(doorMatrix * Matrix4x4.TRS(P(x * 1.12f, 0, 1.68f),
                        Quaternion.identity, new Vector3(x == 0 ? .061f : .111f, 3.28f, .14f)));
                foreach (float y in new[] { .07f, 1.18f, 2.24f, 3.30f })
                    trim.Add(doorMatrix * Matrix4x4.TRS(P(0, 0, y), Quaternion.identity,
                        new Vector3(2.3f, .085f, .14f)));
                doorHardware.Add(doorMatrix * Matrix4x4.TRS(P(-outward * .78f, -.093f, 1.08f),
                    Quaternion.identity, new Vector3(.25f, .057f, .059f)));
            }

            CombineTrim(parent, "Glazing bars, door rails and stiles", trim, joinery, outline: true);
            CombineTrim(parent, "Bronze door handles", doorHardware, hardware);
        }

        private void DressClubPits(Transform parent)
        {
            Material canvas = Mat("Faded ochre canvas", new Color(.68f, .53f, .30f));
            Material radio = Mat("Black molded radio housing", new Color(.045f, .052f, .049f));
            Material tape = Mat("Equipment yellow tape", new Color(.78f, .57f, .17f));
            Box(parent, "Transmitter grip", P(-5.48f, -24.29f, 1.42f),
                new Vector3(.19f, .34f, .24f), radio, rotation: Quaternion.Euler(0f, -23f, -19f));
            Shape(parent, "Transmitter steering wheel", PrimitiveType.Cylinder, P(-5.34f, -24.35f, 1.62f),
                new Vector3(.29f, .05f, .29f), radio, rotation: Quaternion.Euler(0f, 0f, 90f));
            Box(parent, "Pit tool mat", P(-6.55f, -23.53f, 1.291f),
                new Vector3(1.1f, .014f, .62f), charcoal);
            for (int index = 0; index < 3; index++)
                Box(parent, "Color coded hex driver", P(-6.83f + index * .22f, -23.51f, 1.335f),
                    new Vector3(.061f, .052f, .33f - index * .022f), index % 2 == 0 ? tape : cream);
            var poles = new List<Matrix4x4>();
            var cloth = new List<Vector3>();
            for (int index = 0; index < 4; index++)
            {
                float x = -22.6f + index % 2 * 5.6f;
                float z = -26.16f + index / 2 * 3.02f;
                float height = 3.05f + index % 2 * .37f;
                poles.Add(Matrix4x4.TRS(P(x, z, height * .5f), Quaternion.identity, new Vector3(.085f, height, .085f)));
                cloth.Add(P(x, z, height));
            }
            cloth.Add(P(-19.8f, -24.6f, 2.92f));
            int[] faces = { 0, 2, 4, 2, 3, 4, 3, 1, 4, 1, 0, 4 };
            var shade = new Mesh { name = "Stretched club canvas", vertices = cloth.ToArray(), triangles = faces };
            shade.RecalculateNormals();
            shade.RecalculateBounds();
            canvas.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            AddPropMesh(parent, "Canvas awning", shade, canvas, true);
            PlantBed(parent, "Pit awning herb boxes", -20.2f, -24.8f, 4.8f, 1.24f);

            var bunting = new Mesh { name = "Club pennants" };
            var flags = new List<Vector3>();
            var pennants = new List<int>();
            Vector3 lastKnot = P(-22.6f, -23.12f, 3.10f);
            for (int i = 0; i < 9; i++)
            {
                float x = -22.46f + i * .62f;
                float y = 3.10f + i * .044f - Mathf.Sin(i * Mathf.PI / 8f) * .24f;
                int vertex = flags.Count;
                Vector3 knot = P(x, -23.12f, y);
                AddBuntingLine(lastKnot, knot);
                lastKnot = knot;
                flags.Add(knot);
                flags.Add(P(x + .39f, -23.12f, y + .022f));
                flags.Add(P(x + .25f, -23.04f - (i % 2) * .09f, y - .38f));
                pennants.AddRange(new[] { vertex, vertex + 1, vertex + 2 });
            }
            AddBuntingLine(lastKnot, P(-17f, -23.12f, 3.47f));
            CombineTrim(parent, "Canvas shade poles and bunting cord", poles, charcoal);
            bunting.SetVertices(flags);
            bunting.SetTriangles(pennants, 0);
            bunting.RecalculateNormals();
            Material pennant = Mat("Faded festival bunting", new Color(.68f, .49f, .20f));
            pennant.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            AddPropMesh(parent, "Pennants along the pit canopy", bunting, pennant, false);

            void AddBuntingLine(Vector3 a, Vector3 b)
            {
                Vector3 segment = b - a;
                poles.Add(Matrix4x4.TRS((a + b) * .5f, Quaternion.FromToRotation(Vector3.right, segment),
                    new Vector3(segment.magnitude + .02f, .027f, .027f)));
            }
        }

        private void DressParapetVines(Transform parent)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var random = new System.Random(921);
            foreach (float x in new[] { -38f, -26f, -14f, 2.1f, 12.5f, 25f, 37f })
            foreach (int edge in new[] { -1, 1 })
            for (int vine = 0; vine < 7; vine++)
            {
                float length = .72f + (float)random.NextDouble() * 1.8f;
                float start = x - 1.25f + vine * .40f;
                for (int i = 0; i < 12; i++)
                {
                    float t = i / 12f;
                    float side = i % 2 == 0 ? -1f : 1f;
                    float leafX = start + Mathf.Sin(i * .54f + vine) * .19f;
                    float y = 1.38f - t * length;
                    float z = (edge < 0 ? -27.09f : MainNorthEdge - .02f) + edge * (.024f * i % .09f);
                    float width = Mathf.Lerp(.29f, .10f, t);
                    int index = vertices.Count;
                    vertices.Add(P(leafX, z, y));
                    vertices.Add(P(leafX + side * width * .57f, z + edge * .062f, y + width * .12f));
                    vertices.Add(P(leafX + side * width, z + edge * .04f, y - width * .53f));
                    vertices.Add(P(leafX + side * width * .50f, z + edge * .031f, y - width * .60f));
                    triangles.AddRange(new[] { index, index + 1, index + 2, index, index + 2, index + 3 });
                }
            }
            var foliage = new Mesh { name = "Parapet ivy leaves" };
            foliage.SetVertices(vertices);
            foliage.SetTriangles(triangles, 0);
            foliage.RecalculateNormals();
            Material leaf = Mat("Parapet ivy", new Color(.26f, .37f, .13f));
            leaf.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            AddPropMesh(parent, "Trailing ivy on the parapet", foliage, leaf, false);
        }

        private void CombineTrim(Transform parent, string name, List<Matrix4x4> pieces, Material material,
            bool castShadows = true, bool outline = false)
        {
            // Join repeated detail into one draw group for the shared material.
            Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var copies = new CombineInstance[pieces.Count];
            for (int i = 0; i < pieces.Count; i++)
                copies[i] = new CombineInstance { mesh = cube, transform = pieces[i] };
            var combined = new Mesh { name = name };
            combined.CombineMeshes(copies, true, true);
            Renderer renderer = AddPropMesh(parent, name, combined, material, castShadows);
            if (outline) renderer.gameObject.AddComponent<TrackAuthoringVisual>().Configure(true);
        }

        private Renderer AddPropMesh(Transform parent, string name, Mesh mesh, Material material, bool castShadows)
        {
            transientAssets.Add(mesh);
            GameObject item = Group(name, parent).gameObject;
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            Renderer renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (!castShadows) renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return renderer;
        }

        private void DressOpening(Transform parent)
        {
            var plantWall = Group("Plant display alongside the opening straight", parent);
            for (int i = 0; i < 5; i++)
            {
                float x = 1.9f + i * 4.15f;
                float z = -12.6f + i % 2 * .85f;
                Box(plantWall, "Cedar trough", P(x, z, .44f), new Vector3(3.45f, .88f, 1.7f), wood, true);
                Box(plantWall, "Dark potting soil", P(x, z, .9f), new Vector3(3.2f, .066f, 1.43f), charcoal);
                for (int shrub = 0; shrub < 4; shrub++)
                    LeafClump(plantWall, P(x - 1.2f + shrub * .78f, z, .89f), .85f + shrub % 3 * .21f,
                        i * 19 + shrub);
                if (i % 2 == 0)
                    details.Crate(plantWall, P(x + 1.95f, z + .67f), new Vector3(.65f, .48f, .64f));
            }

            for (int i = 0; i < 11; i++)
            {
                var fixture = Group("Parapet lamp", parent);
                fixture.localPosition = P(-33 + i * 6.53f, -26.57f);
                Box(fixture, "Cast lamp housing", P(0, 0, 1.43f), new Vector3(.54f, .42f, .41f), green);
                Box(fixture, "Frosted lens", P(0, .22f, 1.41f), new Vector3(.42f, .23f, .035f), cream);
            }
        }

        private void DressHairpin(Transform parent)
        {
            Material board = Mat("Brick-red hairpin boards", new Color(.53f, .13f, .075f));
            for (int i = 0; i < 3; i++)
            {
                Transform sign = Group("Hairpin direction board", parent);
                sign.localPosition = P(43.26f, -14f + i * 3.7f);
                Box(sign, "Wall bracket", P(.10f, 0, 1.35f), new Vector3(.24f, .65f, .19f), charcoal);
                Box(sign, "Red backing", P(0, 0, 1.65f), new Vector3(.14f, 1.17f, 2.50f), board);
                Box(sign, "Left arrow upper", P(-.08f, .24f, 1.87f), new Vector3(.037f, .18f, .69f),
                    cream, rotation: Quaternion.Euler(44, 0, 0));
                Box(sign, "Left arrow lower", P(-.08f, .24f, 1.42f), new Vector3(.037f, .18f, .69f),
                    cream, rotation: Quaternion.Euler(-44, 0, 0));
            }

            for (int i = 0; i < 12; i++)
            foreach (float z in new[] { PassingLeftEdge, PassingRightEdge })
                Box(parent, "Passing straight edge tape", P(5.6f + i * 1.93f, z, .018f),
                    new Vector3(1.26f, .016f, .17f), cream);
            for (int i = 0; i < 3; i++)
            {
                details.Planter(parent, P(30.1f - i * 1.4f, -9.4f - i * 1.1f), 1.3f - i * .13f);

            }
        }

        private void DressUnderpass(Transform parent)
        {
            Transform wing = Group("Potting wing underpass and closed storage", parent);
            float columnHeight = RoofHeight - .38f;
            foreach (float x in new[] { -14.85f, -2.65f })
            foreach (float z in new[] { -8.7f, -6.6f, 2.8f, 9f, 14.35f })
                Box(wing, "Potting wing column", P(x, z, columnHeight * .5f),
                    new Vector3(.23f, columnHeight, .25f), green, true);

            // Bound the floor-level crossover and close off the shaded storage bays on either side.
            foreach (float z in new[] { -5.87f, 2.20f })
                Box(wing, "Underpass planting wall", P(-8.75f, z, .57f),
                    new Vector3(12.58f, 1.20f, .58f), green, true);
            foreach (float x in new[] { -14.78f, -2.72f })
            {
                Box(wing, "North storage slat wall", P(x, 9.2f, .62f),
                    new Vector3(.46f, 1.30f, 11.9f), wood, true);
                Box(wing, "South storage slat wall", P(x, -7.4f, .62f),
                    new Vector3(.46f, 1.30f, 3.10f), wood, true);
            }
            PlantBed(wing, "Shaded fern bed", -8.75f, 3.13f, 9.45f, 1.35f);
            PlantBed(wing, "Shaded seedling bed", -8.75f, -7.24f, 9.45f, 1.52f);
            Box(wing, "North storage end wall", P(-8.75f, 14.78f, .62f),
                new Vector3(12.52f, 1.30f, .46f), wood, true);
            Box(wing, "South storage end wall", P(-8.75f, -8.95f, .55f),
                new Vector3(12.52f, 1.16f, .46f), wood, true);
        }

        private void DressInterior(Transform parent)
        {
            Material tags = Mat("Plant labels", new Color(.92f, .78f, .38f));
            Material bins = Mat("Propagation tray", new Color(.22f, .27f, .16f));
            for (int i = 0; i < 6; i++)
            {
                float x = -.1f + i * 3.55f;
                float z = -1.16f + (i % 2) * .20f;
                float size = .76f + (i % 3) * .08f;
                details.Planter(parent, P(x, z), size);

                Box(parent, "Plant tag stake", P(x + .22f, z, .94f), new Vector3(.08f, 1.15f, .08f), wood);
                Box(parent, "Plant tag", P(x + .22f, z, 1.48f), new Vector3(.24f, .16f, .045f), tags);
            }

            foreach (float z in new[] { -7.55f, 3.55f })
            for (int i = 0; i < 4; i++)
            {
                float x = 2.4f + i * .96f;
                Box(parent, "Seedling tray", P(x, z, .825f), new Vector3(.79f, .14f, .39f), bins);
                for (int seedling = 0; seedling < 3; seedling++)
                    LeafClump(parent, P(x + (seedling - 1) * .23f, z, .92f), .23f, i + seedling);
            }

            for (int i = 0; i < 4; i++)
            {
                float x = 1.8f + i * 4.6f;
                Box(parent, "Potting shelf", P(x, 3.94f, 1.35f), new Vector3(2.2f, .11f, .65f), wood);
                for (int pot = 0; pot < 3; pot++)
                    details.Planter(parent, P(x - .73f + pot * .73f, 3.94f, 1.43f), .40f);
            }
            details.Crate(parent, P(15.2f, 3.2f), new Vector3(1.15f, .92f, 1.1f));
            details.Crate(parent, P(16.5f, 3.17f), new Vector3(.91f, .65f, 1.08f));
            details.Can(parent, P(1.2f, -7.81f, .74f), -14f, .94f);
            details.Can(parent, P(7.98f, 3.72f, 1.43f), 62f, .73f);
            details.HoseReel(parent, P(19.15f, 3.45f), 30f, .9f);
        }

        private void DressOutsideTurn(Transform parent)
        {
            int first = Nearest(P(-23, -2));
            int approach = Nearest(P(-34, 5));
            for (int i = first; i < approach; i += 3)
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 heading = Direction(i);
                Vector3 offset = Vector3.Cross(Vector3.up, heading) * side * (LaneWidth * .5f + .04f);
                Box(parent, "Tiled turn edge marker", route[i] + offset + Vector3.up * .018f,
                    new Vector3(.29f, .018f, .92f), side > 0 ? cream : green,
                    rotation: Quaternion.LookRotation(heading));
            }

            Transform fountain = Group("Turn island and stone fountain", parent);
            fountain.localPosition = P(-24.5f, 6.7f);
            details.Fountain(fountain, Vector3.zero);
            details.Can(fountain, P(2.58f, -.48f), 37f, 1.3f);
            details.Planter(fountain, P(2.9f, 1.65f), 1.17f);
            details.Planter(fountain, P(-2.61f, 1.79f), .98f);

            Transform services = Group("Closed fountain garden and ramp storage", parent);
            Box(services, "Garden boundary behind fountain", P(-22.35f, 9.95f, .49f),
                new Vector3(15.0f, 1.03f, .57f), green, true);
            Box(services, "Ramp storage boundary", P(-29.58f, 9.48f, .47f),
                new Vector3(.52f, .99f, 12.7f), green, true);
            Box(services, "Outer ramp storage boundary", P(-39.58f, 7.1f, .48f),
                new Vector3(4.45f, 1.02f, .55f), green, true);
            PlantBed(services, "Fountain garden planter", -18.3f, 3.55f, 7.45f, 1.96f);
            PlantBed(services, "Raised herb garden", -24.82f, 12.9f, 8.8f, 5.32f);
            PlantBed(services, "Storage side planter", -17.53f, 13.29f, 5.33f, 5.38f);
            for (int i = 0; i < 3; i++)
                details.Crate(services, P(-25 + i * 2.7f, 16.35f),
                    new Vector3(2.68f, .73f, 1.74f));

            int rampExit = Nearest(P(-18.1f, 19.2f, RoofHeight));
            GuardRoute(parent, approach, rampExit, "Crate climb guard");
            for (int i = 0; i < 3; i++)
            {
                float z = 7.5f + 3.1f * i;
                details.Crate(parent, P(-39.1f, z), new Vector3(1.36f, 1.13f + i * .12f, 1.4f));
                LeafClump(parent, P(-39.1f, z, 1.13f + i * .12f), .79f, i);
            }
        }

        private void DressRoofAndDrop(Transform parent)
        {
            Material cell = Mat("Photovoltaic blue", new Color(.096f, .168f, .26f));
            cell.SetFloat("_Smoothness", .64f);
            Material aluminum = Mat("Galvanized tool metal", new Color(.57f, .62f, .60f));
            Material handle = Mat("Orange tool grips", new Color(.89f, .35f, .094f));
            Transform roofProps = Group("Potting wing maintenance equipment", parent);
            for (int panel = 0; panel < 2; panel++)
            {
                float z = 5.2f - panel * 4.2f;
                Box(roofProps, "Solar feet", P(-3.48f, z, RoofHeight + .22f),
                    new Vector3(1.55f, .43f, 2.8f), charcoal);
                Box(roofProps, "Solar panel frame", P(-3.48f, z, RoofHeight + .48f),
                    new Vector3(2.25f, .16f, 3.1f), aluminum);
                Box(roofProps, "Photovoltaic surface", P(-3.48f, z, RoofHeight + .568f),
                    new Vector3(2.10f, .026f, 2.95f), cell);
                for (int i = 0; i < 6; i++)
                    Box(roofProps, "Solar busbar", P(-3.48f, z - 1.19f + i * .48f, RoofHeight + .587f),
                        new Vector3(2.07f, .010f, .017f), aluminum);
                for (int i = 0; i < 4; i++)
                    Box(roofProps, "Solar cell seam", P(-4.26f + i * .52f, z, RoofHeight + .586f),
                        new Vector3(.017f, .009f, 2.94f), aluminum);
            }
            details.Crate(roofProps, P(-3.14f, 2.7f, RoofHeight), new Vector3(.67f, .56f, 1.05f));
            Box(roofProps, "Forgotten hand trowel blade", P(-3.15f, -1.4f, RoofHeight + .028f),
                new Vector3(.28f, .048f, .60f), aluminum, rotation: Quaternion.Euler(0, 23f, 0));
            Box(roofProps, "Hand trowel handle", P(-3.33f, -1.94f, RoofHeight + .04f),
                new Vector3(.13f, .09f, .61f), handle, rotation: Quaternion.Euler(0, 23f, 0));
            details.HoseReel(roofProps, P(-13.13f, -.4f, RoofHeight), 22f, 1.15f);
            details.Can(roofProps, P(-12.64f, -2.08f, RoofHeight), -21f, 1.15f);
            details.HoseReel(parent, P(-14.4f, -15.5f), 145f, 1.35f);
            const float westGuardX = -8f - 8.55f * .5f;
            AddGuard(parent, "West drop guard", P(westGuardX, -9, RoofHeight), P(westGuardX, -17));
            for (int i = 0; i < 3; i++)
            {
                float z = -9.65f - i * 3.43f;
                details.Planter(parent, P(-13.34f - i * .16f, z), 1.35f + i % 2 * .24f);

            }
            Box(parent, "Low landing planter", P(-12.2f, -19.1f, .39f),
                new Vector3(2.05f, .78f, 3.31f), green, true);
            LeafClump(parent, P(-12.2f, -19.1f, .8f), 1.05f, 49);
        }

        private void GuardRoute(Transform parent, int first, int last, string name,
            float edgeOffset = LaneWidth * .5f + .09f)
        {
            for (int i = first; i < last; i += 3)
            foreach (int side in new[] { -1, 1 })
            {
                int next = Mathf.Min(last, i + 3);
                float offset = side * edgeOffset;
                Vector3 a = route[i] + Vector3.Cross(Vector3.up, Direction(i)) * offset;
                Vector3 b = route[next] + Vector3.Cross(Vector3.up, Direction(next)) * offset;
                AddGuard(parent, name, a, b);
            }
        }

        private void AddGuard(Transform parent, string name, Vector3 a, Vector3 b)
        {
            Vector3 delta = b - a;
            if (delta.sqrMagnitude < .001f) return;
            Quaternion heading = Quaternion.LookRotation(delta);
            Vector3 center = (a + b) * .5f;
            Box(parent, name, center + heading * Vector3.up * .16f,
                new Vector3(.26f, .48f, delta.magnitude + .16f), green, true, rotation: heading);
            Box(parent, "Ivory guard cap", center + heading * Vector3.up * .42f,
                new Vector3(.28f, .075f, delta.magnitude + .16f), cream, rotation: heading);
        }

        private void PlantBed(Transform parent, string name, float x, float z, float width, float depth)
        {
            Transform bed = Group(name, parent);
            bed.localPosition = P(x, z);
            Box(bed, "Painted planter box", P(0, 0, .37f), new Vector3(width, .76f, depth), green, true);
            Box(bed, "Potting soil", P(0, 0, .766f), new Vector3(width - .20f, .05f, depth - .20f), charcoal);
            int columns = Mathf.CeilToInt(width / 1.25f);
            int rows = Mathf.CeilToInt(depth / 1.45f);
            for (int i = 0; i < columns; i++)
            for (int j = 0; j < rows; j++)
                LeafClump(bed, P(width * ((i + .5f) / columns - .5f), depth * ((j + .5f) / rows - .5f), .79f),
                    .70f + (i + j) % 3 * .14f, 51 + i * 7 + j);
        }

        private void LeafClump(Transform parent, Vector3 position, float scale, int seed) =>
            details.Plants(parent, position, scale, seed);

        private static Texture2D GlassTexture()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
                { name = "Low haze greenhouse glass", wrapMode = TextureWrapMode.Clamp, anisoLevel = 8 };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (size - 1f), v = y / (size - 1f);
                float corners = Mathf.Clamp01((.1f - Mathf.Min(u, 1f - u)) * 7f);
                float rim = Mathf.Clamp01((.16f - Mathf.Min(v, 1f - v)) * 5f);
                float streak = Mathf.Pow(.5f + Mathf.Sin(x * 2.19f + v * .4f) * .5f, 9f) * rim * .10f;
                pixels[y * size + x] = new Color(.70f, .82f, .77f, .074f + corners * .18f + rim * .21f + streak);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            AssetDatabase.CreateAsset(texture, $"{SceneTrackManifest.SceneFolder}/{Id}/Glazing.asset");
            return texture;
        }
    }
}
