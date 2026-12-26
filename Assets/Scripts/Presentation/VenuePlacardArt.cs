using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    internal enum VenuePlacardStyle { Club = 0, Greenhouse = 1, Stockroom = 2, Cafe = 3, Trail = 4 }

    /// <summary>Original painted surfaces for signs made from each venue's everyday equipment.</summary>
    internal static class VenuePlacardArt
    {
        private const int Ink = 0;
        private const int Panel = 1;
        private const int Frame = 2;
        private const int Cream = 3;
        private const int Accent = 4;
        private const int Detail = 5;
        private const int Swatches = 8;

        internal static string SiteNotice(VenuePlacardStyle style) => style switch
        {
            VenuePlacardStyle.Greenhouse => "ROOFTOP GROWERS  /  LAST WATERING AT DUSK",
            VenuePlacardStyle.Stockroom => "NIGHT STOCK  /  KEEP COLD ROOM SHUT",
            VenuePlacardStyle.Cafe => "TERRACE CAFÉ  /  LAST ORDERS AT SUNSET",
            VenuePlacardStyle.Trail => "GUARDAPARQUES  /  CUIDA EL SENDERO",
            _ => null
        };

        internal static Texture2D CreatePalette(VenuePlacardStyle style, Color accent)
        {
            (Color32 panel, Color32 frame, Color32 detail) = style switch
            {
                VenuePlacardStyle.Greenhouse => (Paint(37, 75, 55), Paint(137, 91, 63), Paint(112, 151, 86)),
                VenuePlacardStyle.Stockroom => (Paint(31, 54, 82), Paint(135, 159, 175), Paint(209, 146, 66)),
                VenuePlacardStyle.Cafe => (Paint(58, 37, 49), Paint(162, 106, 62), Paint(177, 79, 58)),
                VenuePlacardStyle.Trail => (Paint(57, 66, 47), Paint(124, 83, 53), Paint(117, 137, 79)),
                _ => (Paint(34, 53, 49), Paint(60, 92, 78), Paint(82, 113, 96))
            };
            var palette = new Texture2D(Swatches, 1, TextureFormat.RGBA32, false)
            {
                name = "Venue sign paint swatches",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            palette.SetPixels32(new[]
            {
                Paint(24, 24, 29), panel, frame, Paint(244, 222, 178), (Color32)accent, detail, default, default
            });
            palette.Apply(false, true);
            return palette;
        }

        internal static Mesh CreateBoard(VenuePlacardStyle style, Vector2 size)
        {
            float left = -size.x * .5f;
            float bottom = -size.y * .5f;
            var art = new PaintedMesh();
            art.Block(left, bottom, size.x, size.y, 0f, .075f, Ink);
            if (style == VenuePlacardStyle.Club)
            {
                art.Face(left, bottom, size.x, size.y, -.003f, Panel);
                return art.Create("Club placard face");
            }

            float rim = size.y * .04f;
            art.Face(left + rim, bottom + rim, size.x - 2f * rim, size.y - 2f * rim, -.003f, Frame);
            art.Face(left + 2f * rim, bottom + 2f * rim, size.x - 4f * rim, size.y - 4f * rim, -.006f, Panel);

            float panelLeft = size.x * .29f;
            art.Face(panelLeft, bottom + 2f * rim, rim * .57f, size.y - 4f * rim, -.009f, Frame);
            art.Face(left + .10f * size.y, bottom + .14f * size.y, panelLeft - left - .20f * size.y,
                rim * .48f, -.009f, Accent);

            float crestLeft = left + .11f * size.y;
            float crestTop = size.y * .31f;
            float check = size.y * .071f;
            for (int cell = 0; cell < 4; cell++)
            {
                float y = crestTop - ((cell & 1) + 1) * check;
                art.Face(crestLeft + cell * check, y, check, check, -.009f, Cream);
            }

            float center = size.x * .388f;
            float mark = size.y;
            switch (style)
            {
                case VenuePlacardStyle.Greenhouse:
                    art.Block(center - .145f * mark, -.20f * mark, .29f * mark, .08f * mark, -.034f, -.009f, Detail);
                    art.Triangle(new(center - .115f * mark, -.13f * mark), new(center + .115f * mark, -.13f * mark),
                        new(center + .075f * mark, -.29f * mark), -.022f, Accent);
                    art.Triangle(new(center - .115f * mark, -.13f * mark), new(center + .075f * mark, -.29f * mark),
                        new(center - .075f * mark, -.29f * mark), -.022f, Accent);
                    break;
                case VenuePlacardStyle.Stockroom:
                    art.Block(center - .25f * mark, -.14f * mark, .5f * mark, .39f * mark, -.032f, -.009f, Cream);
                    for (int stripe = 0; stripe < 7; stripe++)
                        art.Face(center + (stripe - 3.5f) * .057f * mark, .018f * mark,
                            (stripe % 3 == 0 ? .037f : .019f) * mark, .147f * mark, -.034f, Ink);
                    art.Face(center - .21f * mark, -.092f * mark, .14f * mark, .04f * mark, -.034f, Detail);
                    break;
                case VenuePlacardStyle.Cafe:
                    art.Block(center - .19f * mark, -.28f * mark, .4f * mark, .027f * mark, -.062f, -.01f, Accent);
                    art.Block(center + .116f * mark, -.204f * mark, .087f * mark, .11f * mark, -.039f, -.006f, Detail);
                    art.Face(center + .145f * mark, -.177f * mark, .032f * mark, .057f * mark, -.042f, Panel);
                    art.Block(center - .136f * mark, -.24f * mark, .28f * mark, .208f * mark, -.054f, -.01f, Cream);
                    art.Face(center - .123f * mark, -.065f * mark, .257f * mark, .016f * mark, -.057f, Detail);
                    break;
                case VenuePlacardStyle.Trail:
                    art.Face(center - .239f * mark, .09f * mark, .38f * mark, .056f * mark, -.009f, Accent);
                    art.Triangle(new(center + .08f * mark, .23f * mark), new(center + .239f * mark, .12f * mark),
                        new(center + .08f * mark, .006f * mark), -.009f, Accent);
                    art.Triangle(new(center - .231f * mark, -.12f * mark), new(center - .137f * mark, .059f * mark),
                        new(center - .043f * mark, -.12f * mark), -.009f, Detail);
                    break;
            }
            return art.Create("Painted venue placard");
        }

        internal static Mesh CreateMovingDetail(VenuePlacardStyle style, Vector2 size, out Vector3 position)
        {
            position = new Vector3(size.x * .388f, 0f, -.067f);
            float mark = size.y;
            var art = new PaintedMesh();
            switch (style)
            {
                case VenuePlacardStyle.Greenhouse:
                    position.y = -.111f * mark;
                    art.Block(-.013f * mark, 0f, .026f * mark, .39f * mark, 0f, .02f, Detail);
                    art.Triangle(new(0f, .30f * mark), new(.177f * mark, .42f * mark),
                        new(.12f * mark, .275f * mark), -.005f, Detail, true);
                    art.Triangle(new(0f, .20f * mark), new(-.211f * mark, .32f * mark),
                        new(-.124f * mark, .18f * mark), -.004f, Accent, true);
                    art.Triangle(new(0f, .13f * mark), new(.145f * mark, .22f * mark),
                        new(.10f * mark, .10f * mark), -.003f, Detail, true);
                    return art.Create("Windowsill planter leaves");
                case VenuePlacardStyle.Stockroom:
                    position.y = -.06f * mark;
                    art.Block(-.139f * mark, -.255f * mark, .278f * mark, .255f * mark, 0f, .009f, Cream);
                    art.Face(-.073f * mark, -.148f * mark, .146f * mark, .053f * mark, -.003f, Detail);
                    art.Face(-.093f * mark, -.204f * mark, .186f * mark, .025f * mark, -.003f, Panel);
                    return art.Create("Clipped stock-count ticket");
                case VenuePlacardStyle.Cafe:
                    position.y = .296f * mark;
                    art.Block(-.052f * mark, -.095f * mark, .104f * mark, .095f * mark, 0f, .027f, Frame);
                    art.Block(-.12f * mark, -.241f * mark, .24f * mark, .152f * mark, -.021f, .02f, Accent);
                    art.Face(-.081f * mark, -.195f * mark, .162f * mark, .053f * mark, -.023f, Cream);
                    return art.Create("Amber terrace lantern");
                case VenuePlacardStyle.Trail:
                    position.x += .052f * mark;
                    position.y = -.024f * mark;
                    art.Block(-.108f * mark, -.115f * mark, .216f * mark, .115f * mark, 0f, .016f, Cream);
                    art.Triangle(new(-.108f * mark, -.115f * mark), new(0f, -.303f * mark),
                        new(.108f * mark, -.115f * mark), 0f, Accent, true);
                    return art.Create("Trail survey ribbon");
                default:
                    return null;
            }
        }

        private static Color32 Paint(byte red, byte green, byte blue) => new(red, green, blue, 255);

        private sealed class PaintedMesh
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector2> coordinates = new();
            private readonly List<int> indices = new();

            internal void Face(float x, float y, float width, float height, float z, int paint) => Quad(
                new(x, y, z), new(x, y + height, z), new(x + width, y + height, z), new(x + width, y, z), paint);

            internal void Triangle(Vector2 a, Vector2 b, Vector2 c, float z, int paint, bool twoSided = false)
            {
                bool clockwise = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x) < 0f;
                var first = new Vector3(a.x, a.y, z);
                var second = new Vector3(b.x, b.y, z);
                var third = new Vector3(c.x, c.y, z);
                AddTriangle(first, clockwise ? second : third, clockwise ? third : second, paint);
                if (twoSided) AddTriangle(first, clockwise ? third : second, clockwise ? second : third, paint);
            }

            internal void Block(float x, float y, float width, float height, float front, float back, int paint)
            {
                float right = x + width;
                float top = y + height;
                Face(x, y, width, height, front, paint);
                Quad(new(x, y, back), new(right, y, back), new(right, top, back), new(x, top, back), paint);
                Quad(new(x, y, front), new(x, y, back), new(x, top, back), new(x, top, front), paint);
                Quad(new(right, y, back), new(right, y, front), new(right, top, front), new(right, top, back), paint);
                Quad(new(x, top, front), new(x, top, back), new(right, top, back), new(right, top, front), paint);
                Quad(new(x, y, back), new(x, y, front), new(right, y, front), new(right, y, back), paint);
            }

            internal Mesh Create(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, coordinates);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                return mesh;
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int paint)
            {
                int start = vertices.Count;
                AddVertex(a, paint);
                AddVertex(b, paint);
                AddVertex(c, paint);
                AddVertex(d, paint);
                indices.Add(start);
                indices.Add(start + 1);
                indices.Add(start + 2);
                indices.Add(start);
                indices.Add(start + 2);
                indices.Add(start + 3);
            }

            private void AddTriangle(Vector3 a, Vector3 b, Vector3 c, int paint)
            {
                int start = vertices.Count;
                AddVertex(a, paint);
                AddVertex(b, paint);
                AddVertex(c, paint);
                indices.Add(start);
                indices.Add(start + 1);
                indices.Add(start + 2);
            }

            private void AddVertex(Vector3 vertex, int paint)
            {
                vertices.Add(vertex);
                coordinates.Add(new Vector2((paint + .5f) / Swatches, .5f));
            }
        }
    }
}
