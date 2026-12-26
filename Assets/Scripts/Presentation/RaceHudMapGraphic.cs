using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Vehicle;

namespace Presentation
{
    /// <summary>Rasterizes the course when it changes. Racer markers move over the same projection.</summary>
    internal sealed class RaceHudMapGraphic : RawImage
    {
        private const int Resolution = 128;
        private Vector2 center;
        private float width;
        private Texture2D routeTexture;

        internal bool SetCourse(CameraCourseGuide course)
        {
            ReleaseTexture();
            IReadOnlyList<Vector3[]> segments = course?.PathSegments;
            width = 0f;
            Vector2 minimum = Vector2.one * float.PositiveInfinity;
            Vector2 maximum = Vector2.one * float.NegativeInfinity;
            if (segments != null)
                foreach (Vector3[] segment in segments)
                {
                    if (segment == null) continue;
                    foreach (Vector3 point in segment)
                    {
                        var p = new Vector2(point.x, point.z);
                        minimum = Vector2.Min(minimum, p);
                        maximum = Vector2.Max(maximum, p);
                    }
                }
            if (minimum.x <= maximum.x)
            {
                center = (minimum + maximum) * .5f;
                Vector2 size = maximum - minimum;
                width = Mathf.Max(size.x, size.y);
            }
            if (width <= .1f) return false;

            var pixels = new Color32[Resolution * Resolution];
            bool hasRoute = DrawRoute(segments, pixels, 3.5f, new Color32(12, 34, 28, 255));
            if (!hasRoute) return false;
            DrawRoute(segments, pixels, 2.1f, new Color32(177, 215, 192, 255));
            routeTexture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
            {
                name = "Minimap Course Line",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            routeTexture.SetPixels32(pixels);
            routeTexture.Apply(false);
            texture = routeTexture;
            return true;
        }

        internal Vector2 Plot(Vector3 world) => Project(world) * rectTransform.rect.width;

        private Vector2 Project(Vector3 world)
        {
            if (width <= .1f) return Vector2.zero;
            Vector2 offset = (new Vector2(world.x, world.z) - center) * (.86f / width);
            return new Vector2(Mathf.Clamp(offset.x, -.46f, .46f), Mathf.Clamp(offset.y, -.46f, .46f));
        }

        private Vector2 Pixel(Vector3 world) => (Project(world) + Vector2.one * .5f) * Resolution - Vector2.one * .5f;

        private bool DrawRoute(IReadOnlyList<Vector3[]> segments, Color32[] pixels, float radius, Color32 tint)
        {
            bool drawn = false;
            foreach (Vector3[] segment in segments)
            {
                if (segment == null || segment.Length < 2) continue;
                Vector2 previous = Pixel(segment[0]);
                for (int i = 1; i < segment.Length; i++)
                {
                    Vector2 current = Pixel(segment[i]);
                    Vector2 path = current - previous;
                    if (path.sqrMagnitude <= .0001f) continue;
                    int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(previous.x, current.x) - radius));
                    int maxX = Mathf.Min(Resolution - 1, Mathf.CeilToInt(Mathf.Max(previous.x, current.x) + radius));
                    int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(previous.y, current.y) - radius));
                    int maxY = Mathf.Min(Resolution - 1, Mathf.CeilToInt(Mathf.Max(previous.y, current.y) + radius));
                    float inverseLengthSquared = 1f / path.sqrMagnitude;
                    for (int y = minY; y <= maxY; y++)
                    for (int x = minX; x <= maxX; x++)
                    {
                        Vector2 offset = new Vector2(x, y) - previous;
                        float along = Mathf.Clamp01(Vector2.Dot(offset, path) * inverseLengthSquared);
                        if ((offset - path * along).sqrMagnitude <= radius * radius)
                        {
                            pixels[y * Resolution + x] = tint;
                            drawn = true;
                        }
                    }
                    previous = current;
                }
            }
            return drawn;
        }

        protected override void OnDestroy()
        {
            ReleaseTexture();
            base.OnDestroy();
        }

        private void ReleaseTexture()
        {
            if (routeTexture == null) return;
            texture = null;
            if (Application.isPlaying) Destroy(routeTexture);
            else DestroyImmediate(routeTexture);
            routeTexture = null;
        }
    }

    internal sealed class RaceHudNavigation
    {
        private static readonly Vector2 TopRight = new(1, 1);
        private static readonly Vector2 Center = new(.5f, .5f);
        private static readonly Color OwnMarker = ClubMenuView.Orange;
        private readonly RectTransform panel, own, warning;
        private readonly RectTransform[] rivals = new RectTransform[3];
        private readonly RaceHudMapGraphic graphic;
        private CameraCourseGuide course;
        private bool hasMap;
        private float lastElapsed, wrongWaySeconds;
        private bool wrongWay;

        internal RaceHudNavigation(Transform viewport, float inset, bool split)
        {
            float side = split ? 122f : 162f;
            Color face = new Color32(19, 53, 43, 235);
            panel = RaceHudView.Panel("Course Map", viewport, TopRight, -inset, -inset, side, side + 17f,
                face, ClubMenuView.Paper);
            var path = new GameObject("Route", typeof(RectTransform), typeof(RaceHudMapGraphic));
            graphic = path.GetComponent<RaceHudMapGraphic>();
            graphic.raycastTarget = false;
            RectTransform route = graphic.rectTransform;
            route.SetParent(panel, false);
            route.sizeDelta = new Vector2(side, side);
            route.anchoredPosition = new Vector2(0f, -8.5f);
            RaceHudView.Text("Label", panel, new Vector2(0, 1), 9, 0, side - 18, 19, split ? 14 : 16,
                ClubMenuView.Cream).text = "COURSE";
            for (int i = 0; i < rivals.Length; i++)
            {
                rivals[i] = RaceHudView.Fill("Rival", route, Center, 0, 0, 6, 6, ClubMenuView.Cream);
                rivals[i].localRotation = Quaternion.Euler(0, 0, 45);
            }
            own = RaceHudView.Fill("Watched Racer", route, Center, 0, 0, 9, 9, OwnMarker);
            warning = RaceHudView.Panel("Wrong Way", viewport, new Vector2(.5f, .7f), 0, 0,
                split ? 198 : 280, split ? 43 : 54, ClubMenuView.Rust, ClubMenuView.Orange);
            RaceHudView.Text("Direction Warning", warning, Center, 0, 0, warning.sizeDelta.x - 16,
                warning.sizeDelta.y, split ? 25 : 32, ClubMenuView.Cream, TextAlignmentOptions.Center).text = "WRONG WAY";
            Hide();
        }

        internal void SetCourse(CameraCourseGuide value)
        {
            course = value;
            hasMap = graphic.SetCourse(value);
            Hide();
        }

        internal bool Update(Vector3 position, Vector3 velocity, int checkpoint,
            IReadOnlyList<Vector3> opponents, float elapsed, bool alerts)
        {
            float delta = Mathf.Clamp(elapsed - lastElapsed, 0f, .25f);
            if (elapsed < lastElapsed) wrongWaySeconds = 0f;
            lastElapsed = elapsed;
            RaceHudView.Show(panel, hasMap);
            if (hasMap)
            {
                own.anchoredPosition = graphic.Plot(position);
                for (int i = 0; i < rivals.Length; i++)
                {
                    bool visible = i < opponents.Count;
                    RaceHudView.Show(rivals[i], visible);
                    if (visible) rivals[i].anchoredPosition = graphic.Plot(opponents[i]);
                }
            }

            velocity.y = 0f;
            bool reversing = alerts && velocity.sqrMagnitude >= 9f &&
                course != null && course.TryGetTangent(checkpoint, position, out Vector3 direction) &&
                Vector3.Dot(velocity.normalized, direction) < -.60f;
            wrongWaySeconds = reversing ? Mathf.Min(1.1f, wrongWaySeconds + delta) : Mathf.Max(0f, wrongWaySeconds - delta * 2f);
            wrongWay = reversing && (wrongWay || wrongWaySeconds >= .85f);
            RaceHudView.Show(warning, wrongWay);
            return wrongWay;
        }

        internal void Hide()
        {
            lastElapsed = wrongWaySeconds = 0f;
            wrongWay = false;
            RaceHudView.Show(panel, false);
            RaceHudView.Show(warning, false);
        }
    }
}
