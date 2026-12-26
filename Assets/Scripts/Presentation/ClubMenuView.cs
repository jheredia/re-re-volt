using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Vehicle;

namespace Presentation
{
    /// <summary>The club's shared drawing and focus for offline and Relay screens.</summary>
    public sealed class ClubMenuView
    {
        public const float Width = 800, Height = 450;
        public static readonly Color Ink = new Color32(27, 37, 29, 255);
        public static readonly Color Cream = new Color32(247, 233, 198, 255);
        public static readonly Color Paper = new Color32(229, 208, 164, 255);
        public static readonly Color Orange = new Color32(255, 178, 63, 255);
        public static readonly Color Rust = new Color32(166, 56, 35, 255);
        public static readonly Color Green = new Color32(24, 62, 51, 255);
        private static readonly Color Dark = new Color32(14, 24, 18, 255);
        private static readonly Vector2 ScreenUp = new(0, -1);
        private static readonly Vector2 ScreenDown = new(0, 1);

        private readonly List<(string Id, Rect Bounds, Action<InputDevice> Activate)> targets = new();
        private readonly Dictionary<string, string> pageFocus = new();
        private readonly Dictionary<(string Id, Vector2 Direction), string> focusLinks = new();
        private readonly Dictionary<string, string> pickerAnchors = new();
        private readonly Dictionary<string, Texture2D> textures = new();
        private readonly Dictionary<string, TextAsset> courseLines = new();
        private readonly ClubMenuPreview previewStage;
        private GUIStyle label;
        private Vector2 mouse;
        private Vector2 pointerBefore;
        private Vector2 origin;
        private float scale;
        private bool pointerActive;
        private string page;
        private string firstTarget;
        private bool visible;
        private bool paused;
        private float rotationTime;
        private int lastRotationFrame = -1;

        internal ClubMenuView(ClubMenuPreview previewStage) => this.previewStage = previewStage;

        private static bool collectingTargetsOnly;
        private static bool Painting => !collectingTargetsOnly && Event.current?.type == EventType.Repaint;
        public int LastPaintedFrame { get; private set; } = -2;

        public string Focus => page != null && pageFocus.TryGetValue(page, out string id) ? id : firstTarget;
        public string Page => page;

        public void SetFocus(string screen, string id) => pageFocus[screen] = id;

        public void Hide()
        {
            visible = false;
            targets.Clear();
        }

        public void Draw(Action draw, bool overlay = false)
        {
            if (!Painting) return;
            LastPaintedFrame = Time.frameCount;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            Fill(new Rect(0, 0, Screen.width, Screen.height), overlay ? new Color(0, 0, 0, .54f) : Dark);
            Matrix4x4 canvas = CanvasMatrix(out origin, out scale);
            UpdatePointer();
            GUI.matrix = canvas;
            try { CollectTargets(draw); }
            finally { GUI.matrix = matrix; }
        }

        internal static Matrix4x4 CanvasMatrix(out Vector2 origin, out float scale)
        {
            scale = Mathf.Max(.01f, Mathf.Min(Screen.width / Width, Screen.height / Height));
            origin = new Vector2((Screen.width - Width * scale) / 2, (Screen.height - Height * scale) / 2);
            return Matrix4x4.TRS(origin, Quaternion.identity, new Vector3(scale, scale, 1));
        }

        // Input stays usable before the first repaint and in players without a visible surface.
        public void Collect(Action draw)
        {
            bool previous = collectingTargetsOnly;
            collectingTargetsOnly = true;
            try { CollectTargets(draw); }
            finally { collectingTargetsOnly = previous; }
        }

        private void CollectTargets(Action draw)
        {
            targets.Clear();
            focusLinks.Clear();
            firstTarget = null;
            visible = true;
            draw();
            if (page == null) return;
            if (firstTarget != null && !targets.Exists(target => target.Id == Focus)) pageFocus[page] = firstTarget;
        }

        public void ScreenPage(string key, string title, string context)
        {
            page = key;
            Tile(new Rect(0, 0, Width, Height), Texture("Art/Stage8/WorkbenchSurface", false), Dark);
            Fill(new Rect(0, 0, Width, Height), new Color(0.09f, .07f, .04f, .65f));
            Tile(new Rect(0, 0, Width, 47), Texture("Art/Stage8/CuttingMatRoad", false), Green);
            Fill(new Rect(0, 0, Width, 47), new Color(0.06f, .13f, .09f, .46f));
            Fill(new Rect(0, 46, Width, 2), Dark);
            Checkers(23, 18, Cream);
            Text(new Rect(57, 4, 480, 42), title, 27, Cream, true);
            Text(new Rect(513, 8, 263, 30), context, 14, Cream, true, TextAnchor.MiddleRight);
        }

        internal void OverlayPage(string key) => page = key;

        public void Footer(string confirm = "Confirm", bool back = true, string move = "D-pad / Arrows  Move")
        {
            Fill(new Rect(0, 412, Width, 38), Dark);
            Fill(new Rect(0, 412, Width, 1), Green);
            Text(new Rect(22, 413, 310, 35), move, 14, Cream, true);
            Text(new Rect(312, 413, 246, 35), "A / Enter  " + confirm, 14, Cream, true);
            if (back) Text(new Rect(565, 413, 127, 35), "B / Esc  Back", 14, Cream, true);
            Text(new Rect(691, 413, 90, 35), "Mouse  Click", 14, Cream, true);
        }

        public void Card(Rect rect, Color fill)
        {
            Fill(new Rect(rect.x + 3, rect.y + 5, rect.width, rect.height), Dark);
            Fill(rect, fill);
            Border(rect, Dark, 1);
        }

        public void Tape(Rect rect)
        {
            if (!Painting) return;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(-5, rect.center);
            Fill(rect, new Color32(232, 191, 112, 255));
            GUI.matrix = matrix;
        }

        public void Text(Rect rect, string text, int size, Color color, bool bold = false,
            TextAnchor alignment = TextAnchor.MiddleLeft, bool wrap = false)
        {
            if (!Painting) return;
            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset() };
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = alignment;
            label.wordWrap = wrap;
            label.clipping = TextClipping.Clip;
            label.normal.textColor = color;
            label.hover.textColor = color;
            GUI.Label(rect, text ?? string.Empty, label);
        }

        public void Button(string id, Rect rect, string text, Action click, bool enabled = true,
            int fontSize = 15, bool selected = false) => Button(id, rect, text, _ => click(), enabled, fontSize, selected);

        public void Button(string id, Rect rect, string text, Action<InputDevice> click, bool enabled = true,
            int fontSize = 15, bool selected = false)
        {
            bool focused = Target(id, rect, click, enabled);
            Fill(rect, focused ? Orange : selected ? new Color32(202, 213, 169, 255) : enabled ? Cream : Paper);
            Border(rect, focused ? Ink : new Color32(112, 101, 73, 255), 1);
            if (focused) Border(new Rect(rect.x - 2, rect.y - 2, rect.width + 4, rect.height + 4), Orange, 2);
            if (pageFocus.TryGetValue(page, out string current) && current == id && enabled)
                Fill(new Rect(rect.x, rect.y, 3, rect.height), Rust);
            bool compact = rect.width < 40;
            Text(new Rect(rect.x + (compact ? 2 : 8), rect.y, rect.width - (compact ? 4 : 15), rect.height),
                text, fontSize, enabled ? Ink : new Color32(89, 78, 59, 255), true,
                compact ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
        }

        internal void MainChoice(string id, Rect rect, string text, Action<InputDevice> activate, bool secondary = false)
        {
            bool focused = Target(id, rect, activate);
            Fill(rect, focused ? new Color32(248, 219, 155, 255) : Cream);
            if (focused) Fill(new Rect(rect.x, rect.y + 3, 4, rect.height - 6), Rust);
            else Fill(new Rect(rect.x, rect.yMax - 1, rect.width, 1), Paper);
            Text(new Rect(rect.x + 10, rect.y, rect.width - 20, rect.height), text,
                secondary ? 14 : 18, Ink, !secondary);
            if (secondary)
                Text(new Rect(rect.xMax - 40, rect.y, 32, rect.height), "F9", 13, Rust, true, TextAnchor.MiddleRight);
        }

        private bool Target(string id, Rect rect, Action<InputDevice> activate, bool enabled = true)
        {
            if (!enabled) return false;
            firstTarget ??= id;
            targets.Add((id, rect, activate));
            return Focus == id || Hovered(rect);
        }

        private void UpdatePointer()
        {
            if (Mouse.current == null) { pointerActive = false; return; }
            Vector2 pointer = Mouse.current.position.ReadValue();
            if (pointer != pointerBefore) pointerActive = true;
            pointerBefore = pointer;
            mouse = (new Vector2(pointer.x, Screen.height - pointer.y) - origin) / scale;
        }

        private bool Hovered(Rect rect) => pointerActive && rect.Contains(mouse);

        public bool Click()
        {
            if (!visible) return false;
            UpdatePointer();
            pointerActive = true;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                if (!targets[i].Bounds.Contains(mouse)) continue;
                return Activate(i, null);
            }
            return false;
        }

        public bool Confirm(InputDevice device)
        {
            pointerActive = false;
            int index = targets.FindIndex(target => target.Id == Focus);
            return Activate(index, device);
        }

        private bool Activate(int index, InputDevice device)
        {
            if (!visible || index < 0 || index >= targets.Count) return false;
            var target = targets[index];
            pageFocus[page] = target.Id;
            pointerActive = false;
            target.Activate(device);
            Hide();
            return true;
        }

        public void Move(Vector2 direction)
        {
            if (!visible || targets.Count == 0 || direction == Vector2.zero) return;
            pointerActive = false;
            if (Focus is { } focus && focusLinks.TryGetValue((focus, direction), out string neighbor))
            {
                SetFocus(page, neighbor);
                return;
            }
            int origin = targets.FindIndex(target => target.Id == Focus);
            if (origin < 0) { pageFocus[page] = targets[0].Id; return; }
            Rect source = targets[origin].Bounds;
            int best = -1;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < targets.Count; i++)
            {
                Rect candidate = targets[i].Bounds;
                Vector2 offset = candidate.center - source.center;
                float forward = Vector2.Dot(direction, offset);
                if (forward < 1) continue;
                float centerOffset = Mathf.Abs(direction.x * offset.y - direction.y * offset.x);
                float gap = direction.x == 0
                    ? Mathf.Max(0, Mathf.Max(source.xMin - candidate.xMax, candidate.xMin - source.xMax))
                    : direction.y == 0
                        ? Mathf.Max(0, Mathf.Max(source.yMin - candidate.yMax, candidate.yMin - source.yMax))
                        : centerOffset;
                float score = forward + 3 * gap + .05f * centerOffset;
                if (score >= bestScore) continue;
                best = i;
                bestScore = score;
            }
            if (best >= 0) pageFocus[page] = targets[best].Id;
        }

        private string PickerAnchor(string prefix)
        {
            if (Focus is { } focus && focus.StartsWith(prefix, StringComparison.Ordinal))
                pickerAnchors[page] = focus;
            return pickerAnchors.TryGetValue(page, out string anchor) ? anchor : null;
        }

        public void DrawTracks(string key, string context, IReadOnlyList<TrackDefinition> tracks, string selectedId,
            string message, bool readOnly, bool canCommit, Action<string> commit, Action back,
            Action shareDraft = null)
        {
            ScreenPage(key, "CHOOSE TRACK", context);
            const int tracksPerPage = 3;
            string anchor = PickerAnchor("track-");
            int selected = 0, preview = -1;
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i].Id == selectedId) selected = i;
                if (anchor == "track-" + tracks[i].Id) preview = i;
            }
            if (preview < 0) preview = selected;
            int first = preview / tracksPerPage * tracksPerPage;
            int end = Mathf.Min(first + tracksPerPage, tracks.Count);
            for (int i = first; i < end; i++)
            {
                if (Hovered(new Rect(20 + (i - first) * 257, 323, 245, 69))) preview = i;
            }
            TrackDefinition track = tracks[preview];
            string assetId = track.BaseTrackId ?? track.Id;
            Card(new Rect(20, 62, 495, 244), Cream);
            Texture2D still = Texture("track-" + assetId);
            Rect picture = new Rect(27, 69, 481, 173);
            if (still != null) Tile(picture, still, Green);
            else
            {
                Tile(picture, Texture("Art/Stage8/CuttingMatRoad", false), Green);
                Tile(new Rect(105, 71, 326, 170), Texture("route-" + assetId), Color.clear, ScaleMode.ScaleToFit);
            }
            Tape(new Rect(28, 62, 70, 12));
            bool pointToPoint = track.RaceFormat == TrackRaceFormat.PointToPoint;
            float formatX = pointToPoint ? 379f : 433f;
            Text(new Rect(31, 243, formatX - 33f, 30), TrackTitle(track), 21, Ink, true);
            Text(new Rect(formatX, 243, 500f - formatX, 30), track.RaceFormatLabel, 13, Rust, true);
            Text(new Rect(31, 275, 467, 26), message ?? DrivingNote(track), 13,
                message == null ? Ink : Rust, message != null, wrap: true);

            var map = new Rect(528, 62, 252, 244);
            Tile(map, Texture("Art/Stage8/CuttingMatRoad", false), Green);
            Fill(map, new Color(0, 0, 0, .30f));
            Border(map, Dark, 2);
            Text(new Rect(542, 69, 222, 30), "RACING LINE", 18, Cream, true);
            if (!readOnly)
            {
                string otherDirection = track.BaseTrackId ?? TrackCatalog.ReverseId(track.Id);
                for (int i = 0; i < tracks.Count; i++)
                {
                    if (tracks[i].Id != otherDirection || !tracks[i].IsAvailable) continue;
                    string previewCard = "track-" + track.Id;
                    Button("direction", new Rect(663, 70, 104, 27), track.IsReversed ? "View Forward" : "View Reverse",
                        () => SetFocus(key, "track-" + otherDirection));
                    focusLinks[(previewCard, ScreenUp)] = "direction";
                    focusLinks[("direction", ScreenDown)] = previewCard;
                    break;
                }
            }
            TextAsset courseLine = CourseLine(assetId);
            if (courseLine != null)
            {
                if (Painting)
                {
                    float elapsed = RotationTime();
                    Texture animated = previewStage.Course(track.Id, courseLine, pointToPoint, elapsed * 65f, elapsed,
                        track.IsReversed);
                    Tile(new Rect(535, 102, 237, 159), animated ?? Texture("route-" + assetId),
                        Color.clear, ScaleMode.ScaleToFit);
                }
                if (pointToPoint)
                {
                    Fill(new Rect(543, 269, 12, 4), Cream);
                    Text(new Rect(560, 261, 42, 28), "Start", 13, Cream);
                    Checkers(607, 269, Cream);
                    Text(new Rect(637, 261, 51, 28), "Finish", 13, Cream);
                }
                else
                {
                    Checkers(543, 271, Cream);
                    Text(new Rect(574, 261, 101, 28), "Start / finish", 13, Cream);
                }
                Button("motion", new Rect(690, 261, 76, 28), paused ? "Play" : "Pause", () => paused = !paused);
            }
            else Text(new Rect(541, 125, 226, 95), track.PreviewMetadata, 15, Cream, wrap: true);
            if (readOnly) Text(new Rect(541, 291, 230, 15), "Track set by host", 12, Cream, true);
            for (int i = first; i < end; i++)
            {
                TrackDefinition entry = tracks[i];
                string id = "track-" + entry.Id;
                focusLinks[(id, Vector2.left)] = "track-" + tracks[Mathf.Max(0, i - 1)].Id;
                focusLinks[(id, Vector2.right)] = "track-" + tracks[Mathf.Min(tracks.Count - 1, i + 1)].Id;
                var rect = new Rect(20 + (i - first) * 257, 323, 245, 69);
                bool focus = Target(id, rect, _ =>
                {
                    if (!readOnly && canCommit && entry.IsAvailable) commit(entry.Id);
                });
                Card(rect, focus ? Orange : Cream);
                if (focus) Border(new Rect(rect.x - 2, rect.y - 2, rect.width + 4, rect.height + 4), Orange, 2);
                Fill(new Rect(rect.x + 6, rect.y + 7, 63, 54), Green);
                Tile(new Rect(rect.x + 7, rect.y + 8, 61, 52), Texture("route-" + (entry.BaseTrackId ?? entry.Id)),
                    Color.clear, ScaleMode.ScaleToFit);
                Text(new Rect(rect.x + 76, rect.y + 5, 161, 34), TrackTitle(entry), 14, Ink, true, wrap: true);
                Text(new Rect(rect.x + 76, rect.y + 37, 161, 22), !entry.IsAvailable ? "Unavailable" :
                    entry.Id == selectedId ? "Selected" : entry.IsReversed ? "Reverse direction" : TrackHint(entry.Id), 12, Ink);
            }
            if (first > 0)
            {
                string firstTrack = "track-" + tracks[first].Id;
                string previousTrack = "track-" + tracks[first - 1].Id;
                Button("prev", new Rect(22, 391, 151, 21), "‹ Previous tracks", () => SetFocus(key, previousTrack));
                focusLinks[(firstTrack, ScreenDown)] = "prev";
                focusLinks[("prev", Vector2.left)] = previousTrack;
                focusLinks[("prev", Vector2.right)] = focusLinks[("prev", ScreenUp)] = firstTrack;
            }
            if (end < tracks.Count)
            {
                string lastTrack = "track-" + tracks[end - 1].Id;
                string nextTrack = "track-" + tracks[end].Id;
                Button("next", new Rect(640, 391, 138, 21), "More tracks ›", () => SetFocus(key, nextTrack));
                focusLinks[(lastTrack, ScreenDown)] = "next";
                focusLinks[("next", Vector2.right)] = nextTrack;
                focusLinks[("next", Vector2.left)] = focusLinks[("next", ScreenUp)] = lastTrack;
            }
            if (shareDraft != null)
            {
                Button("share-draft", new Rect(306, 395, 188, 22), "Share a Saved Draft", shareDraft);
                int middle = first + (end - first - 1) / 2;
                string middleTrack = "track-" + tracks[middle].Id;
                focusLinks[(middleTrack, ScreenDown)] = "share-draft";
                focusLinks[("share-draft", ScreenUp)] = middleTrack;
            }
            Footer(readOnly ? "View track" : "Choose Track", back: false);
            Button("back", new Rect(556, 416, 128, 28), "B / Esc  Back", back);
        }

        public void DrawCars(string key, string context, VehicleFamilyId selected, string handling, string status,
            Action<VehicleFamilyId> choose, Action modelC, Action modelD, string primary, Action start, bool canStart, Action back,
            Action cycleOpponents = null, int opponentCount = 0, Action cycleLaps = null, int lapCount = 0)
        {
            ScreenPage(key, "CHOOSE CAR", context);
            string anchor = PickerAnchor("car-");
            VehicleFamilyId preview = selected;
            for (int i = 0; i < VehicleFamilyCatalog.Count; i++)
                if (anchor == "car-" + i) preview = (VehicleFamilyId)i;
            VehicleFamilyId carouselPosition = preview;
            for (int i = 0; i < VehicleFamilyCatalog.Count; i++)
                if (Hovered(new Rect(46 + i * 116, 311, 109, 89))) preview = (VehicleFamilyId)i;
            Rect turntable = new Rect(20, 62, 518, 239);
            Tile(turntable, Texture("Art/Stage8/CuttingMatRoad", false), Green);
            Fill(turntable, new Color(0, 0, 0, .20f));
            Tile(turntable, Texture("turntable"), Color.clear, ScaleMode.ScaleToFit);
            Border(turntable, Dark, 2);
            DrawCarPreview(new Rect(71, 67, 414, 222), preview, true);
            Button("motion", new Rect(449, 262, 75, 28), paused ? "Play" : "Pause", () => paused = !paused);
            for (int i = 0; i < VehicleFamilyCatalog.Count; i++)
            {
                var id = (VehicleFamilyId)i;
                var box = new Rect(46 + i * 116, 311, 109, 89);
                string target = "car-" + i;
                focusLinks[(target, Vector2.left)] = "car-" + (int)VehicleFamilyCatalog.Wrap(id, -1);
                focusLinks[(target, Vector2.right)] = "car-" + (int)VehicleFamilyCatalog.Wrap(id, 1);
                bool focus = Target(target, box, _ => choose(id));
                if (focus) Border(new Rect(box.x - 3, box.y - 3, box.width + 6, box.height + 6), Orange, 2);
                Texture2D packaging = Texture("box-" + FamilyAsset(id));
                if (packaging != null) Tile(box, packaging, Color.clear, ScaleMode.ScaleToFit);
                else
                {
                    Card(box, Cream);
                    Text(new Rect(box.x + 4, box.y + 45, box.width - 8, 32), VehicleFamilyCatalog.GetPublicLabel(id), 14, Ink, true);
                }
                if (selected == id)
                {
                    Fill(new Rect(box.x + 48, box.y + 69, 42, 14), Green);
                    Text(new Rect(box.x + 49, box.y + 69, 40, 14), "Selected", 9, Cream, true, TextAnchor.MiddleCenter);
                }
            }
            Button("prev", new Rect(20, 340, 24, 37), "<", () =>
                SetFocus(key, "car-" + (int)VehicleFamilyCatalog.Wrap(carouselPosition, -1)));
            Button("next", new Rect(512, 340, 25, 37), ">", () =>
                SetFocus(key, "car-" + (int)VehicleFamilyCatalog.Wrap(carouselPosition, 1)));
            Card(new Rect(550, 62, 230, 341), Cream);
            Text(new Rect(566, 74, 200, 46), VehicleFamilyCatalog.GetPublicLabel(preview), 36, Ink, true);
            Text(new Rect(567, 121, 207, 24), "CAR FAMILY  /  APPEARANCE ONLY", 11, Rust, true);
            Fill(new Rect(565, 150, 200, 2), Ink);
            Text(new Rect(565, 156, 207, 31), "RACE HANDLING", 20, Ink, true);
            Text(new Rect(565, 188, 203, 22), "Changes how everyone drives", 14, Ink);
            if (modelC != null && modelD != null)
            {
                Button("model-c", new Rect(565, 215, 200, 29), "Model C", modelC, selected: handling == "MODEL C");
                Text(new Rect(652, 215, 106, 29), "Balanced", 13, Ink);
                Button("model-d", new Rect(565, 251, 200, 29), "Model D", modelD, selected: handling == "MODEL D");
                Text(new Rect(652, 251, 106, 29), "Deliberate drift", 12, Ink);
            }
            else Text(new Rect(565, 215, 200, 56), handling, 15, Ink, true, wrap: true);
            if (cycleOpponents != null)
            {
                string label = cycleLaps == null ? "AI opponents" : "AI rivals";
                Button("ai", new Rect(565, 287, cycleLaps == null ? 200 : 121, 29),
                    $"{label} · {opponentCount}", cycleOpponents);
            }
            if (cycleLaps != null)
                Button("laps", new Rect(693, 287, 72, 29), $"Laps · {lapCount}", cycleLaps, fontSize: 13);
            if (!string.IsNullOrEmpty(status))
                Text(new Rect(565, 318, 200, 34), status, 12, Rust, true, wrap: true);
            Button("primary", new Rect(565, 355, 200, 34), primary, start, canStart);
            Footer("Select car", back: false);
            Button("back", new Rect(556, 416, 128, 28), "B / Esc  Back", back);
        }

        internal void DrawCarPreview(Rect rect, VehicleFamilyId family, bool rotate)
        {
            if (!Painting) return;
            float angle = rotate ? RotationTime() * 62f : 0;
            Tile(rect, previewStage.Car(family, angle), Color.clear, ScaleMode.ScaleToFit);
        }

        private float RotationTime()
        {
            if (!paused && lastRotationFrame != Time.frameCount)
                rotationTime += Mathf.Min(.1f, Time.unscaledDeltaTime);
            lastRotationFrame = Time.frameCount;
            return rotationTime;
        }

        private TextAsset CourseLine(string id)
        {
            if (!courseLines.TryGetValue(id, out TextAsset line))
            {
                line = Resources.Load<TextAsset>("ClubMenu/route-" + id + "-line");
                courseLines[id] = line;
            }
            return line;
        }

        public Texture2D Texture(string id, bool menuAsset = true)
        {
            if (!textures.TryGetValue(id, out Texture2D texture))
            {
                texture = Resources.Load<Texture2D>(menuAsset ? "ClubMenu/" + id : id);
                textures[id] = texture;
            }
            return texture;
        }

        public static void Tile(Rect rect, Texture texture, Color fallback, ScaleMode mode = ScaleMode.ScaleAndCrop)
        {
            if (!Painting) return;
            if (texture != null) GUI.DrawTexture(rect, texture, mode, true);
            else Fill(rect, fallback);
        }

        public static void Fill(Rect rect, Color color)
        {
            if (!Painting) return;
            var before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = before;
        }

        public static void Border(Rect rect, Color color, float thickness)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
            Fill(new Rect(rect.x, rect.y, thickness, rect.height), color);
            Fill(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
        }

        public static void Checkers(float x, float y, Color color)
        {
            for (int i = 0; i < 5; i++) Fill(new Rect(x + 5 * i, y + (i % 2) * 5, 5, 5), color);
        }

        public static string FamilyAsset(VehicleFamilyId family) => family switch
        {
            VehicleFamilyId.Buggy => "buggy",
            VehicleFamilyId.RcTruck => "rctruck",
            VehicleFamilyId.Drift => "drift",
            _ => "touring"
        };

        private static string TrackTitle(TrackDefinition track)
        {
            string title = (track.BaseTrackId ?? track.Id) switch
            {
                TrackCatalog.GlasshouseRooftopId => "Glasshouse Rooftop",
                TrackCatalog.MarketAislesId => "Market Aisle Dash",
                TrackCatalog.PatioSweepId => "Sunset Patio Sweep",
                _ => null
            };
            return title == null ? track.DisplayName : track.IsReversed ? title + " / Reverse" : title;
        }

        private static string TrackHint(string id) => id switch
        {
            TrackCatalog.GlasshouseRooftopId => "Hairpin and rooftop jump",
            TrackCatalog.MarketAislesId => "Tight aisles and low grip",
            TrackCatalog.PatioSweepId => "Wide terrace sweepers",
            _ => "Club course"
        };

        private static string DrivingNote(TrackDefinition track) => track.Id switch
        {
            TrackCatalog.GlasshouseRooftopId => "Brake for the hairpin, cross the glasshouse, then line up the rooftop jump.",
            TrackCatalog.MarketAislesId => "Sprint past checkout, thread shelf chicanes, and brake early on freezer tiles.",
            TrackCatalog.PatioSweepId => "Carry speed through the sweepers, crest the timber rise, or take the planter cut.",
            _ => track.FlowDescription
        };
    }
}
