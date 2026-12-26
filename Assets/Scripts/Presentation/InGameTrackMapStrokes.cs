using System.Collections.Generic;
using UnityEngine;

namespace Presentation
{
    // IMGUI rotates around a different origin inside a scaled clip group. Draw
    // the strokes in map coordinates and submit a single axis-aligned texture.
    internal sealed class InGameTrackMapStrokes
    {
        private List<(Vector2 a, Vector2 b, float width, Color32 color, bool roundStart, bool roundEnd)> strokes = new();
        private List<(Vector2 a, Vector2 b, float width, Color32 color, bool roundStart, bool roundEnd)> previous = new();
        private Texture2D texture;
        private Color32[] pixels;

        public void Begin() => strokes.Clear();

        public void Add(Vector2 a, Vector2 b, float width, Color color, bool roundStart, bool roundEnd) =>
            strokes.Add((a, b, width, (Color32)color, roundStart, roundEnd));

        public void Draw(Rect rect)
        {
            if (strokes.Count == 0) return;
            int width = Mathf.CeilToInt(rect.width);
            int height = Mathf.CeilToInt(rect.height);
            bool resized = texture == null || texture.width != width || texture.height != height;
            if (resized)
            {
                Release();
                texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
                };
                pixels = new Color32[width * height];
            }
            if (resized || !MatchesPrevious())
            {
                System.Array.Clear(pixels, 0, pixels.Length);
                foreach (var stroke in strokes)
                    Rasterize(stroke.a, stroke.b, stroke.width, stroke.color, stroke.roundStart, stroke.roundEnd);
                texture.SetPixels32(pixels);
                texture.Apply(false);
                (strokes, previous) = (previous, strokes);
            }
            GUI.DrawTexture(rect, texture);
        }

        private bool MatchesPrevious()
        {
            if (previous.Count != strokes.Count) return false;
            for (int i = 0; i < strokes.Count; i++)
                if (!strokes[i].Equals(previous[i])) return false;
            return true;
        }

        private void Rasterize(Vector2 a, Vector2 b, float width, Color32 color, bool roundStart, bool roundEnd)
        {
            float radius = width / 2f;
            float radiusSquared = radius * radius;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius));
            int x1 = Mathf.Min(texture.width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius));
            int y1 = Mathf.Min(texture.height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius));
            Vector2 delta = b - a;
            float lengthSquared = delta.sqrMagnitude;
            if (lengthSquared < .0001f) return;
            for (int y = y0; y <= y1; y++)
            {
                int row = (texture.height - 1 - y) * texture.width;
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 point = new(x + .5f, y + .5f);
                    float along = Vector2.Dot(point - a, delta) / lengthSquared;
                    if ((!roundStart && along < 0f) || (!roundEnd && along > 1f)) continue;
                    if ((point - (a + delta * Mathf.Clamp01(along))).sqrMagnitude <= radiusSquared)
                        pixels[row + x] = color;
                }
            }
        }

        public void Release()
        {
            if (texture != null) Object.Destroy(texture);
            texture = null;
        }
    }
}
