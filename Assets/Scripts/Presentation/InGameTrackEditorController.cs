using System;
using System.Collections.Generic;
using Core;
using UnityEngine;
using UnityEngine.InputSystem;
using Vehicle;
using static Presentation.ClubMenuView;

namespace Presentation
{
    /// <summary>
    /// Player-build editing workspace. It edits local drafts and prepares
    /// validated revisions for the existing local race composition.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InGameTrackEditorController : MonoBehaviour
    {
        private enum ToolTab { Build, Route, Props, Drafts }
        private enum PlacementKind { Piece, ForkLeft, ForkRight, Merge }

        private static readonly Color MatShade = new(0.05f, .11f, .09f, .56f);
        private static readonly Color SelectedTool = new Color32(202, 213, 169, 255);
        private static readonly Color GateColor = new(.65f, .85f, 1f);
        private static readonly Color RecoveryColor = new(.55f, 1f, .73f);
        private static readonly float[] RoadWidths = { 4f, 7f, 9f };
        private readonly Stack<string> undo = new();
        private readonly Stack<string> redo = new();
        private readonly List<(string id, string name)> saved = new();
        private readonly ClubMenuView lab = new(null);
        private string pendingDeleteId;
        private double deleteConfirmUntil;
        private RaceManager race;
        private VehicleManager vehicles;
        private LocalRacePresentation presentation;
        private Func<InGameTrackDraft, bool> prepareTestDrive;
        private Action catalogChanged;
        private InGameTrackDraftStore store;
        private InGameTrackDraft draft;
        private string nameBuffer;
        private string message = "Choose a road piece to snap it to the open end.";
        private TrackRoadSurface selectedSurface;
        private string selectedPieceId = "straight-short";
        private float selectedWidth;
        private float taperExitWidth;
        private TrackWidthAlignment alignment;
        private bool placeCheckpoint;
        private PlacementKind placementKind;
        private string startLevelInput;
        private int selectedPropIndex;
        private bool placingProp;
        private bool movingProp;
        private int inspectedPropIndex = -1;
        private Vector2 paletteScroll;
        private Vector2 libraryScroll;
        private Vector2 mapPan;
        private float mapZoom = 1f;
        private int? mapLevel;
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
        private IReadOnlyList<string> topologyIssues = Array.Empty<string>();
        private int topologyIssueIndex;
        private bool[] problemPieces = Array.Empty<bool>();
        private bool[] problemProps = Array.Empty<bool>();
        private string firstPropIssue;
        private bool laneBlocked;
        private int blockedLanePiece = -1;
        private Vector3[][] bakedGuide;
        private bool showAiLine = true;
        private int inspectedPieceIndex = -1;
        private ToolTab toolTab;
        private GUIStyle trackNameField;

        public bool IsOpen => open;
        public string CurrentDraftId => draft?.LocalId;

        public void Configure(RaceManager raceManager, VehicleManager vehicleManager,
            LocalRacePresentation racePresentation, Func<InGameTrackDraft, bool> testDriveCommand,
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
                                presentation.CurrentPage == LocalRacePresentation.DemoFlowPage.Title &&
                                (GetComponent<ClubMenuPresentation>() is not { } menu || menu.CanOpenTrackEditor);

        private void Update()
        {
            if (store == null) return;
            Keyboard keyboard = Keyboard.current;
            if (!open)
            {
                if (CanOpen && keyboard?.f9Key.wasPressedThisFrame == true) Open();
                return;
            }
            if (keyboard?.escapeKey.wasPressedThisFrame == true || keyboard?.f9Key.wasPressedThisFrame == true)
            {
                TryClose();
                return;
            }
            foreach (Gamepad pad in Gamepad.all)
            {
                if (!pad.buttonEast.wasPressedThisFrame) continue;
                TryClose();
                return;
            }
            if (keyboard == null) return;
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
            if (draft == null) SetDraft(InGameTrackDraft.Create(advanced: true));
            RefreshLibrary();
            open = true;
            confirmClose = false;
            GetComponent<ClubMenuPresentation>()?.FocusTrackEditorEntry();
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
                undo.Clear();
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
                if (GetComponent<ClubMenuPresentation>() == null && CanOpen &&
                    GUI.Button(new Rect(Screen.width - 216f, 20f, 190f, 44f),
                        "CREATE TRACK  [F9]")) Open();
                return;
            }

            Matrix4x4 before = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            Fill(new Rect(0, 0, Screen.width, Screen.height), Ink);
            GUI.matrix = CanvasMatrix(out _, out _);
            try { DrawLab(); }
            finally { GUI.matrix = before; }
        }

        private void DrawLab()
        {
            lab.ScreenPage("track-lab", "RC CLUB TRACK LAB", string.Empty);
            lab.Text(new Rect(375, 2, 269, 25), nameBuffer, 17, Cream, true, TextAnchor.MiddleRight);
            int pieceCount = draft.Layout.Route.Count;
            string branch = draft.Layout.ActiveBranchId;
            string branchStatus = draft.Layout.TryGetOpenEnd(branch, out TrackSocket end)
                ? $"{BranchLabel(branch)} open at {LevelLabel(end.Level)}"
                : $"{BranchLabel(branch)} connected";
            lab.Text(new Rect(353, 24, 291, 19),
                $"{pieceCount} {(pieceCount == 1 ? "piece" : "pieces")}  ·  {branchStatus}",
                13, Cream, alignment: TextAnchor.MiddleRight);
            if (ToolButton(new Rect(654, 8, 124, 32), confirmClose ? "Discard & Close" : "B / Esc  Back"))
            {
                TryClose();
                if (!open) return;
            }

            DrawMap(new Rect(20, 62, 489, 337));
            DrawTools(new Rect(524, 62, 254, 337));

            Fill(new Rect(0, 412, Width, 38), Ink);
            lab.Text(new Rect(22, 414, 638, 33), message, 14, Cream, wrap: true);
            lab.Text(new Rect(672, 414, 105, 33), dirty ? "Unsaved" : "F9  Close", 13,
                dirty ? Orange : Cream, true, TextAnchor.MiddleRight);
        }

        private void DrawTools(Rect side)
        {
            lab.Card(side, Cream);
            float x = side.x + 11;
            float width = side.width - 22;
            float tabWidth = (width - 12) / 4;
            if (ToolButton(new Rect(x, 73, tabWidth, 29), "Build", toolTab == ToolTab.Build)) SelectToolTab(ToolTab.Build);
            if (ToolButton(new Rect(x + tabWidth + 4, 73, tabWidth, 29), "Route", toolTab == ToolTab.Route)) SelectToolTab(ToolTab.Route);
            if (ToolButton(new Rect(x + (tabWidth + 4) * 2, 73, tabWidth, 29), "Props", toolTab == ToolTab.Props)) SelectToolTab(ToolTab.Props);
            if (ToolButton(new Rect(x + (tabWidth + 4) * 3, 73, tabWidth, 29), "Drafts", toolTab == ToolTab.Drafts)) SelectToolTab(ToolTab.Drafts);
            Fill(new Rect(x, 109, width, 1), Ink);

            switch (toolTab)
            {
                case ToolTab.Route: DrawRouteTools(x, width); break;
                case ToolTab.Props: DrawPropTools(x, width); break;
                case ToolTab.Drafts: DrawDraftTools(x, width); break;
                default: DrawBuildTools(x, width); break;
            }
            if (ToolButton(new Rect(x, 355, width, 32), "Prepare Local Test Drive", accent: true)) PrepareTestDrive();
        }

        private void SelectToolTab(ToolTab tab)
        {
            toolTab = tab;
            placingProp = movingProp = false;
        }

        private void DrawBuildTools(float x, float width)
        {
            lab.Text(new Rect(x, 113, width, 21), "ROAD PIECES", 15, Ink, true);
            var scroll = new Rect(x, 135, width, 79);
            Fill(scroll, Paper);
            bool canAutoClose = draft.Layout.RaceFormat == TrackRaceFormat.Circuit &&
                                draft.Layout.ActiveBranchId == InGameTrackLayout.MainBranchId;
            int paletteCount = 0;
            foreach (TrackPieceSpec piece in InGameTrackKit.All)
                if (ShowInPalette(piece.Id, canAutoClose)) paletteCount++;
            paletteScroll = GUI.BeginScrollView(scroll, paletteScroll,
                new Rect(0, 0, width - 17, paletteCount * 26f));
            int row = 0;
            foreach (TrackPieceSpec piece in InGameTrackKit.All)
            {
                if (!ShowInPalette(piece.Id, canAutoClose)) continue;
                if (!ToolButton(new Rect(1, 1 + row++ * 26, width - 20, 24), PieceLabel(piece.Id),
                        placementKind == PlacementKind.Piece && selectedPieceId == piece.Id)) continue;
                selectedPieceId = piece.Id;
                placementKind = PlacementKind.Piece;
                message = "Previewing " + PieceLabel(piece.Id) + ". Choose Place Preview on the map.";
            }
            GUI.EndScrollView();

            float half = (width - 8) / 2;
            bool automaticWidth = placementKind == PlacementKind.Merge ||
                                  placementKind == PlacementKind.Piece && selectedPieceId == InGameTrackKit.CloseId;
            bool taper = placementKind == PlacementKind.Piece && selectedPieceId == InGameTrackKit.TaperId;
            bool merge = placementKind == PlacementKind.Merge;
            if (ToolButton(new Rect(x, 221, half, 26), merge ? "Grip · Auto" : "Grip · " + selectedSurface,
                    enabled: !merge))
                selectedSurface = (TrackRoadSurface)(((int)selectedSurface + 1) % 3);
            if (ToolButton(new Rect(x + half + 8, 221, half, 26),
                    automaticWidth ? "Width · Auto" : $"{(taper ? "Entry" : "Width")} · {selectedWidth:0} m",
                    enabled: !automaticWidth)) selectedWidth = NextRoadWidth(selectedWidth);
            bool automaticAlignment = automaticWidth || placementKind != PlacementKind.Piece;
            if (ToolButton(new Rect(x, 252, half + 16, 26), automaticAlignment ? "Alignment · Auto" : AlignmentLabel(),
                    enabled: !automaticAlignment))
                alignment = (TrackWidthAlignment)(((int)alignment + 1) % 3);
            if (ToolButton(new Rect(x + half + 23, 252, half - 15, 26), "Checkpoint", placeCheckpoint))
            {
                placeCheckpoint = !placeCheckpoint;
                message = placeCheckpoint ? "Placed pieces will get required checkpoints." :
                    "Placed pieces will have no manual checkpoints.";
            }

            if (taper && ToolButton(new Rect(x, 283, width, 26), $"Taper exit · {taperExitWidth:0} m"))
                taperExitWidth = NextRoadWidth(taperExitWidth);

            bool canEditSurface = HasInspectedPiece && inspectedPieceIndex > 0;
            if (!taper && ToolButton(new Rect(x, 283, width, 26), canEditSurface
                    ? $"Apply {selectedSurface} to #{inspectedPieceIndex + 1}"
                    : "Select road to edit grip", enabled: canEditSurface))
            {
                if (draft.Layout.Route[inspectedPieceIndex].Surface == selectedSurface)
                    message = $"Piece {inspectedPieceIndex + 1} already uses {selectedSurface} grip.";
                else
                {
                    var before = CaptureDraft();
                    if (draft.Layout.TrySetSurface(inspectedPieceIndex, selectedSurface))
                        RecordEdit(before, $"Piece {inspectedPieceIndex + 1} now uses {selectedSurface} grip.");
                }
            }
            DrawHistoryTools(x, width);
        }

        private bool HasInspectedPiece => inspectedPieceIndex >= 0 &&
                                          inspectedPieceIndex < draft.Layout.Route.Count;

        private void DrawRouteTools(float x, float width)
        {
            InGameTrackLayout layout = draft.Layout;
            float half = (width - 8) / 2;
            if (ToolButton(new Rect(x, 118, half, 26), "Circuit", layout.RaceFormat == TrackRaceFormat.Circuit))
                SetRaceFormat(TrackRaceFormat.Circuit);
            if (ToolButton(new Rect(x + half + 8, 118, half, 26), "Point-to-Point",
                    layout.RaceFormat == TrackRaceFormat.PointToPoint)) SetRaceFormat(TrackRaceFormat.PointToPoint);

            bool selected = HasInspectedPiece;
            TrackPiecePlacement piece = selected ? layout.Route[inspectedPieceIndex] : default;
            if (layout.Route.Count == 1) DrawStartLevelTools(x, width);
            else lab.Text(new Rect(x, 149, width, 27), selected
                ? $"Piece {inspectedPieceIndex + 1} · {BranchLabel(piece.BranchId)} · {ElevationLabel(piece)}"
                : "Click a road piece on the map.", 14, Ink);

            bool finish = selected && layout.FinishPieceId == piece.PieceId;
            bool checkpoint = selected && (layout.IsLegacyCheckpoints || piece.IsCheckpoint);
            if (ToolButton(new Rect(x, 181, half, 26), "Checkpoint", checkpoint, selected))
            {
                bool legacy = layout.IsLegacyCheckpoints;
                var before = CaptureDraft();
                if (!layout.TrySetCheckpoint(piece.PieceId, !checkpoint, out string error)) message = error;
                else RecordEdit(before, legacy ? "Converted automatic gates to editable checkpoints and removed this mark." :
                    checkpoint ? "Required checkpoint removed." : "Required checkpoint added.");
            }
            if (ToolButton(new Rect(x + half + 8, 181, half, 26), finish ? "Clear Finish" : "Set Finish",
                    finish, selected && layout.RaceFormat == TrackRaceFormat.PointToPoint))
            {
                var before = CaptureDraft();
                if (!layout.TrySetFinish(piece.PieceId, out string error)) message = error;
                else RecordEdit(before, finish ? "Point-to-point finish cleared." : "Point-to-point finish set.");
            }
            if (ToolButton(new Rect(x, 213, half, 26), "Fork Left", placementKind == PlacementKind.ForkLeft, selected))
                ToggleJunctionPreview(PlacementKind.ForkLeft);
            if (ToolButton(new Rect(x + half + 8, 213, half, 26), "Fork Right", placementKind == PlacementKind.ForkRight, selected))
                ToggleJunctionPreview(PlacementKind.ForkRight);

            bool onSideBranch = layout.ActiveBranchId != InGameTrackLayout.MainBranchId &&
                                layout.TryGetOpenEnd(layout.ActiveBranchId, out _);
            if (ToolButton(new Rect(x, 245, width, 26), "Merge into Selected Piece",
                    placementKind == PlacementKind.Merge, onSideBranch && selected))
                ToggleJunctionPreview(PlacementKind.Merge);

            if (ToolButton(new Rect(x, 277, half, 26), $"Build · {BranchLabel(layout.ActiveBranchId)}",
                    enabled: layout.Branches.Count > 1)) SelectNextBranch();
            if (ToolButton(new Rect(x + half + 8, 277, half, 26), "Remove Last", enabled: layout.Route.Count > 1))
                RemoveLastPiece();
            DrawHistoryTools(x, width);
        }

        private void DrawStartLevelTools(float x, float width)
        {
            int current = draft.Layout.Route[0].Entry.Level;
            lab.Text(new Rect(x, 149, 50, 26), "Start L", 14, Ink, true);
            if (ToolButton(new Rect(x + 51, 149, 29, 26), "−", enabled: current > int.MinValue))
                SetStartLevel(current - 1);
            var elevationField = new Rect(x + 84, 149, width - 165, 26);
            Fill(elevationField, Paper);
            Border(elevationField, Ink, 1);
            startLevelInput = GUI.TextField(elevationField, startLevelInput, 11);
            if (ToolButton(new Rect(x + width - 77, 149, 29, 26), "+", enabled: current < int.MaxValue))
                SetStartLevel(current + 1);
            if (ToolButton(new Rect(x + width - 44, 149, 44, 26), "Set"))
            {
                if (int.TryParse(startLevelInput, out int level)) SetStartLevel(level);
                else message = "Enter a whole elevation step for the start, such as -2 or +3.";
            }
        }

        private void DrawHistoryTools(float x, float width)
        {
            float half = (width - 8) / 2;
            if (ToolButton(new Rect(x, 316, half, 27), "Undo  ·  Ctrl Z", enabled: undo.Count > 0)) Undo();
            if (ToolButton(new Rect(x + half + 8, 316, half, 27), "Redo  ·  Ctrl Y", enabled: redo.Count > 0)) Redo();
        }

        private static bool ShowInPalette(string id, bool canAutoClose) => id switch
        {
            InGameTrackKit.StartId or "fork-left" or "fork-right" or "merge-left" or "merge-right" => false,
            InGameTrackKit.CloseId => canAutoClose,
            _ => true
        };

        private static float NextRoadWidth(float width) =>
            RoadWidths[(Array.IndexOf(RoadWidths, width) + 1) % RoadWidths.Length];

        private string AlignmentLabel() => alignment switch
        {
            TrackWidthAlignment.LeftEdge => "Align · Left Edge",
            TrackWidthAlignment.RightEdge => "Align · Right Edge",
            _ => "Align · Centerline"
        };

        private void ToggleJunctionPreview(PlacementKind kind)
        {
            placementKind = placementKind == kind ? PlacementKind.Piece : kind;
            if (placementKind == PlacementKind.Piece) message = "Junction preview canceled.";
            else if (kind == PlacementKind.Merge)
                message = "Preview the merge into the selected piece. Choose Place Merge on the map.";
            else message = "Preview the fork after the selected piece. Choose Place Fork on the map.";
        }

        private void SetRaceFormat(TrackRaceFormat format)
        {
            if (draft.Layout.RaceFormat == format) return;
            var before = CaptureDraft();
            if (!draft.Layout.TrySetRaceFormat(format, out string error)) { message = error; return; }
            placementKind = PlacementKind.Piece;
            if (format == TrackRaceFormat.PointToPoint && selectedPieceId == InGameTrackKit.CloseId)
                selectedPieceId = "straight-short";
            RecordEdit(before, format == TrackRaceFormat.Circuit ? "Connect the main road back to the start." :
                "Select the last main road piece and choose Set Finish to end the route.");
        }

        private void SetStartLevel(int level)
        {
            if (draft.Layout.Route[0].Entry.Level == level) return;
            var before = CaptureDraft();
            if (!draft.Layout.TrySetStartLevel(level, out string error)) { message = error; return; }
            startLevelInput = level.ToString();
            mapLevel = null;
            RecordEdit(before, $"Start moved to {LevelLabel(level)}. Height span limit · {draft.Layout.ElevationSpanLimit} steps.");
        }

        private void SelectNextBranch()
        {
            IReadOnlyList<TrackBranch> branches = draft.Layout.Branches;
            for (int i = 0; i < branches.Count; i++)
                if (branches[i].Id == draft.Layout.ActiveBranchId)
                {
                    SelectBranch(branches[(i + 1) % branches.Count].Id);
                    return;
                }
        }

        private void SelectBranch(string id)
        {
            if (!draft.Layout.TrySelectBranch(id)) return;
            placementKind = PlacementKind.Piece;
            if (id != InGameTrackLayout.MainBranchId && selectedPieceId == InGameTrackKit.CloseId)
                selectedPieceId = "straight-short";
            if (draft.Layout.TryGetOpenEnd(id, out TrackSocket end))
            {
                if (mapLevel.HasValue) SetMapLevel(end.Level);
                message = $"Building on {BranchLabel(id)} at {LevelLabel(end.Level)}.";
            }
            else message = $"{BranchLabel(id)} is connected. Select an open end to build or a road piece to fork.";
        }

        private void DrawPropTools(float x, float width)
        {
            lab.Text(new Rect(x, 113, width, 22), "TRACKSIDE PROPS", 15, Ink, true);
            if (ToolButton(new Rect(x, 140, width, 30), "Prop · " + InGameTrackPropKit.All[selectedPropIndex].Id))
                selectedPropIndex = (selectedPropIndex + 1) % InGameTrackPropKit.All.Count;
            if (ToolButton(new Rect(x, 179, width, 30), placingProp ? "Placing · click the road" : "Place Prop", placingProp))
            {
                placingProp = !placingProp;
                movingProp = false;
            }
            bool canEditProp = inspectedPropIndex >= 0 && inspectedPropIndex < draft.Props.Count;
            string propLabel = canEditProp
                ? $"Prop {inspectedPropIndex + 1} · {draft.Props[inspectedPropIndex].Spec.Id}"
                : "Click a prop on the map to select it.";
            lab.Text(new Rect(x, 222, width, 29), propLabel, 14, Ink, wrap: true);
            if (ToolButton(new Rect(x, 258, width, 30), movingProp ? "Moving · click the road" : "Move Selected",
                    selected: movingProp, enabled: canEditProp))
            { movingProp = true; placingProp = false; }
            if (ToolButton(new Rect(x, 296, width, 30), "Remove Selected", enabled: canEditProp))
            {
                var before = CaptureDraft();
                if (draft.TryRemoveProp(inspectedPropIndex))
                {
                    inspectedPropIndex = -1;
                    movingProp = false;
                    RecordEdit(before, "Selected prop removed.");
                }
            }
        }

        private void DrawDraftTools(float x, float width)
        {
            lab.Text(new Rect(x, 113, width, 21), "TRACK NAME", 15, Ink, true);
            var nameRect = new Rect(x, 136, width, 26);
            Fill(nameRect, Color.Lerp(Cream, Color.white, .55f));
            Border(nameRect, Ink, 1);
            if (trackNameField == null)
            {
                trackNameField = new GUIStyle(GUI.skin.textField)
                {
                    alignment = TextAnchor.MiddleLeft, fontSize = 14, padding = new RectOffset(7, 7, 1, 1)
                };
                trackNameField.normal.background = trackNameField.hover.background =
                    trackNameField.active.background = trackNameField.focused.background = null;
                trackNameField.normal.textColor = trackNameField.hover.textColor =
                    trackNameField.active.textColor = trackNameField.focused.textColor = Ink;
            }
            GUI.SetNextControlName("track-name");
            string updated = GUI.TextField(nameRect, nameBuffer ?? string.Empty, 48, trackNameField);
            if (GUI.GetNameOfFocusedControl() == "track-name") Border(nameRect, Rust, 2);
            if (updated != nameBuffer)
            {
                nameBuffer = updated;
                dirty = true;
                confirmClose = false;
            }

            float half = (width - 8) / 2;
            if (ToolButton(new Rect(x, 169, half, 26), "Save Draft")) Save();
            if (ToolButton(new Rect(x + half + 8, 169, half, 26), "Export JSON")) Export();
            if (ToolButton(new Rect(x, 202, 90, 26), "New Draft")) NewDraft();
            if (ToolButton(new Rect(x + 98, 202, width - 98, 26), "Theme · " + draft.ThemeId))
            {
                var before = CaptureDraft();
                draft.SetTheme(draft.ThemeId == "workshop" ? "patio" :
                    draft.ThemeId == "patio" ? "market" : "workshop");
                RecordEdit(before, "Track theme changed.");
            }

            lab.Text(new Rect(x, 232, width, 20), "LOCAL DRAFTS", 15, Ink, true);
            var scroll = new Rect(x, 255, width, 88);
            Fill(scroll, Paper);
            if (saved.Count == 0)
                lab.Text(new Rect(x + 7, 260, width - 14, 24), "No saved drafts", 14, Ink);
            libraryScroll = GUI.BeginScrollView(scroll, libraryScroll,
                new Rect(0, 0, width - 17, saved.Count * 26f));
            for (int i = 0; i < saved.Count; i++)
            {
                (string id, string name) entry = saved[i];
                float row = 1 + i * 26;
                bool pending = pendingDeleteId == entry.id &&
                               Time.realtimeSinceStartupAsDouble < deleteConfirmUntil;
                if (ToolButton(new Rect(1, row, width - 114, 24), entry.name, entry.id == draft.LocalId, alignLeft: true))
                { Load(entry.id); break; }
                if (ToolButton(new Rect(width - 108, row, 43, 24), "Copy"))
                { DuplicateSaved(entry.id); break; }
                if (ToolButton(new Rect(width - 61, row, 41, 24), pending ? "Sure?" : "Del"))
                { DeleteSaved(entry.id); break; }
            }
            GUI.EndScrollView();
        }

        private bool ToolButton(Rect rect, string label, bool selected = false, bool enabled = true,
            bool accent = false, bool alignLeft = false)
        {
            bool hovered = enabled && rect.Contains(Event.current.mousePosition);
            Fill(rect, !enabled ? Paper : hovered ? Orange : selected ? SelectedTool : accent ? Green : Cream);
            Border(rect, hovered ? Rust : Ink, 1);
            if (selected) Fill(new Rect(rect.x, rect.y, 3, rect.height), Rust);
            lab.Text(new Rect(rect.x + 5, rect.y, rect.width - 10, rect.height), label, 14,
                !enabled ? new Color(.34f, .30f, .23f) : accent && !hovered ? Cream : Ink,
                selected || accent, alignLeft ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
            bool previousEnabled = GUI.enabled;
            GUI.enabled = previousEnabled && enabled;
            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
            GUI.enabled = previousEnabled;
            return clicked;
        }

        private void DrawMap(Rect panel)
        {
            lab.Card(panel, Cream);
            var viewport = new Rect(panel.x + 8, panel.y + 42, panel.width - 16, panel.height - 91);
            var area = new Rect(0, 0, viewport.width, viewport.height);
            InGameTrackLayout layout = draft.Layout;
            IReadOnlyList<TrackPiecePlacement> route = layout.Route;
            RefreshMapDiagnostics();
            bool hasPreview = TryPreview(out TrackPiecePlacement preview, out string previewError);
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;
            int minLevel = route[0].Entry.Level, maxLevel = minLevel;
            foreach (TrackPiecePlacement piece in route)
            {
                IncludeMapBounds(piece, ref minX, ref maxX, ref minZ, ref maxZ);
                minLevel = Mathf.Min(minLevel, Mathf.Min(piece.Entry.Level, piece.Exit.Level));
                maxLevel = Mathf.Max(maxLevel, Mathf.Max(piece.Entry.Level, piece.Exit.Level));
            }
            if (hasPreview)
            {
                IncludeMapBounds(preview, ref minX, ref maxX, ref minZ, ref maxZ);
                minLevel = Mathf.Min(minLevel, Mathf.Min(preview.Entry.Level, preview.Exit.Level));
                maxLevel = Mathf.Max(maxLevel, Mathf.Max(preview.Entry.Level, preview.Exit.Level));
            }
            if (mapLevel < minLevel || mapLevel > maxLevel) mapLevel = null;
            float spanX = Mathf.Max(22f, maxX - minX + 12f);
            float spanZ = Mathf.Max(22f, maxZ - minZ + 12f);
            float scale = Mathf.Min((area.width - 60f) / spanX, (area.height - 60f) / spanZ) * mapZoom;
            float centerX = area.center.x - (minX + maxX) * .5f * scale + mapPan.x;
            float centerY = area.center.y + (minZ + maxZ) * .5f * scale + mapPan.y;
            GUI.BeginGroup(viewport);
            Tile(area, lab.Texture("Art/Stage8/CuttingMatRoad", false), Green);
            Fill(area, MatShade);
            var grid = new Color(.87f, .89f, .69f, .13f);
            for (float x = 16; x < area.width; x += 24) Fill(new Rect(x, 0, 1, area.height), grid);
            for (float y = 16; y < area.height; y += 24) Fill(new Rect(0, y, area.width, 1), grid);
            // Draw other decks first so a dim upper road cannot cover the selected deck.
            for (int pass = 0; pass < (mapLevel.HasValue ? 2 : 1); pass++)
            {
                for (int i = 0; i < route.Count; i++)
                {
                    TrackPiecePlacement piece = route[i];
                    bool onLevel = OnMapLevel(piece);
                    if (mapLevel.HasValue && onLevel != (pass == 1)) continue;
                    bool conflicting = IsOverlappingPiece(i) || problemPieces[i];
                    Color color = piece.Surface switch
                    {
                        TrackRoadSurface.Slick => new Color(.55f, .78f, 1f),
                        TrackRoadSurface.HighGrip => new Color(.85f, .95f, .5f),
                        _ => new Color(.98f, .74f, .23f)
                    };
                    if (piece.Exit.Level != 0 || piece.Entry.Level != 0)
                        color = Color.Lerp(color, Color.magenta, .3f);
                    if (piece.BranchId != InGameTrackLayout.MainBranchId)
                        color = Color.Lerp(color, new Color(.45f, .65f, 1f), .4f);
                    if (conflicting) color = new Color(1f, .18f, .14f);
                    if (!onLevel) color.a = .14f;
                    DrawPiecePath(piece, centerX, centerY, scale, color, false);
                }
            }
            if (showAiLine && bakedGuide != null && roadOverlaps.Count == 0 &&
                supportOverlaps.Count == 0 && firstPropIssue == null)
                DrawBakedGuide(bakedGuide, layout.MainRoute, centerX, centerY, scale);
            for (int i = 0; i < route.Count; i++)
            {
                TrackPiecePlacement piece = route[i];
                if (!OnMapLevel(piece)) continue;
                bool conflicting = IsOverlappingPiece(i) || problemPieces[i];
                Rect badgeRect = PieceBadge(piece, centerX, centerY, scale);
                Fill(badgeRect, conflicting ? Rust : i == inspectedPieceIndex ? Orange : Ink);
                lab.Text(badgeRect, (i + 1).ToString(), 14, i == inspectedPieceIndex && !conflicting ? Ink : Cream,
                    true, TextAnchor.MiddleCenter);
            }
            TrackSocket start = route[0].Entry;
            Vector2 startPoint = PiecePoint(route[0], 0f, centerX, centerY, scale);
            bool startOnLevel = !mapLevel.HasValue || mapLevel.Value == start.Level;
            Fill(new Rect(startPoint.x - 6f, startPoint.y - 6f, 12f, 12f),
                startOnLevel ? Color.green : new Color(0f, 1f, 0f, .22f));
            if (startOnLevel)
                lab.Text(new Rect(startPoint.x - 40, startPoint.y - 28, 80, 22),
                    $"START {LevelLabel(start.Level)}", 12, Cream, true,
                    TextAnchor.MiddleCenter);
            DrawCourseMarkers(centerX, centerY, scale);
            if (hasPreview)
            {
                DrawPiecePath(preview, centerX, centerY, scale, new Color(.3f, .95f, 1f, .24f), true);
                if (PreviewHasCheckpoint(preview))
                    DrawGate(preview, InGameTrackRuntimeBuilder.ManualCheckpointU, "CP", GateColor,
                        centerX, centerY, scale);
                Vector2 landing = PiecePoint(preview, 1f, centerX, centerY, scale);
                Fill(new Rect(landing.x - 5f, landing.y - 5f, 10f, 10f), Color.cyan);
                string widthLabel = WidthLabel(preview);
                string previewName = placementKind == PlacementKind.Merge ? "MERGE" : PieceLabel(preview.Spec.Id);
                string checkpointLabel = PreviewHasCheckpoint(preview) ? "  ·  CP" : string.Empty;
                bool mainCircuit = placementKind == PlacementKind.Piece &&
                                   layout.ActiveBranchId == InGameTrackLayout.MainBranchId &&
                                   layout.RaceFormat == TrackRaceFormat.Circuit;
                if (mainCircuit && preview.Exit != start)
                    DrawLine(landing, startPoint, 1f, new Color(.55f, 1f, .6f, .65f));
                Fill(new Rect(0, 0, area.width, 24), Ink);
                lab.Text(new Rect(9, 0, area.width - (mainCircuit ? 105 : 18), 24),
                    $"{previewName}  ·  {ElevationLabel(preview)}  ·  {widthLabel}{checkpointLabel}", 13, Cream, true);
                if (mainCircuit)
                {
                    float gap = Vector2.Distance(landing, startPoint) / scale * InGameTrackRuntimeBuilder.CellSize;
                    lab.Text(new Rect(area.width - 94, 0, 85, 24), $"Gap · {gap:0.0} m", 12, Cream,
                        alignment: TextAnchor.MiddleRight);
                }
            }
            else if (placementKind != PlacementKind.Piece || layout.TryGetOpenEnd(layout.ActiveBranchId, out _))
            {
                Fill(new Rect(0, 0, area.width, 39), Ink);
                lab.Text(new Rect(9, 1, area.width - 18, 39),
                    "Preview unavailable · " + previewError, 13, Cream, true, wrap: true);
            }
            for (int propIndex = 0; propIndex < draft.Props.Count; propIndex++)
            {
                InGameTrackProp prop = draft.Props[propIndex];
                if (!OnMapLevel(route[prop.RoutePiece], prop.U))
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
            DrawOpenEnds(centerX, centerY, scale);
            float legend = area.height - 23;
            Fill(new Rect(0, legend, area.width, 23), Ink);
            MapKey(10, legend, "Preview", Color.cyan);
            MapKey(75, legend, "Invalid", new Color(1f, .18f, .14f));
            MapKey(135, legend, "Gate", GateColor);
            MapKey(182, legend, "Recovery", RecoveryColor);
            MapKey(251, legend, "AI line", new Color(.2f, 1f, .48f));
            lab.Text(new Rect(306, legend, area.width - 316, 23),
                "Wheel zoom  ·  Right-drag pan", 12, Cream, alignment: TextAnchor.MiddleRight);
            Event input = Event.current;
            if (input.type == EventType.ScrollWheel && area.Contains(input.mousePosition))
            { mapZoom = Mathf.Clamp(mapZoom * (input.delta.y > 0 ? .9f : 1.1f), .5f, 3f); input.Use(); }
            if (input.type == EventType.MouseDrag && (input.button == 1 || input.button == 2) &&
                area.Contains(input.mousePosition))
            { mapPan += input.delta; input.Use(); }
            if (input.type == EventType.MouseDown && input.button == 0 &&
                area.Contains(input.mousePosition) && input.mousePosition.y < legend)
            {
                if (placingProp || movingProp)
                    PlacePropOnMap(input.mousePosition, centerX, centerY, scale);
                else if (!(toolTab == ToolTab.Props && InspectProp(input.mousePosition, route, centerX, centerY, scale)) &&
                         !(placementKind == PlacementKind.Piece && InspectOpenEnd(input.mousePosition, centerX, centerY, scale)))
                    InspectPiece(input.mousePosition, route, centerX, centerY, scale);
                input.Use();
            }
            GUI.EndGroup();
            Border(viewport, Ink, 1);

            int issuePiece = FirstIssuePiece();
            float toolbar = panel.y + 8;
            if (topologyIssues.Count > 1 && ToolButton(new Rect(panel.x + 8, toolbar, 105, 26),
                    $"Issue {topologyIssueIndex + 1}/{topologyIssues.Count}"))
                topologyIssueIndex = (topologyIssueIndex + 1) % topologyIssues.Count;
            if (topologyIssues.Count <= 1 && ToolButton(new Rect(panel.x + 8, toolbar, 105, 26),
                    "Find Red", enabled: issuePiece >= 0))
                FocusPiece(issuePiece, route, area, centerX, centerY, scale);
            if (ToolButton(new Rect(panel.x + 119, toolbar, 25, 26), "−"))
                SetMapLevel(mapLevel.HasValue ? mapLevel.Value > minLevel ? mapLevel.Value - 1 : null : maxLevel);
            if (ToolButton(new Rect(panel.x + 148, toolbar, 61, 26),
                    mapLevel.HasValue ? LevelLabel(mapLevel.Value) : "All", mapLevel.HasValue)) SetMapLevel(null);
            if (ToolButton(new Rect(panel.x + 213, toolbar, 25, 26), "+"))
                SetMapLevel(mapLevel.HasValue ? mapLevel.Value < maxLevel ? mapLevel.Value + 1 : null : minLevel);
            if (ToolButton(new Rect(panel.x + 244, toolbar, 113, 26),
                    showAiLine ? "AI Line · On" : "AI Line · Off", selected: showAiLine))
                showAiLine = !showAiLine;
            if (ToolButton(new Rect(panel.x + 363, toolbar, 118, 26), "Reset View"))
            { mapPan = Vector2.zero; mapZoom = 1f; }
            string status = topologyIssues.Count > 0 ? topologyIssues[topologyIssueIndex] : roadOverlaps.Count > 0
                ? $"RED PIECES {roadOverlaps[0].First + 1} + {roadOverlaps[0].Second + 1} OVERLAP: " +
                  $"NEED {InGameTrackRouteValidator.MinimumDeckClearance:0.0} m HEIGHT GAP OR A REROUTE."
                : supportOverlaps.Count > 0
                    ? $"RED PIECES {supportOverlaps[0].Bridge + 1} + {supportOverlaps[0].Road + 1}: BRIDGE SUPPORT BLOCKS ROAD."
                : firstPropIssue != null ? firstPropIssue
                : laneBlocked ? blockedLanePiece >= 0
                    ? $"RED PIECE {blockedLanePiece + 1}: NO CAR-WIDTH PATH THROUGH ITS OBSTACLES."
                    : "RED OBSTACLES: NO CONTINUOUS CAR-WIDTH LANE ALONG THE MAIN ROAD."
                : "Road clearance passes. Prepare Local Test Drive to check props and load.";
            lab.Text(new Rect(panel.x + 10, viewport.yMax + 3, 320, 40), status, 12,
                topologyIssues.Count > 0 || issuePiece >= 0 ? Rust : Ink, wrap: true);
            if (ToolButton(new Rect(panel.xMax - 150, viewport.yMax + 9, 142, 32), PlacementLabel(),
                    enabled: hasPreview, accent: true))
                PlacePreview();
        }

        private void MapKey(float x, float y, string label, Color color)
        {
            Fill(new Rect(x, y + 9, 6, 6), color);
            lab.Text(new Rect(x + 10, y, 52, 23), label, 12, Cream);
        }

        private bool OnMapLevel(TrackPiecePlacement piece) =>
            !mapLevel.HasValue || piece.TouchesLevel(mapLevel.Value);

        private bool OnMapLevel(TrackPiecePlacement piece, float u) =>
            !mapLevel.HasValue || piece.SampleOnLevel(u, mapLevel.Value);

        private void SetMapLevel(int? level)
        {
            mapLevel = level;
            inspectedPropIndex = -1;
            movingProp = false;
            if (!HasInspectedPiece || OnMapLevel(draft.Layout.Route[inspectedPieceIndex])) return;
            inspectedPieceIndex = -1;
            placementKind = PlacementKind.Piece;
        }

        private static string LevelLabel(int level) => $"L{level:+0;-0;0}";

        private static string ElevationLabel(TrackPiecePlacement piece) => piece.Entry.Level == piece.Exit.Level
            ? LevelLabel(piece.Entry.Level)
            : $"{LevelLabel(piece.Entry.Level)} → {LevelLabel(piece.Exit.Level)}";

        private string WidthLabel(TrackPiecePlacement piece)
        {
            float entry = piece.WidthAt(0f, draft.RoadWidth);
            float exit = piece.WidthAt(1f, draft.RoadWidth);
            return Mathf.Approximately(entry, exit) ? $"{entry:0.#} m" : $"{entry:0.#} → {exit:0.#} m";
        }

        private static string BranchLabel(string id) => id == InGameTrackLayout.MainBranchId ? "Main" : id.Replace('-', ' ');

        private static void IncludeMapBounds(TrackPiecePlacement piece,
            ref float minX, ref float maxX, ref float minZ, ref float maxZ)
        {
            for (int sample = 0; sample <= 4; sample++)
            {
                Vector3 point = InGameTrackRuntimeBuilder.Sample(piece, sample / 4f) /
                                InGameTrackRuntimeBuilder.CellSize;
                minX = Mathf.Min(minX, point.x);
                maxX = Mathf.Max(maxX, point.x);
                minZ = Mathf.Min(minZ, point.z);
                maxZ = Mathf.Max(maxZ, point.z);
            }
        }

        private static Vector2 MapPoint(Vector3 point, float centerX, float centerY, float scale)
        {
            float pixelsPerMeter = scale / InGameTrackRuntimeBuilder.CellSize;
            return new Vector2(centerX + point.x * pixelsPerMeter, centerY - point.z * pixelsPerMeter);
        }

        private static Vector2 PiecePoint(TrackPiecePlacement piece, float u,
            float centerX, float centerY, float scale) =>
            MapPoint(InGameTrackRuntimeBuilder.Sample(piece, u), centerX, centerY, scale);

        private static Vector2 MapHeading(TrackPiecePlacement piece, float u)
        {
            Vector3 tangent = InGameTrackRuntimeBuilder.Tangent(piece, u);
            return new Vector2(tangent.x, -tangent.z).normalized;
        }

        private Rect PieceBadge(TrackPiecePlacement piece, float centerX, float centerY, float scale)
        {
            InGameTrackLayout layout = draft.Layout;
            Vector2 point = PiecePoint(piece, .5f, centerX, centerY, scale);
            bool hasRecovery = piece.IsCheckpoint || layout.IsLegacyCheckpoints && toolTab == ToolTab.Route ||
                               layout.HasFinish && piece.PieceId == layout.MainRoute[^1].PieceId;
            if (hasRecovery)
            {
                Vector2 edge = MapRoadEdge(piece, .5f, scale);
                point -= edge + edge.normalized * 12f;
            }
            return new Rect(point.x - 12, point.y - 10, 24, 20);
        }

        private void DrawCourseMarkers(float centerX, float centerY, float scale)
        {
            InGameTrackLayout layout = draft.Layout;
            IReadOnlyList<TrackPiecePlacement> checkpoints = layout.CheckpointPieces;
            if (!layout.IsLegacyCheckpoints || toolTab == ToolTab.Route)
                for (int i = 0; i < checkpoints.Count; i++)
                    DrawGate(checkpoints[i], layout.IsLegacyCheckpoints ? 1f : InGameTrackRuntimeBuilder.ManualCheckpointU,
                        $"CP {i + 1}", GateColor, centerX, centerY, scale);

            if (layout.RaceFormat == TrackRaceFormat.PointToPoint && layout.FinishPieceId != 0)
            {
                int finish = PieceIndex(layout.FinishPieceId);
                if (finish >= 0) DrawGate(layout.Route[finish], 1f, "FINISH", Color.white, centerX, centerY, scale);
            }
            else if (!layout.IsLegacyCheckpoints && layout.IsClosed)
                DrawGate(layout.MainRoute[layout.MainRoute.Count - 1], 1f, "LAP", Color.white, centerX, centerY, scale);

            foreach (TrackBranch branch in layout.Branches)
            {
                if (branch.Id == InGameTrackLayout.MainBranchId) continue;
                DrawJunction(branch.SplitPieceId, 1f, "S", centerX, centerY, scale);
                if (branch.MergePieceId != 0) DrawJunction(branch.MergePieceId, 0f, "M", centerX, centerY, scale);
            }
        }

        private void DrawJunction(int pieceId, float u, string label, float centerX, float centerY, float scale)
        {
            int index = PieceIndex(pieceId);
            if (index < 0) return;
            TrackPiecePlacement piece = draft.Layout.Route[index];
            if (!OnMapLevel(piece, u)) return;
            Vector2 point = PiecePoint(piece, u, centerX, centerY, scale);
            var marker = new Rect(point.x - 8f, point.y - 8f, 16f, 16f);
            Fill(marker, Ink);
            lab.Text(marker, label, 12, Cream, true, TextAnchor.MiddleCenter);
        }

        private void DrawGate(TrackPiecePlacement piece, float u, string label, Color color,
            float centerX, float centerY, float scale)
        {
            if (OnMapLevel(piece, u))
            {
                Vector2 point = PiecePoint(piece, u, centerX, centerY, scale);
                Vector2 heading = MapHeading(piece, u);
                Vector2 side = new(-heading.y, heading.x);
                Vector2 edge = side * ((piece.WidthAt(u, draft.RoadWidth) - .6f) * .5f * scale /
                                       InGameTrackRuntimeBuilder.CellSize);
                DrawLine(point - edge, point + edge, 2.5f, color);
                Vector2 labelPoint = point + side * (edge.magnitude + 12f) - heading * 6f;
                var badge = new Rect(labelPoint.x - 19f, labelPoint.y - 8f, 38f, 16f);
                Fill(badge, Ink);
                lab.Text(badge, label, 11, color, true, TextAnchor.MiddleCenter);
            }

            float recoveryU = InGameTrackRuntimeBuilder.RecoveryU;
            if (!OnMapLevel(piece, recoveryU)) return;
            Vector2 recovery = PiecePoint(piece, recoveryU, centerX, centerY, scale);
            Vector2 travel = MapHeading(piece, recoveryU);
            Vector2 perpendicular = new(-travel.y, travel.x);
            Vector2 tip = recovery + travel * 9f;
            DrawLine(recovery - travel * 5f, tip, 2f, RecoveryColor);
            DrawLine(tip, tip - travel * 6f + perpendicular * 4f, 2f, RecoveryColor);
            DrawLine(tip, tip - travel * 6f - perpendicular * 4f, 2f, RecoveryColor);
        }

        private int PieceIndex(int pieceId)
        {
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            for (int i = 0; i < route.Count; i++)
                if (route[i].PieceId == pieceId) return i;
            return -1;
        }

        private bool TryOpenEndPosition(TrackBranch branch, float centerX, float centerY, float scale, out Vector2 point)
        {
            point = default;
            if (!draft.Layout.TryGetOpenEnd(branch.Id, out TrackSocket end) ||
                mapLevel.HasValue && mapLevel.Value != end.Level) return false;
            point = PiecePoint(branch.Road[^1], 1f, centerX, centerY, scale);
            return true;
        }

        private void DrawOpenEnds(float centerX, float centerY, float scale)
        {
            foreach (TrackBranch branch in draft.Layout.Branches)
            {
                if (!TryOpenEndPosition(branch, centerX, centerY, scale, out Vector2 point)) continue;
                Color color = branch.Id == draft.Layout.ActiveBranchId ? Color.cyan : Orange;
                var socket = new Rect(point.x - 6f, point.y - 6f, 12f, 12f);
                Fill(socket, branch.Id == InGameTrackLayout.MainBranchId ? Ink : Rust);
                Border(socket, color, 2);
            }
        }

        private bool InspectOpenEnd(Vector2 mouse, float centerX, float centerY, float scale)
        {
            string closest = null;
            float nearest = 9f * 9f;
            foreach (TrackBranch branch in draft.Layout.Branches)
            {
                if (!TryOpenEndPosition(branch, centerX, centerY, scale, out Vector2 point)) continue;
                float distance = (point - mouse).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                closest = branch.Id;
            }
            if (closest == null) return false;
            SelectBranch(closest);
            return true;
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
            topologyIssues = draft.Layout.ValidateTopology();
            topologyIssueIndex = 0;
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
            laneBlocked = draft.Layout.HasFinish &&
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
            mapPan += area.center - PiecePoint(piece, .5f, centerX, centerY, scale);
            mapLevel = piece.Entry.Level;
            inspectedPieceIndex = index;
            inspectedPropIndex = -1;
            placingProp = false;
            movingProp = false;
            placementKind = PlacementKind.Piece;
            message = $"Focused red piece {index + 1} at {LevelLabel(piece.Entry.Level)}.";
        }

        private void DrawBakedGuide(Vector3[][] guide, IReadOnlyList<TrackPiecePlacement> route,
            float centerX, float centerY, float scale)
        {
            Vector2 first = default;
            Vector2 previous = default;
            bool hasPrevious = false;
            var color = new Color(.2f, 1f, .48f, .9f);
            for (int i = 0; i < guide.Length && i < route.Count; i++)
            {
                if (!OnMapLevel(route[i]))
                { hasPrevious = false; continue; }
                foreach (Vector3 point in guide[i])
                {
                    Vector2 next = MapPoint(point, centerX, centerY, scale);
                    if (!hasPrevious) first = next;
                    else DrawLine(previous, next, 2.5f, color);
                    previous = next;
                    hasPrevious = true;
                }
            }
            if (!mapLevel.HasValue && hasPrevious && draft.Layout.RaceFormat == TrackRaceFormat.Circuit)
                DrawLine(previous, first, 2.5f, color);
        }

        private bool InspectProp(Vector2 mouse, IReadOnlyList<TrackPiecePlacement> route,
            float centerX, float centerY, float scale)
        {
            float nearest = 15f * 15f;
            int selected = -1;
            for (int i = 0; i < draft.Props.Count; i++)
            {
                InGameTrackProp prop = draft.Props[i];
                if (!OnMapLevel(route[prop.RoutePiece], prop.U)) continue;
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
            placementKind = PlacementKind.Piece;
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
            float nearest = float.PositiveInfinity;
            int selected = -1;
            for (int i = route.Count - 1; i >= 0; i--)
                if (OnMapLevel(route[i]) && PieceBadge(route[i], centerX, centerY, scale).Contains(mouse))
                { selected = i; break; }
            if (selected < 0)
            {
                for (int i = 0; i < route.Count; i++)
                {
                    if (!OnMapLevel(route[i])) continue;
                    for (int sample = 0; sample <= 16; sample++)
                    {
                        float u = sample / 16f;
                        if (!OnMapLevel(route[i], u)) continue;
                        Vector2 point = PiecePoint(route[i], u, centerX, centerY, scale);
                        float radius = Mathf.Max(11f, route[i].WidthAt(u, draft.RoadWidth) * .5f * scale /
                                                     InGameTrackRuntimeBuilder.CellSize + 3f);
                        float distance = (point - mouse).sqrMagnitude;
                        if (distance > radius * radius || distance >= nearest) continue;
                        nearest = distance;
                        selected = i;
                    }
                }
            }
            if (selected < 0) return;
            inspectedPropIndex = -1;
            inspectedPieceIndex = selected;
            TrackPiecePlacement piece = route[selected];
            if (toolTab == ToolTab.Build) selectedSurface = piece.Surface;
            message = $"Piece {selected + 1} · {PieceLabel(piece.Spec.Id)} · {BranchLabel(piece.BranchId)} · " +
                      $"{ElevationLabel(piece)} · {WidthLabel(piece)}" +
                      (IsOverlappingPiece(selected) ? "  •  RED: ROAD OR SUPPORT OVERLAP" :
                          problemPieces[selected] ? "  •  RED: CHECK ROAD PROPS / LANE CLEARANCE" :
                          string.Empty);
        }

        private void DrawPiecePath(TrackPiecePlacement piece, float centerX,
            float centerY, float scale, Color color, bool edges)
        {
            Vector2 previous = PiecePoint(piece, 0f, centerX, centerY, scale);
            Vector2 previousEdge = Vector2.zero;
            if (edges) previousEdge = MapRoadEdge(piece, 0f, scale);
            for (int step = 1; step <= 16; step++)
            {
                float u = step / 16f;
                Vector2 next = PiecePoint(piece, u, centerX, centerY, scale);
                float thickness = piece.WidthAt(u - 1f / 32f, draft.RoadWidth) * scale /
                                  InGameTrackRuntimeBuilder.CellSize;
                DrawLine(previous, next, Mathf.Max(1.5f, thickness), color);
                if (edges)
                {
                    Vector2 nextEdge = MapRoadEdge(piece, u, scale);
                    DrawLine(previous - previousEdge, next - nextEdge, 2f, Color.cyan);
                    DrawLine(previous + previousEdge, next + nextEdge, 2f, Color.cyan);
                    if (step == 1) DrawLine(previous - previousEdge, previous + previousEdge, 1f, Color.cyan);
                    if (step == 16) DrawLine(next - nextEdge, next + nextEdge, 1f, Color.cyan);
                    previousEdge = nextEdge;
                }
                previous = next;
            }
        }

        private Vector2 MapRoadEdge(TrackPiecePlacement piece, float u, float scale)
        {
            Vector3 right = InGameTrackRuntimeBuilder.Right(piece, u);
            float halfWidth = piece.WidthAt(u, draft.RoadWidth) * .5f * scale / InGameTrackRuntimeBuilder.CellSize;
            return new Vector2(right.x, -right.z) * halfWidth;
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
            InGameTrackKit.TaperId => "WIDTH TAPER",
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
                if (!OnMapLevel(route[pieceIndex])) continue;
                for (int sample = 0; sample <= 20; sample++)
                {
                    float u = sample / 20f;
                    if (!OnMapLevel(route[pieceIndex], u)) continue;
                    Vector2 point = PiecePoint(route[pieceIndex], u, centerX, centerY, scale);
                    float distance = (mouse - point).sqrMagnitude;
                    float halfWidth = route[pieceIndex].WidthAt(u, draft.RoadWidth) * .5f * scale /
                                      InGameTrackRuntimeBuilder.CellSize;
                    if (distance > halfWidth * halfWidth || distance >= bestDistance) continue;
                    bestDistance = distance;
                    bestPiece = pieceIndex;
                    bestU = u;
                    bestPoint = point;
                }
            }
            if (bestPiece < 0)
            { message = "Click a road surface on the selected level, or switch to ALL."; return; }
            float halfWidthPixels = route[bestPiece].WidthAt(bestU, draft.RoadWidth) * .5f * scale /
                                    InGameTrackRuntimeBuilder.CellSize;
            Vector2 heading = MapHeading(route[bestPiece], bestU);
            Vector2 right = new(-heading.y, heading.x);
            float v = Mathf.Clamp(Vector2.Dot(mouse - bestPoint, right) / halfWidthPixels, -1f, 1f);
            bool moved = movingProp;
            var before = CaptureDraft();
            string error;
            bool success = moved
                ? draft.TryMoveProp(inspectedPropIndex, bestPiece, bestU, v,
                    draft.Props[inspectedPropIndex].Yaw, out error)
                : draft.TryAddProp(InGameTrackPropKit.All[selectedPropIndex].Id,
                    bestPiece, bestU, v, 0f, out error);
            if (!success)
            { message = error; return; }
            if (moved) movingProp = false;
            else inspectedPropIndex = draft.Props.Count - 1;
            RecordEdit(before, moved ? "Prop moved. Test Drive will check route clearance." :
                "Prop placed. Test Drive will check route clearance.");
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

        private bool TryPreview(out TrackPiecePlacement preview, out string error)
        {
            InGameTrackLayout layout = draft.Layout;
            int selectedId = HasInspectedPiece ? layout.Route[inspectedPieceIndex].PieceId : 0;
            switch (placementKind)
            {
                case PlacementKind.ForkLeft:
                case PlacementKind.ForkRight:
                    return layout.TryPreviewFork(selectedId, placementKind == PlacementKind.ForkLeft,
                        selectedWidth, selectedSurface, out preview, out error);
                case PlacementKind.Merge:
                    return layout.TryPreviewMerge(selectedId, out preview, out error);
                default:
                    return layout.TryPreview(selectedPieceId, selectedSurface, selectedWidth, PlacementExitWidth,
                        alignment, placeCheckpoint, out preview, out error);
            }
        }

        private float PlacementExitWidth => selectedPieceId == InGameTrackKit.TaperId ? taperExitWidth : selectedWidth;

        private bool PreviewHasCheckpoint(TrackPiecePlacement preview) =>
            preview.IsCheckpoint || placementKind != PlacementKind.Piece && placeCheckpoint;

        private string PlacementLabel() => placementKind switch
        {
            PlacementKind.ForkLeft or PlacementKind.ForkRight => "Place Fork",
            PlacementKind.Merge => "Place Merge",
            _ => "Place Preview"
        };

        private void PlacePreview()
        {
            InGameTrackLayout layout = draft.Layout;
            int selectedId = HasInspectedPiece ? layout.Route[inspectedPieceIndex].PieceId : 0;
            bool legacy = layout.IsLegacyCheckpoints;
            var before = CaptureDraft();
            string error;
            bool placed = placementKind switch
            {
                PlacementKind.ForkLeft or PlacementKind.ForkRight => layout.TryFork(selectedId,
                    placementKind == PlacementKind.ForkLeft, selectedWidth, selectedSurface, out error),
                PlacementKind.Merge => layout.TryMerge(selectedId, out error),
                _ => layout.TryAppend(selectedPieceId, selectedSurface, selectedWidth, PlacementExitWidth,
                    alignment, placeCheckpoint, out error)
            };
            if (!placed) { message = error; return; }

            string result = placementKind switch
            {
                PlacementKind.ForkLeft or PlacementKind.ForkRight =>
                    $"Fork placed. Now building on {BranchLabel(layout.ActiveBranchId)}.",
                PlacementKind.Merge => "Branch merged. Select another open end to continue building.",
                _ => "Piece snapped to the open end."
            };
            if (placementKind != PlacementKind.Piece && placeCheckpoint &&
                !layout.TrySetCheckpoint(layout.Route[layout.Route.Count - 1].PieceId, true, out error))
                result += " " + error;
            if (legacy && !layout.IsLegacyCheckpoints) result += " Automatic gates are now editable checkpoints.";
            placementKind = PlacementKind.Piece;
            if (selectedPieceId == InGameTrackKit.CloseId) selectedPieceId = "straight-short";
            RecordEdit(before, result);
        }

        private void RemoveLastPiece()
        {
            int lastIndex = draft.Layout.Route.Count - 1;
            foreach (InGameTrackProp prop in draft.Props)
                if (prop.RoutePiece == lastIndex)
                { message = "Remove props from the last placed road piece first."; return; }
            var before = CaptureDraft();
            if (!draft.Layout.TryRemoveLast())
            { message = "The last placed piece is still in use by a connection."; return; }
            inspectedPieceIndex = -1;
            placementKind = PlacementKind.Piece;
            RecordEdit(before, $"Removed the last placed road piece (#{lastIndex + 1}).");
        }

        private string CaptureDraft() => InGameTrackDraftStore.Snapshot(draft);

        private void RecordEdit(string before, string result)
        {
            undo.Push(before);
            redo.Clear();
            MarkEdited(result);
        }

        private void MarkEdited(string result)
        {
            dirty = true;
            diagnosticsDirty = true;
            overlapRouteCount = -1;
            confirmClose = false;
            message = result;
        }

        private void Undo() => RestoreHistory(undo, redo, "Last edit undone.");

        private void Redo() => RestoreHistory(redo, undo, "Last edit restored.");

        private void RestoreHistory(Stack<string> from, Stack<string> to, string result)
        {
            if (from.Count == 0) return;
            if (!store.TryRestoreSnapshot(from.Peek(), out InGameTrackDraft restored, out string error))
            { message = error; return; }
            to.Push(CaptureDraft());
            from.Pop();
            draft = restored;
            startLevelInput = draft.Layout.Route[0].Entry.Level.ToString();
            inspectedPieceIndex = -1;
            inspectedPropIndex = -1;
            placingProp = false;
            movingProp = false;
            placementKind = PlacementKind.Piece;
            MarkEdited(result);
        }

        private bool Save()
        {
            try { draft.Rename(nameBuffer); }
            catch (ArgumentException exception) { message = exception.Message; return false; }
            if (!store.TrySave(draft, out string error)) { message = error; return false; }
            dirty = false;
            confirmClose = false;
            message = "Draft saved locally.";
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
            SetDraft(InGameTrackDraft.Create(advanced: true));
            message = "New track draft. Choose a piece from the road palette.";
        }

        private void Load(string id)
        {
            if (dirty && !confirmClose)
            { confirmClose = true; message = "Unsaved changes. Choose the draft again to discard them."; return; }
            if (!store.TryLoad(id, out InGameTrackDraft loaded, out string error))
            { message = error; return; }
            SetDraft(loaded);
            message = "Local track draft loaded.";
        }

        private void SetDraft(InGameTrackDraft loaded)
        {
            draft = loaded;
            nameBuffer = draft.Name;
            undo.Clear();
            redo.Clear();
            inspectedPropIndex = -1;
            inspectedPieceIndex = -1;
            movingProp = false;
            placingProp = false;
            placementKind = PlacementKind.Piece;
            selectedPieceId = "straight-short";
            selectedWidth = draft.RoadWidth;
            taperExitWidth = RoadWidths[0];
            placeCheckpoint = false;
            alignment = TrackWidthAlignment.Centerline;
            startLevelInput = draft.Layout.Route[0].Entry.Level.ToString();
            pendingDeleteId = null;
            dirty = false;
            confirmClose = false;
            mapLevel = null;
            mapPan = Vector2.zero;
            mapZoom = 1f;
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
