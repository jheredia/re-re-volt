using Presentation;
using UnityEditor;
using UnityEngine;

public static partial class GlasshouseRooftopAuthoring
{
    private sealed partial class Draft
    {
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
            for (int i = 0; i < 10; i++)
            {
                float angle = (-70f + i * 15.55f) * Mathf.Deg2Rad;
                Vector3 position = P(29 + Mathf.Cos(angle) * 10.4f, -10.5f + Mathf.Sin(angle) * 10.4f, .34f);
                Quaternion tangent = Quaternion.Euler(0, -angle * Mathf.Rad2Deg, 0);
                Box(parent, "Tall hairpin foam curb", position,
                    new Vector3(.92f, .68f, 1.28f), i % 2 == 0 ? cream : board, true, rotation: tangent);
            }

            for (int i = 0; i < 3; i++)
            {
                Transform sign = Group("Hairpin direction board", parent);
                sign.localPosition = P(40.5f - i * .53f, -13.1f + i * 3.35f);
                Box(sign, "Stand", P(0, 0, .77f), new Vector3(.14f, 1.54f, .15f), charcoal);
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

            int rampExit = Nearest(P(-15, 20, RoofHeight));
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
            for (int panel = 0; panel < 3; panel++)
            {
                float z = 11.9f - panel * 4.2f;
                Box(roofProps, "Solar feet", P(-13.32f, z, RoofHeight + .22f),
                    new Vector3(1.55f, .43f, 2.8f), charcoal);
                Box(roofProps, "Solar panel frame", P(-13.32f, z, RoofHeight + .48f),
                    new Vector3(2.25f, .16f, 3.1f), aluminum);
                Box(roofProps, "Photovoltaic surface", P(-13.32f, z, RoofHeight + .568f),
                    new Vector3(2.10f, .026f, 2.95f), cell);
                for (int i = 0; i < 6; i++)
                    Box(roofProps, "Solar busbar", P(-13.32f, z - 1.19f + i * .48f, RoofHeight + .587f),
                        new Vector3(2.07f, .010f, .017f), aluminum);
                for (int i = 0; i < 4; i++)
                    Box(roofProps, "Solar cell seam", P(-14.10f + i * .52f, z, RoofHeight + .586f),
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
            int lip = Nearest(P(-8, -9, RoofHeight));
            int landing = Nearest(P(-8, -17));
            GuardRoute(parent, lip, landing, "Drop guard");
            for (int i = 0; i < 3; i++)
            {
                float z = -9.65f - i * 3.43f;
                details.Planter(parent, P(-12.48f - i * .16f, z), 1.35f + i % 2 * .24f);

            }
            Box(parent, "Low landing planter", P(-12.2f, -19.1f, .39f),
                new Vector3(2.05f, .78f, 3.31f), green, true);
            LeafClump(parent, P(-12.2f, -19.1f, .8f), 1.05f, 49);
        }

        private void GuardRoute(Transform parent, int first, int last, string name)
        {
            for (int i = first; i < last; i += 3)
            foreach (int side in new[] { -1, 1 })
            {
                int next = Mathf.Min(last, i + 3);
                float offset = side * (LaneWidth * .5f + .09f);
                Vector3 a = route[i] + Vector3.Cross(Vector3.up, Direction(i)) * offset;
                Vector3 b = route[next] + Vector3.Cross(Vector3.up, Direction(next)) * offset;
                Vector3 delta = b - a;
                if (delta.sqrMagnitude < .001f) continue;
                Box(parent, name, (a + b) * .5f + Vector3.up * .20f,
                    new Vector3(.24f, .44f, delta.magnitude + .035f), green, true,
                    rotation: Quaternion.LookRotation(delta));
                Box(parent, "Ivory guard cap", (a + b) * .5f + Vector3.up * .44f,
                    new Vector3(.26f, .075f, delta.magnitude + .045f), cream,
                    rotation: Quaternion.LookRotation(delta));
            }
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
                float streak = Mathf.Pow(.5f + Mathf.Sin(x * 2.19f + v * .4f) * .5f, 9f) * rim * .13f;
                pixels[y * size + x] = new Color(.89f, .97f, .94f, .18f + corners * .24f + rim * .25f + streak);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            AssetDatabase.CreateAsset(texture, $"{SceneTrackManifest.SceneFolder}/{Id}/Glazing.asset");
            return texture;
        }
    }
}
