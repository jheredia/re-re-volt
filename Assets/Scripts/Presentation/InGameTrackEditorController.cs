using System;
using System.Collections.Generic;
using Core;
using UnityEngine;
using UnityEngine.InputSystem;
using Vehicle;

namespace Presentation
{
    /// <summary>
    /// First player-build editing workspace. It edits local drafts only and prepares
    /// validated revisions for the existing local race composition.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InGameTrackEditorController : MonoBehaviour
    {
        private readonly Stack<(string id, TrackRoadSurface surface)> redo = new();
        private readonly List<(string id, string name)> saved = new();
        private string pendingDeleteId;
        private double deleteConfirmUntil;
        private RaceManager race;
        private VehicleManager vehicles;
        private Stage3RacePresentation presentation;
        private Func<InGameTrackDraft, bool> prepareTestDrive;
        private Action catalogChanged;
        private InGameTrackDraftStore store;
        private InGameTrackDraft draft;
        private string nameBuffer;
        private string message = "Choose a road piece to snap it to the open end.";
        private TrackRoadSurface selectedSurface;
        private string selectedPieceId = "straight-short";
        private int selectedPropIndex;
        private bool placingProp;
        private bool movingProp;
        private int inspectedPropIndex = -1;
        private Vector2 paletteScroll;
        private Vector2 libraryScroll;
        private Vector2 mapPan;
        private float mapZoom = 1f;
        private int mapLevel = -1;
        private bool open;
        private bool dirty;
        private bool confirmClose;
        private InGameTrackLayout overlapLayout;
        private int overlapRouteCount = -1;
        private float overlapRoadWidth = -1f;
        private IReadOnlyList<InGameTrackRouteValidator.RoadOverlap> roadOverlaps =
            Array.Empty<InGameTrackRouteValidator.RoadOverlap>();
        private IReadOnlyList<InGameTrackRouteValidator.SupportOverlap> supportOverlaps =
            Array.Empty<InGameTrackRouteValidator.SupportOverlap>();
        private InGameTrackDraft diagnosticDraft;
        private int diagnosticRouteCount = -1;
        private int diagnosticPropCount = -1;
        private float diagnosticRoadWidth = -1f;
        private bool diagnosticsDirty = true;
        private bool[] problemPieces = Array.Empty<bool>();
        private bool[] problemProps = Array.Empty<bool>();
        private string firstPropIssue;
        private bool laneBlocked;
        private int blockedLanePiece = -1;
        private Vector3[][] bakedGuide;
        private bool showAiLine = true;
        private int inspectedPieceIndex = -1;
        private GUIStyle pieceNumberStyle;

        public bool IsOpen => open;
        public string CurrentDraftId => draft?.LocalId;

        public void Configure(RaceManager raceManager, VehicleManager vehicleManager,
            Stage3RacePresentation racePresentation, Func<InGameTrackDraft, bool> testDriveCommand,
            Action onCatalogChanged)
        {
            race = raceManager ?? throw new ArgumentNullException(nameof(raceManager));
            vehicles = vehicleManager ?? throw new ArgumentNullException(nameof(vehicleManager));
            presentation = racePresentation ?? throw new ArgumentNullException(nameof(racePresentation));
            prepareTestDrive = testDriveCommand ?? throw new ArgumentNullException(nameof(testDriveCommand));
            catalogChanged = onCatalogChanged ?? throw new ArgumentNullException(nameof(onCatalogChanged));
            store = new InGameTrackDraftStore();
        }

        private bool CanOpen => race != null && vehicles != null && presentation != null &&
                                race.CurrentState == RaceManager.RaceState.Idle &&
                                vehicles.Players.Count == 0 && presentation.LobbyVisible &&
                                presentation.CurrentPage == Stage3RacePresentation.DemoFlowPage.Title;

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || store == null) return;
            if (!open)
            {
                if (CanOpen && keyboard.f9Key.wasPressedThisFrame) Open();
                return;
            }
            if (keyboard.escapeKey.wasPressedThisFrame || keyboard.f9Key.wasPressedThisFrame)
                TryClose();
            bool command = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed ||
                           keyboard.leftCommandKey.isPressed || keyboard.rightCommandKey.isPressed;
            if (command && keyboard.zKey.wasPressedThisFrame) Undo();
            if (command && keyboard.yKey.wasPressedThisFrame) Redo();
        }

        private void OnDisable()
        {
            if (!open) return;
            open = false;
            if (presentation?.PresentationCanvas != null) presentation.PresentationCanvas.enabled = true;
        }

        public bool Open()
        {
            if (!CanOpen || open) return false;
            draft ??= InGameTrackDraft.Create();
            nameBuffer = draft.Name;
            RefreshLibrary();
            open = true;
            confirmClose = false;
            if (presentation.PresentationCanvas != null) presentation.PresentationCanvas.enabled = false;
            return true;
        }

        private void TryClose()
        {
            if (dirty && !confirmClose)
            {
                confirmClose = true;
                message = "Unsaved changes. Choose Save Draft or press Close again to discard them.";
                return;
            }
            if (dirty)
            {
                draft = null;
                redo.Clear();
                dirty = false;
            }
            open = false;
            confirmClose = false;
            if (presentation.PresentationCanvas != null) presentation.PresentationCanvas.enabled = true;
        }

        private void OnGUI()
        {
            if (store == null) return;
            if (!open)
            {
                if (CanOpen && GUI.Button(new Rect(Screen.width - 216f, 20f, 190f, 44f),
                        "CREATE TRACK  [F9]")) Open();
                return;
            }

            Color before = GUI.color;
            GUI.color = new Color(.035f, .05f, .055f, 1f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = before;

            float sideWidth = Mathf.Clamp(Screen.width * .28f, 300f, 410f);
            Rect map = new(24f, 108f, Screen.width - sideWidth - 60f, Screen.height - 174f);
            Rect side = new(Screen.width - sideWidth - 20f, 108f, sideWidth, Screen.height - 174f);
            GUI.Label(new Rect(28f, 20f, Screen.width - 300f, 42f),
                "RC CLUB TRACK LAB  /  " + draft.Name);
            GUI.Label(new Rect(28f, 60f, Screen.width - 300f, 34f),
                $"{draft.Layout.Route.Count} PIECES  •  LEVEL {draft.Layout.OpenEnd.Level}  •  " +
                (draft.Layout.IsClosed ? "LOOP CLOSED" : "OPEN END"));
            if (GUI.Button(new Rect(Screen.width - 196f, 22f, 160f, 46f),
                    confirmClose ? "DISCARD & CLOSE" : "CLOSE  [F9]")) TryClose();

            DrawMap(map);
            DrawControls(side);
            GUI.Label(new Rect(28f, Screen.height - 56f, Screen.width - 56f, 45f), message);
        }

        private void DrawControls(Rect side)
        {
            GUI.Box(side, string.Empty);
            float x = side.x + 14f;
            float width = side.width - 28f;
            float y = side.y + 14f;
            GUI.Label(new Rect(x, y, width, 25f), "TRACK NAME");
            y += 26f;
            string updatedName = GUI.TextField(new Rect(x, y, width, 34f), nameBuffer ?? string.Empty, 48);
            if (updatedName != nameBuffer)
            {
                nameBuffer = updatedName;
                dirty = true;
                confirmClose = false;
            }
            y += 42f;
            if (GUI.Button(new Rect(x, y, width * .48f, 35f), "SAVE DRAFT")) Save();
            if (GUI.Button(new Rect(x + width * .52f, y, width * .48f, 35f), "EXPORT JSON")) Export();
            y += 43f;
            if (GUI.Button(new Rect(x, y, width, 32f), "NEW DRAFT")) NewDraft();
            y += 38f;
            if (GUI.Button(new Rect(x, y, width * .48f, 35f), "UNDO  [CTRL Z]")) Undo();
            if (GUI.Button(new Rect(x + width * .52f, y, width * .48f, 35f), "REDO  [CTRL Y]")) Redo();
            y += 43f;
            if (GUI.Button(new Rect(x, y, width, 34f), "THEME: " + draft.ThemeId.ToUpperInvariant()))
            {
                draft.SetTheme(draft.ThemeId == "workshop" ? "patio" :
                    draft.ThemeId == "patio" ? "market" : "workshop");
                dirty = true;
            }
            y += 40f;
            if (GUI.Button(new Rect(x, y, width * .55f, 34f), "SURFACE: " + selectedSurface))
                selectedSurface = (TrackRoadSurface)(((int)selectedSurface + 1) % 3);
            if (GUI.Button(new Rect(x + width * .57f, y, width * .43f, 34f),
                    "ROAD WIDTH: " + draft.RoadWidth.ToString("0") + "m"))
            {
                draft.SetRoadWidth(draft.RoadWidth == InGameTrackDraft.LegacyRoadWidth
                    ? InGameTrackDraft.WideRoadWidth : InGameTrackDraft.LegacyRoadWidth);
                dirty = true;
                overlapRouteCount = -1;
                diagnosticsDirty = true;
                message = "Road width changed. Red overlaps and props will be rechecked before Test Drive.";
            }
            y += 42f;
            bool canEditSurface = inspectedPieceIndex > 0 &&
                                  inspectedPieceIndex < draft.Layout.Route.Count;
            bool surfaceEnabled = GUI.enabled;
            GUI.enabled = canEditSurface;
            if (GUI.Button(new Rect(x, y, width, 32f),
                    canEditSurface
                        ? $"APPLY {selectedSurface} TO PIECE {inspectedPieceIndex + 1}  " +
                          $"(NOW {draft.Layout.Route[inspectedPieceIndex].Surface})"
                        : "CLICK A ROAD PIECE TO EDIT ITS SURFACE"))
            {
                if (draft.Layout.Route[inspectedPieceIndex].Surface == selectedSurface)
                    message = $"Piece {inspectedPieceIndex + 1} already uses {selectedSurface} grip.";
                else if (draft.Layout.TrySetSurface(inspectedPieceIndex, selectedSurface))
                {
                    dirty = true;
                    confirmClose = false;
                    message = $"Piece {inspectedPieceIndex + 1} now uses {selectedSurface} grip.";
                }
            }
            GUI.enabled = surfaceEnabled;
            y += 38f;
            if (GUI.Button(new Rect(x, y, width, 34f),
                    (placingProp ? "PROP PLACEMENT ON" : "PROP PLACEMENT OFF") + " — CLICK ROAD"))
            {
                placingProp = !placingProp;
                movingProp = false;
            }
            y += 39f;
            if (GUI.Button(new Rect(x, y, width * .66f, 32f),
                    "PROP: " + InGameTrackPropKit.All[selectedPropIndex].Id.ToUpperInvariant()))
                selectedPropIndex = (selectedPropIndex + 1) % InGameTrackPropKit.All.Count;
            if (GUI.Button(new Rect(x + width * .68f, y, width * .32f, 32f), "ADD MODE"))
            { placingProp = true; movingProp = false; }
            y += 38f;
            string propLabel = inspectedPropIndex >= 0 && inspectedPropIndex < draft.Props.Count
                ? $"PROP {inspectedPropIndex + 1}: {draft.Props[inspectedPropIndex].Spec.Id}"
                : "CLICK A PROP TO SELECT IT";
            GUI.Label(new Rect(x, y, width, 22f), propLabel);
            y += 25f;
            bool canEditProp = inspectedPropIndex >= 0 && inspectedPropIndex < draft.Props.Count;
            bool priorEnabled = GUI.enabled;
            GUI.enabled = canEditProp;
            if (GUI.Button(new Rect(x, y, width * .48f, 32f),
                    movingProp ? "CLICK ROAD TO MOVE" : "MOVE SELECTED"))
            { movingProp = true; placingProp = false; }
            if (GUI.Button(new Rect(x + width * .52f, y, width * .48f, 32f), "REMOVE SELECTED"))
            {
                if (draft.TryRemoveProp(inspectedPropIndex))
                {
                    inspectedPropIndex = -1;
                    movingProp = false;
                    dirty = true;
                    diagnosticsDirty = true;
                    message = "Selected prop removed.";
                }
            }
            GUI.enabled = priorEnabled;
            y += 40f;

            GUI.Label(new Rect(x, y, width, 25f), "SELECT A PIECE, PREVIEW, THEN PLACE");
            y += 27f;
            float paletteHeight = Mathf.Max(96f, side.height * .22f);
            Rect scroll = new(x, y, width, paletteHeight);
            paletteScroll = GUI.BeginScrollView(scroll, paletteScroll,
                new Rect(0f, 0f, width - 18f, (InGameTrackKit.All.Count - 1) * 31f));
            for (int i = 1; i < InGameTrackKit.All.Count; i++)
            {
                TrackPieceSpec piece = InGameTrackKit.All[i];
                Color before = GUI.color;
                if (selectedPieceId == piece.Id) GUI.color = new Color(.55f, .95f, 1f);
                if (GUI.Button(new Rect(0f, (i - 1) * 31f, width - 20f, 29f),
                        PieceLabel(piece.Id)))
                {
                    selectedPieceId = piece.Id;
                    message = "Previewing " + PieceLabel(piece.Id) + ". Use PLACE PREVIEW on the map.";
                }
                GUI.color = before;
            }
            GUI.EndScrollView();
            y += paletteHeight + 10f;
            GUI.Label(new Rect(x, y, width, 25f), "LOCAL DRAFTS");
            y += 27f;
            float libraryHeight = Mathf.Max(45f, side.yMax - y - 56f);
            libraryScroll = GUI.BeginScrollView(new Rect(x, y, width, libraryHeight), libraryScroll,
                new Rect(0f, 0f, width - 18f, saved.Count * 32f));
            for (int i = 0; i < saved.Count; i++)
            {
                (string id, string name) entry = saved[i];
                float row = i * 32f;
                if (GUI.Button(new Rect(0f, row, (width - 20f) * .62f, 30f), entry.name))
                    Load(entry.id);
                if (GUI.Button(new Rect((width - 20f) * .63f, row,
                        (width - 20f) * .16f, 30f), "COPY")) DuplicateSaved(entry.id);
                bool pending = pendingDeleteId == entry.id &&
                               Time.realtimeSinceStartupAsDouble < deleteConfirmUntil;
                if (GUI.Button(new Rect((width - 20f) * .80f, row,
                        (width - 20f) * .20f, 30f), pending ? "SURE?" : "DEL"))
                    DeleteSaved(entry.id);
            }
            GUI.EndScrollView();
            if (GUI.Button(new Rect(x, side.yMax - 43f, width, 32f), "PREPARE LOCAL TEST DRIVE"))
                PrepareTestDrive();
        }

        private void DrawMap(Rect area)
        {
            GUI.Box(area, string.Empty);
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            RefreshMapDiagnostics();
            bool hasPreview = draft.Layout.TryPreview(selectedPieceId, selectedSurface,
                out TrackPiecePlacement preview, out string previewError);
            int minX = 0, maxX = 0, minZ = 0, maxZ = 0;
            foreach (TrackPiecePlacement piece in route)
            {
                minX = Mathf.Min(minX, Mathf.Min(piece.Entry.X, piece.Exit.X));
                maxX = Mathf.Max(maxX, Mathf.Max(piece.Entry.X, piece.Exit.X));
                minZ = Mathf.Min(minZ, Mathf.Min(piece.Entry.Z, piece.Exit.Z));
                maxZ = Mathf.Max(maxZ, Mathf.Max(piece.Entry.Z, piece.Exit.Z));
            }
            if (hasPreview)
            {
                minX = Mathf.Min(minX, preview.Exit.X);
                maxX = Mathf.Max(maxX, preview.Exit.X);
                minZ = Mathf.Min(minZ, preview.Exit.Z);
                maxZ = Mathf.Max(maxZ, preview.Exit.Z);
            }
            float spanX = Mathf.Max(22f, maxX - minX + 12f);
            float spanZ = Mathf.Max(22f, maxZ - minZ + 12f);
            float scale = Mathf.Min((area.width - 60f) / spanX, (area.height - 60f) / spanZ) * mapZoom;
            float centerX = area.center.x - (minX + maxX) * .5f * scale + mapPan.x;
            float centerY = area.center.y + (minZ + maxZ) * .5f * scale + mapPan.y;
            // Draw other decks first so a dim upper road cannot cover the selected deck.
            for (int pass = 0; pass < (mapLevel < 0 ? 1 : 2); pass++)
            {
                for (int i = 0; i < route.Count; i++)
                {
                    TrackPiecePlacement piece = route[i];
                    bool onLevel = mapLevel < 0 || piece.TouchesLevel(mapLevel);
                    if (mapLevel >= 0 && onLevel != (pass == 1)) continue;
                    bool conflicting = IsOverlappingPiece(i) || problemPieces[i];
                    Color color = piece.Surface switch
                    {
                        TrackRoadSurface.Slick => new Color(.55f, .78f, 1f),
                        TrackRoadSurface.HighGrip => new Color(.85f, .95f, .5f),
                        _ => new Color(.98f, .74f, .23f)
                    };
                    if (piece.Exit.Level > 0 || piece.Entry.Level > 0)
                        color = Color.Lerp(color, Color.magenta, .3f);
                    if (conflicting) color = new Color(1f, .18f, .14f);
                    if (!onLevel) color.a = .14f;
                    DrawPiecePath(piece, centerX, centerY, scale,
                        Mathf.Clamp(scale * draft.RoadWidth / 7f * (conflicting ? 1.9f : 1.4f),
                            8f, 48f), color);
                }
            }
            if (showAiLine && bakedGuide != null && roadOverlaps.Count == 0 &&
                supportOverlaps.Count == 0 && firstPropIssue == null)
                DrawBakedGuide(bakedGuide, route, centerX, centerY, scale);
            for (int i = 0; i < route.Count; i++)
            {
                if (mapLevel >= 0 && !route[i].TouchesLevel(mapLevel)) continue;
                Vector3 midpoint = InGameTrackRuntimeBuilder.Sample(route[i], .5f);
                Vector2 badge = new(centerX + midpoint.x / InGameTrackRuntimeBuilder.CellSize * scale,
                    centerY - midpoint.z / InGameTrackRuntimeBuilder.CellSize * scale);
                bool conflicting = IsOverlappingPiece(i) || problemPieces[i];
                GUI.color = conflicting ? new Color(.8f, .1f, .08f) :
                    i == inspectedPieceIndex ? new Color(.1f, .5f, .65f) : new Color(.13f, .18f, .2f);
                GUI.DrawTexture(new Rect(badge.x - 19f, badge.y - 13f, 38f, 26f),
                    Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (pieceNumberStyle == null)
                {
                    pieceNumberStyle = new GUIStyle(GUI.skin.label)
                    {
                        alignment = TextAnchor.MiddleCenter, fontSize = 16, fontStyle = FontStyle.Bold
                    };
                    pieceNumberStyle.normal.textColor = Color.white;
                }
                GUI.Label(new Rect(badge.x - 19f, badge.y - 13f, 38f, 26f),
                    (i + 1).ToString(), pieceNumberStyle);
            }
            TrackSocket start = route[0].Entry;
            Vector2 startPoint = new(centerX + start.X * scale, centerY - start.Z * scale);
            GUI.color = mapLevel < 0 || mapLevel == start.Level
                ? Color.green : new Color(0f, 1f, 0f, .22f);
            GUI.DrawTexture(new Rect(startPoint.x - 8f, startPoint.y - 8f, 16f, 16f),
                Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (mapLevel < 0 || mapLevel == start.Level)
                GUI.Label(new Rect(startPoint.x + 10f, startPoint.y - 18f, 80f, 25f), "START");
            if (hasPreview)
            {
                DrawPiecePath(preview, centerX, centerY, scale,
                    Mathf.Clamp(scale * draft.RoadWidth / 7f * 1.8f, 10f, 48f),
                    new Color(.3f, .95f, 1f, .72f));
                Vector2 landing = new(centerX + preview.Exit.X * scale,
                    centerY - preview.Exit.Z * scale);
                GUI.color = Color.cyan;
                GUI.DrawTexture(new Rect(landing.x - 9f, landing.y - 9f, 18f, 18f),
                    Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (preview.Exit != start)
                    DrawLine(landing, startPoint, 2f, new Color(.55f, 1f, .6f, .7f));
                float gap = Vector2.Distance(landing, startPoint) /
                            scale * InGameTrackRuntimeBuilder.CellSize;
                GUI.Label(new Rect(area.x + 18f, area.y + 40f, area.width - 35f, 28f),
                    $"PREVIEW: {PieceLabel(selectedPieceId)}  •  LANDING ({preview.Exit.X}, {preview.Exit.Z}) " +
                    $"LEVEL {preview.Exit.Level}  •  GAP TO START {gap:0.0} m");
            }
            else if (!draft.Layout.IsClosed)
                GUI.Label(new Rect(area.x + 18f, area.y + 40f, area.width - 35f, 28f),
                    "PREVIEW UNAVAILABLE: " + previewError);
            for (int propIndex = 0; propIndex < draft.Props.Count; propIndex++)
            {
                InGameTrackProp prop = draft.Props[propIndex];
                if (mapLevel >= 0 && !route[prop.RoutePiece].SampleOnLevel(prop.U, mapLevel))
                    continue;
                Vector3 world = InGameTrackRouteValidator.PropPosition(route[prop.RoutePiece], prop,
                    draft.RoadWidth);
                Vector2 point = new(centerX + world.x / InGameTrackRuntimeBuilder.CellSize * scale,
                    centerY - world.z / InGameTrackRuntimeBuilder.CellSize * scale);
                bool selected = propIndex == inspectedPropIndex;
                float radius = selected ? 9f : 5f;
                if (selected) GUI.color = Color.cyan;
                else GUI.color = Color.white;
                if (selected)
                    GUI.DrawTexture(new Rect(point.x - radius, point.y - radius,
                        radius * 2f, radius * 2f), Texture2D.whiteTexture);
                GUI.color = problemProps[propIndex] ? new Color(1f, .18f, .14f) :
                    prop.Spec.Collides ? new Color(1f, .36f, .25f) : Color.white;
                float inner = selected ? 5f : radius;
                GUI.DrawTexture(new Rect(point.x - inner, point.y - inner, inner * 2f, inner * 2f),
                    Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            TrackSocket end = draft.Layout.OpenEnd;
            Vector2 openPoint = new(centerX + end.X * scale, centerY - end.Z * scale);
            Color endColor = draft.Layout.IsClosed ? Color.green : Color.cyan;
            if (mapLevel >= 0 && mapLevel != end.Level) endColor.a = .22f;
            GUI.color = endColor;
            GUI.DrawTexture(new Rect(openPoint.x - 8f, openPoint.y - 8f, 16f, 16f),
                Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(area.x + 18f, area.y + 12f, area.width - 35f, 28f),
                "CYAN NEXT  •  RED INVALID  •  GREEN AI LINE  •  WHEEL ZOOM  •  RIGHT-DRAG PAN  •  CLICK TO INSPECT");
            int issuePiece = FirstIssuePiece();
            bool mapEnabled = GUI.enabled;
            GUI.enabled = issuePiece >= 0;
            if (GUI.Button(new Rect(area.xMax - 535f, area.y + 38f, 110f, 28f), "FIND RED"))
                FocusPiece(issuePiece, route, area, centerX, centerY, scale);
            GUI.enabled = mapEnabled;
            if (GUI.Button(new Rect(area.xMax - 417f, area.y + 38f, 142f, 28f),
                    mapLevel < 0 ? "VIEW LEVEL: ALL" : $"VIEW LEVEL: {mapLevel}"))
            {
                mapLevel = mapLevel >= draft.Layout.MaximumLevel ? -1 : mapLevel + 1;
                inspectedPieceIndex = -1;
                inspectedPropIndex = -1;
                movingProp = false;
            }
            if (GUI.Button(new Rect(area.xMax - 267f, area.y + 38f, 126f, 28f),
                    showAiLine ? "AI LINE: ON" : "AI LINE: OFF"))
                showAiLine = !showAiLine;
            if (GUI.Button(new Rect(area.xMax - 130f, area.y + 38f, 110f, 28f), "RESET VIEW"))
            { mapPan = Vector2.zero; mapZoom = 1f; }
            IReadOnlyList<string> issues = draft.Layout.ValidateTopology();
            string status = issues.Count > 0 ? issues[0] : roadOverlaps.Count > 0
                ? $"RED PIECES {roadOverlaps[0].First + 1} + {roadOverlaps[0].Second + 1} OVERLAP: " +
                  $"NEED {InGameTrackRouteValidator.MinimumDeckClearance:0.0} m HEIGHT GAP OR A REROUTE."
                : supportOverlaps.Count > 0
                    ? $"RED PIECES {supportOverlaps[0].Bridge + 1} + {supportOverlaps[0].Road + 1}: BRIDGE SUPPORT BLOCKS ROAD."
                : firstPropIssue != null ? firstPropIssue
                : laneBlocked ? blockedLanePiece >= 0
                    ? $"RED PIECE {blockedLanePiece + 1}: NO CAR-WIDTH PATH THROUGH ITS OBSTACLES."
                    : "RED OBSTACLES: NO CONTINUOUS CAR-WIDTH LANE AROUND THE LOOP."
                : "ROAD CLEARANCE PASSES. PREPARE LOCAL TEST DRIVE TO CHECK PROPS AND LOAD.";
            GUI.Label(new Rect(area.x + 18f, area.yMax - 37f, area.width - 245f, 30f), status);
            bool previousEnabled = GUI.enabled;
            GUI.enabled = hasPreview;
            if (GUI.Button(new Rect(area.xMax - 210f, area.yMax - 52f, 190f, 36f),
                    "PLACE PREVIEW")) Append(selectedPieceId);
            GUI.enabled = previousEnabled;

            Event input = Event.current;
            if (input.type == EventType.ScrollWheel && area.Contains(input.mousePosition))
            { mapZoom = Mathf.Clamp(mapZoom * (input.delta.y > 0 ? .9f : 1.1f), .5f, 3f); input.Use(); }
            if (input.type == EventType.MouseDrag && (input.button == 1 || input.button == 2) &&
                area.Contains(input.mousePosition))
            { mapPan += input.delta; input.Use(); }
            if (input.type == EventType.MouseDown && input.button == 0 &&
                area.Contains(input.mousePosition) && input.mousePosition.y < area.yMax - 60f)
            {
                if (placingProp || movingProp)
                    PlacePropOnMap(input.mousePosition, centerX, centerY, scale);
                else if (!InspectProp(input.mousePosition, route, centerX, centerY, scale))
                    InspectPiece(input.mousePosition, route, centerX, centerY, scale);
                input.Use();
            }
        }

        private void RefreshMapDiagnostics()
        {
            RefreshRoadOverlaps();
            if (!diagnosticsDirty && diagnosticDraft == draft &&
                diagnosticRouteCount == draft.Layout.Route.Count &&
                diagnosticPropCount == draft.Props.Count &&
                diagnosticRoadWidth == draft.RoadWidth) return;
            diagnosticsDirty = false;
            diagnosticDraft = draft;
            diagnosticRouteCount = draft.Layout.Route.Count;
            diagnosticPropCount = draft.Props.Count;
            diagnosticRoadWidth = draft.RoadWidth;
            problemPieces = new bool[diagnosticRouteCount];
            problemProps = new bool[diagnosticPropCount];
            firstPropIssue = null;
            for (int i = 0; i < diagnosticPropCount; i++)
            {
                string issue = InGameTrackRouteValidator.GetPropIssue(draft, i);
                if (issue == null) continue;
                problemProps[i] = true;
                int piece = draft.Props[i].RoutePiece;
                if (piece >= 0 && piece < problemPieces.Length) problemPieces[piece] = true;
                firstPropIssue ??= $"RED PROP {i + 1} ON PIECE {piece + 1}: {issue}";
            }
            bakedGuide = null;
            blockedLanePiece = -1;
            laneBlocked = draft.Layout.IsClosed &&
                          !InGameTrackRouteValidator.TryBakePassableLine(draft, out bakedGuide,
                              out blockedLanePiece);
            if (!laneBlocked) return;
            if (blockedLanePiece >= 0 && blockedLanePiece < problemPieces.Length)
                problemPieces[blockedLanePiece] = true;
            for (int i = 0; i < draft.Props.Count; i++)
            {
                InGameTrackProp prop = draft.Props[i];
                if (!prop.Spec.Collides || blockedLanePiece >= 0 &&
                    prop.RoutePiece != blockedLanePiece) continue;
                problemProps[i] = true;
                if (prop.RoutePiece >= 0 && prop.RoutePiece < problemPieces.Length)
                    problemPieces[prop.RoutePiece] = true;
            }
        }

        private int FirstIssuePiece()
        {
            if (roadOverlaps.Count > 0) return roadOverlaps[0].First;
            if (supportOverlaps.Count > 0) return supportOverlaps[0].Bridge;
            for (int i = 0; i < problemPieces.Length; i++)
                if (problemPieces[i]) return i;
            return -1;
        }

        private void FocusPiece(int index, IReadOnlyList<TrackPiecePlacement> route,
            Rect area, float centerX, float centerY, float scale)
        {
            TrackPiecePlacement piece = route[index];
            Vector3 midpoint = InGameTrackRuntimeBuilder.Sample(piece, .5f);
            Vector2 point = new(centerX + midpoint.x / InGameTrackRuntimeBuilder.CellSize * scale,
                centerY - midpoint.z / InGameTrackRuntimeBuilder.CellSize * scale);
            mapPan += area.center - point;
            mapLevel = piece.Entry.Level;
            inspectedPieceIndex = index;
            inspectedPropIndex = -1;
            placingProp = false;
            movingProp = false;
            message = $"FOCUSED RED PIECE {index + 1} ON LEVEL {mapLevel}.";
        }

        private void DrawBakedGuide(Vector3[][] guide, IReadOnlyList<TrackPiecePlacement> route,
            float centerX, float centerY, float scale)
        {
            Vector2 first = default;
            Vector2 previous = default;
            bool hasPrevious = false;
            var color = new Color(.2f, 1f, .48f, .9f);
            for (int i = 0; i < guide.Length; i++)
            {
                if (mapLevel >= 0 && !route[i].TouchesLevel(mapLevel))
                { hasPrevious = false; continue; }
                foreach (Vector3 point in guide[i])
                {
                    Vector2 next = new(centerX + point.x / InGameTrackRuntimeBuilder.CellSize * scale,
                        centerY - point.z / InGameTrackRuntimeBuilder.CellSize * scale);
                    if (!hasPrevious) first = next;
                    else DrawLine(previous, next, 2.5f, color);
                    previous = next;
                    hasPrevious = true;
                }
            }
            if (mapLevel < 0 && hasPrevious) DrawLine(previous, first, 2.5f, color);
        }

        private bool InspectProp(Vector2 mouse, IReadOnlyList<TrackPiecePlacement> route,
            float centerX, float centerY, float scale)
        {
            float nearest = 15f * 15f;
            int selected = -1;
            for (int i = 0; i < draft.Props.Count; i++)
            {
                InGameTrackProp prop = draft.Props[i];
                if (mapLevel >= 0 && !route[prop.RoutePiece].SampleOnLevel(prop.U, mapLevel))
                    continue;
                Vector3 world = InGameTrackRouteValidator.PropPosition(route[prop.RoutePiece], prop,
                    draft.RoadWidth);
                Vector2 point = new(centerX + world.x / InGameTrackRuntimeBuilder.CellSize * scale,
                    centerY - world.z / InGameTrackRuntimeBuilder.CellSize * scale);
                float distance = (point - mouse).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                selected = i;
            }
            if (selected < 0) return false;
            inspectedPropIndex = selected;
            inspectedPieceIndex = -1;
            InGameTrackProp chosen = draft.Props[selected];
            message = $"PROP {selected + 1}: {chosen.Spec.Id} ON PIECE {chosen.RoutePiece + 1}. " +
                      "Move it or remove it with the side controls.";
            return true;
        }

        private void RefreshRoadOverlaps()
        {
            if (overlapLayout == draft.Layout && overlapRouteCount == draft.Layout.Route.Count &&
                overlapRoadWidth == draft.RoadWidth) return;
            overlapLayout = draft.Layout;
            overlapRouteCount = draft.Layout.Route.Count;
            overlapRoadWidth = draft.RoadWidth;
            roadOverlaps = InGameTrackRouteValidator.FindRoadOverlaps(draft.Layout, draft.RoadWidth);
            supportOverlaps = InGameTrackRouteValidator.FindSupportOverlaps(draft.Layout, draft.RoadWidth);
            if (inspectedPieceIndex >= overlapRouteCount) inspectedPieceIndex = -1;
        }

        private bool IsOverlappingPiece(int index)
        {
            foreach (InGameTrackRouteValidator.RoadOverlap overlap in roadOverlaps)
                if (overlap.First == index || overlap.Second == index) return true;
            foreach (InGameTrackRouteValidator.SupportOverlap overlap in supportOverlaps)
                if (overlap.Bridge == index || overlap.Road == index) return true;
            return false;
        }

        private void InspectPiece(Vector2 mouse, IReadOnlyList<TrackPiecePlacement> route,
            float centerX, float centerY, float scale)
        {
            float nearest = 25f * 25f;
            int selected = -1;
            for (int i = 0; i < route.Count; i++)
            {
                if (mapLevel >= 0 && !route[i].TouchesLevel(mapLevel)) continue;
                for (int sample = 0; sample <= 16; sample++)
                {
                    if (mapLevel >= 0 && !route[i].SampleOnLevel(sample / 16f, mapLevel))
                        continue;
                    Vector3 world = InGameTrackRuntimeBuilder.Sample(route[i], sample / 16f);
                    Vector2 point = new(centerX + world.x / InGameTrackRuntimeBuilder.CellSize * scale,
                        centerY - world.z / InGameTrackRuntimeBuilder.CellSize * scale);
                    float distance = (point - mouse).sqrMagnitude;
                    if (distance >= nearest) continue;
                    nearest = distance;
                    selected = i;
                }
            }
            if (selected < 0) return;
            inspectedPropIndex = -1;
            inspectedPieceIndex = selected;
            TrackPiecePlacement piece = route[selected];
            selectedSurface = piece.Surface;
            message = $"PIECE {selected + 1}: {PieceLabel(piece.Spec.Id)}  •  LEVEL {piece.Entry.Level} → {piece.Exit.Level}" +
                      (IsOverlappingPiece(selected) ? "  •  RED: ROAD OR SUPPORT OVERLAP" :
                          problemPieces[selected] ? "  •  RED: CHECK ROAD PROPS / LANE CLEARANCE" :
                          string.Empty);
        }

        private static void DrawPiecePath(TrackPiecePlacement piece, float centerX,
            float centerY, float scale, float thickness, Color color)
        {
            Vector3 previous = InGameTrackRuntimeBuilder.Sample(piece, 0f);
            for (int step = 1; step <= 16; step++)
            {
                Vector3 next = InGameTrackRuntimeBuilder.Sample(piece, step / 16f);
                DrawLine(new Vector2(centerX + previous.x / InGameTrackRuntimeBuilder.CellSize * scale,
                        centerY - previous.z / InGameTrackRuntimeBuilder.CellSize * scale),
                    new Vector2(centerX + next.x / InGameTrackRuntimeBuilder.CellSize * scale,
                        centerY - next.z / InGameTrackRuntimeBuilder.CellSize * scale),
                    thickness, color);
                previous = next;
            }
        }

        private static string PieceLabel(string id) => id switch
        {
            "transition-left-45" => "45° RIGHT TURN",
            "transition-right-45" => "45° LEFT TURN",
            "corner-left-tight" => "TIGHT RIGHT TURN",
            "corner-right-tight" => "TIGHT LEFT TURN",
            "corner-left-wide" => "WIDE RIGHT TURN",
            "corner-right-wide" => "WIDE LEFT TURN",
            "bridge-corner-left" => "BRIDGE RIGHT TURN",
            "bridge-corner-right" => "BRIDGE LEFT TURN",
            "close-to-start" => "AUTO CLOSE TO START",
            _ => id.Replace('-', ' ').ToUpperInvariant()
        };

        private void PlacePropOnMap(Vector2 mouse, float centerX, float centerY, float scale)
        {
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            int bestPiece = -1;
            float bestU = 0f;
            float bestDistance = float.PositiveInfinity;
            Vector2 bestPoint = default;
            for (int pieceIndex = 0; pieceIndex < route.Count; pieceIndex++)
            {
                if (mapLevel >= 0 && !route[pieceIndex].TouchesLevel(mapLevel)) continue;
                for (int sample = 0; sample <= 20; sample++)
                {
                    float u = sample / 20f;
                    if (mapLevel >= 0 && !route[pieceIndex].SampleOnLevel(u, mapLevel))
                        continue;
                    Vector3 world = InGameTrackRuntimeBuilder.Sample(route[pieceIndex], u);
                    Vector2 point = new(centerX + world.x / InGameTrackRuntimeBuilder.CellSize * scale,
                        centerY - world.z / InGameTrackRuntimeBuilder.CellSize * scale);
                    float distance = (mouse - point).sqrMagnitude;
                    if (distance >= bestDistance) continue;
                    bestDistance = distance;
                    bestPiece = pieceIndex;
                    bestU = u;
                    bestPoint = point;
                }
            }
            float halfWidthPixels = draft.RoadWidth * .5f /
                                    InGameTrackRuntimeBuilder.CellSize * scale;
            if (bestPiece < 0 || bestDistance > halfWidthPixels * halfWidthPixels)
            { message = "Click a road surface on the selected level, or switch to ALL."; return; }
            Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(route[bestPiece], bestU).normalized;
            Vector2 right = new(tangent.z, tangent.x);
            float v = Mathf.Clamp(Vector2.Dot(mouse - bestPoint, right) / halfWidthPixels, -1f, 1f);
            bool moved = movingProp;
            string error;
            bool success = moved
                ? draft.TryMoveProp(inspectedPropIndex, bestPiece, bestU, v,
                    draft.Props[inspectedPropIndex].Yaw, out error)
                : draft.TryAddProp(InGameTrackPropKit.All[selectedPropIndex].Id,
                    bestPiece, bestU, v, 0f, out error);
            if (!success)
            { message = error; return; }
            dirty = true;
            diagnosticsDirty = true;
            if (moved) movingProp = false;
            else inspectedPropIndex = draft.Props.Count - 1;
            message = moved ? "Prop moved. Test Drive will check route clearance." :
                "Prop placed. Test Drive will check route clearance.";
        }

        private static void DrawLine(Vector2 a, Vector2 b, float thickness, Color color)
        {
            Matrix4x4 matrix = GUI.matrix;
            Color before = GUI.color;
            GUI.color = color;
            Vector2 delta = b - a;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, a);
            GUI.DrawTexture(new Rect(a.x, a.y - thickness * .5f, delta.magnitude, thickness),
                Texture2D.whiteTexture);
            GUI.matrix = matrix;
            GUI.color = before;
        }

        private void Append(string pieceId)
        {
            if (!draft.Layout.TryAppend(pieceId, selectedSurface, out string error))
            { message = error; return; }
            redo.Clear();
            dirty = true;
            diagnosticsDirty = true;
            overlapRouteCount = -1;
            confirmClose = false;
            message = "Piece snapped to the open end. Close the loop to prepare a Test Drive.";
        }

        private void Undo()
        {
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            if (route.Count <= 1) return;
            foreach (InGameTrackProp prop in draft.Props)
                if (prop.RoutePiece == route.Count - 1)
                { message = "Remove props from the last road piece before undoing it."; return; }
            TrackPiecePlacement last = route[route.Count - 1];
            if (!draft.Layout.TryRemoveLast()) return;
            redo.Push((last.Spec.Id, last.Surface));
            dirty = true;
            diagnosticsDirty = true;
            overlapRouteCount = -1;
            message = "Removed the last road piece.";
        }

        private void Redo()
        {
            if (redo.Count == 0) return;
            (string id, TrackRoadSurface surface) next = redo.Peek();
            if (!draft.Layout.TryAppend(next.id, next.surface, out string error))
            { message = error; return; }
            redo.Pop();
            dirty = true;
            diagnosticsDirty = true;
            overlapRouteCount = -1;
            message = "Road piece restored.";
        }

        private bool Save()
        {
            try { draft.Rename(nameBuffer); }
            catch (ArgumentException exception) { message = exception.Message; return false; }
            if (!store.TrySave(draft, out string error)) { message = error; return false; }
            dirty = false;
            confirmClose = false;
            message = "Draft saved locally. Close the loop to prepare a local Test Drive.";
            RefreshLibrary();
            catalogChanged();
            return true;
        }

        private void Export()
        {
            try { draft.Rename(nameBuffer); }
            catch (ArgumentException exception) { message = exception.Message; return; }
            if (!store.TryExport(draft, out string path, out string error))
            { message = error; return; }
#if UNITY_WEBGL && !UNITY_EDITOR
            message = "Portable track JSON downloaded: " + path;
#else
            GUIUtility.systemCopyBuffer = path;
            message = "Portable JSON exported. File path copied to clipboard: " + path;
#endif
            dirty = false;
            confirmClose = false;
            RefreshLibrary();
            catalogChanged();
        }

        private void PrepareTestDrive()
        {
            IReadOnlyList<string> errors = InGameTrackRouteValidator.Validate(draft);
            if (errors.Count != 0) { message = errors[0]; return; }
            if (!Save()) return;
            if (!prepareTestDrive(draft))
            { message = "Could not prepare Test Drive. Return to the title and try again."; return; }
            open = false;
            confirmClose = false;
            if (presentation.PresentationCanvas != null) presentation.PresentationCanvas.enabled = true;
            message = "Test Drive ready. Start the race from Setup after the track loads.";
        }

        private void NewDraft()
        {
            if (dirty && !confirmClose)
            { confirmClose = true; message = "Unsaved changes. Choose New Draft again to discard them."; return; }
            draft = InGameTrackDraft.Create();
            nameBuffer = draft.Name;
            redo.Clear();
            inspectedPropIndex = -1;
            inspectedPieceIndex = -1;
            movingProp = false;
            pendingDeleteId = null;
            dirty = false;
            confirmClose = false;
            mapZoom = 1f;
            mapPan = Vector2.zero;
            message = "New track draft. Choose a piece from the road palette.";
        }

        private void Load(string id)
        {
            if (dirty && !confirmClose)
            { confirmClose = true; message = "Unsaved changes. Choose the draft again to discard them."; return; }
            if (!store.TryLoad(id, out InGameTrackDraft loaded, out string error))
            { message = error; return; }
            draft = loaded;
            nameBuffer = draft.Name;
            redo.Clear();
            inspectedPropIndex = -1;
            inspectedPieceIndex = -1;
            movingProp = false;
            pendingDeleteId = null;
            dirty = false;
            confirmClose = false;
            mapPan = Vector2.zero;
            mapZoom = 1f;
            message = "Local track draft loaded.";
        }

        private void DuplicateSaved(string id)
        {
            pendingDeleteId = null;
            if (dirty)
            { message = "Save or discard current edits before duplicating a saved draft."; return; }
            if (!store.TryDuplicate(id, out InGameTrackDraft copy, out string error))
            { message = error; return; }
            RefreshLibrary();
            Load(copy.LocalId);
            message = "Saved draft copied. The copy has its own local ID.";
            catalogChanged();
        }

        private void DeleteSaved(string id)
        {
            if (draft?.LocalId == id && dirty)
            { message = "Save or discard current edits before deleting this draft."; return; }
            if (pendingDeleteId != id || Time.realtimeSinceStartupAsDouble >= deleteConfirmUntil)
            {
                pendingDeleteId = id;
                deleteConfirmUntil = Time.realtimeSinceStartupAsDouble + 5d;
                message = "Click SURE? on this draft within five seconds to delete its local save.";
                return;
            }
            pendingDeleteId = null;
            if (!store.TryDelete(id, out string error))
            { message = error; return; }
            if (draft?.LocalId == id) NewDraft();
            RefreshLibrary();
            catalogChanged();
            message = "Local draft deleted. Portable exports are unchanged.";
        }

        private void RefreshLibrary()
        {
            saved.Clear();
            foreach (string id in store.ListLocalIds())
                if (store.TryLoad(id, out InGameTrackDraft loaded, out _))
                    saved.Add((id, loaded.Name));
        }
    }
}
