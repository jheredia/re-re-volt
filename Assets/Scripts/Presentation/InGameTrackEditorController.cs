using System;
using System.Collections.Generic;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
using System.Text;
#endif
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
        private static readonly Color TimingSplitColor = new(1f, .82f, .41f);
        private static readonly Color RecoveryColor = new(.55f, 1f, .73f);
        private static readonly float[] RoadWidths = { 4f, 7f, 9f, 10f, 12f, 14f, 16f, 18f, 20f, 22f, 24f, 28f, 32f, InGameTrackDraft.PlazaWidth };
        private readonly Stack<string> undo = new();
        private readonly Stack<string> redo = new();
        private readonly List<(string id, string name)> saved = new();
        private readonly ClubMenuView lab = new(null);
        private string pendingDeleteId;
        private double deleteConfirmUntil;
        private RaceManager race;
        private VehicleManager vehicles;
        private LocalRacePresentation presentation;
        private Func<InGameTrackDraft, bool, bool> prepareTestDrive;
        private Action catalogChanged;
        private InGameTrackDraftStore store;
        private InGameTrackDraft draft;
        private string nameBuffer;
        private string message = "Choose a road piece to snap it to the open end.";
        private TrackRoadSurface selectedSurface;
        private string selectedPieceId = "straight-short";
        private float selectedWidth;
        private float jumpPreviewSpeedOffset;
        private TrackRoadWalls placementWalls;
        private float conveyorSpeed = InGameTrackPropKit.DefaultConveyorSpeed;
        private float sweeperRpm = InGameTrackPropKit.DefaultSweeperRpm;
        private float taperExitWidth;
        private TrackWidthAlignment alignment;
        private bool placeCheckpoint;
        private PlacementKind placementKind;
        private TrackMergeStyle mergeStyle;
        private TrackJunctionShape junctionShape;
        private int reshapingJunctionId;
        private bool junctionPreviewCached;
        private TrackPiecePlacement junctionPreviewKey;
        private TrackJunctionShape junctionPreviewShape;
        private InGameTrackDraft junctionPreviewDraft;
        private Func<int, Vector3, bool> junctionWallOpenings;
        private string junctionPreviewError;
        private bool junctionPreviewOverlap;
        private readonly List<(Vector3 start, Vector3 end)> junctionWallCuts = new();
        private string startLevelInput;
        private int selectedPropIndex;
        private bool propPickerOpen;
        private Vector2 propPickerScroll;
        private bool placingProp;
        private bool movingProp;
        private float propYaw;
        private int inspectedPropIndex = -1;
        private Vector2 paletteScroll;
        private Vector2 libraryScroll;
        private Vector2 mapPan;
        private InGameTrackOrbit orbit;
        private string orbitSocketBranchId;
        private bool orbitDirty = true;
        private bool orbitReset = true;
        private bool orbitLevelDirty = true;
        private readonly InGameTrackMapStrokes mapRoads = new();
        private readonly InGameTrackMapStrokes mapOverlay = new();
        private InGameTrackMapStrokes activeMapStrokes;
        private bool choosingImport;
#if UNITY_WEBGL && !UNITY_EDITOR
        private bool previousKeyboardCapture;
        private byte[] importBytes;

        [DllImport("__Internal")]
        private static extern void ReReVoltOpenTrackImport(int maximumBytes);

        [DllImport("__Internal")]
        private static extern int ReReVoltReadTrackImport([Out] byte[] buffer, int capacity);

        [DllImport("__Internal")]
        private static extern void ReReVoltCloseTrackImport();
#elif !UNITY_EDITOR
        private string importPath = string.Empty;
#endif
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
            LocalRacePresentation racePresentation, Func<InGameTrackDraft, bool, bool> testDriveCommand,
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
            if (choosingImport)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                PollWebImport();
#endif
                if (keyboard?.escapeKey.wasPressedThisFrame == true) CloseImport();
                return;
            }
            if (!open)
            {
                if (CanOpen && keyboard?.f9Key.wasPressedThisFrame == true) Open();
                return;
            }
            if (keyboard?.escapeKey.wasPressedThisFrame == true || keyboard?.f9Key.wasPressedThisFrame == true)
            {
                if (orbit != null && keyboard?.escapeKey.wasPressedThisFrame == true && (placingProp || movingProp))
                {
                    placingProp = movingProp = false;
                    message = "Prop edit canceled.";
                    return;
                }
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
            if (orbit != null && toolTab == ToolTab.Props && !command)
            {
                if (keyboard.qKey.wasPressedThisFrame) RotateProp(-15f);
                if (keyboard.eKey.wasPressedThisFrame) RotateProp(15f);
            }
        }

        private void LateUpdate() => orbit?.LateUpdate();

        private void OnDisable()
        {
            CloseImport();
            CloseOrbit();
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

        private void OnDestroy()
        {
            CloseOrbit();
            mapRoads.Release();
            mapOverlay.Release();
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
            CloseOrbit();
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
            try
            {
                GUI.enabled = !choosingImport;
                DrawLab();
                GUI.enabled = true;
#if !UNITY_WEBGL && !UNITY_EDITOR
                if (choosingImport) DrawImportDialog();
#endif
            }
            finally { GUI.matrix = before; GUI.enabled = true; }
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

            var viewport = new Rect(20, 62, 489, 337);
            if (orbit == null) DrawMap(viewport);
            else DrawOrbit(viewport);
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
            if (ToolButton(new Rect(x, 377, width - 72, 20), "Prepare Local Test Drive", accent: true))
                PrepareTestDrive(reversed: false);
            if (ToolButton(new Rect(x + width - 68, 377, 68, 20), "Reverse"))
                PrepareTestDrive(reversed: true);
        }

        private void SelectToolTab(ToolTab tab)
        {
            toolTab = tab;
            placingProp = movingProp = false;
            propPickerOpen = false;
        }

        private void DrawBuildTools(float x, float width)
        {
            lab.Text(new Rect(x, 113, width, 21), "ROAD PIECES", 15, Ink, true);
            if (ToolButton(new Rect(x + width - 110f, 113, 110f, 21), "Swap Selected",
                    enabled: HasInspectedPiece && inspectedPieceIndex > 0 && placementKind == PlacementKind.Piece))
                SwapSelectedRoad();
            var scroll = new Rect(x, 135, width, 79);
            Fill(scroll, Paper);
            bool selectingReplacement = HasInspectedPiece && inspectedPieceIndex > 0;
            TrackSocket end = selectingReplacement ? draft.Layout.Route[inspectedPieceIndex].Entry : draft.Layout.OpenEnd;
            bool canAutoClose = !selectingReplacement && draft.Layout.TryPreview(InGameTrackKit.CloseId, selectedSurface, out _, out _);
            int paletteCount = 0;
            foreach (TrackPieceSpec piece in InGameTrackKit.All)
                if (ShowInPalette(piece, end, canAutoClose)) paletteCount++;
            paletteScroll = GUI.BeginScrollView(scroll, paletteScroll,
                new Rect(0, 0, width - 17, paletteCount * 26f));
            int row = 0;
            foreach (TrackPieceSpec piece in InGameTrackKit.All)
            {
                if (!ShowInPalette(piece, end, canAutoClose)) continue;
                if (!ToolButton(new Rect(1, 1 + row++ * 26, width - 20, 24), PieceLabel(piece.Id),
                        placementKind == PlacementKind.Piece && selectedPieceId == piece.Id)) continue;
                selectedPieceId = piece.Id;
                jumpPreviewSpeedOffset = 0f;
                placementKind = PlacementKind.Piece;
                KeepTaperWidthsDistinct();
                message = orbit == null ? "Previewing " + PieceLabel(piece.Id) + ". Choose Place Preview on the map." :
                    "Selected " + PieceLabel(piece.Id) + ". Use Place Preview to confirm the snapped road.";
            }
            GUI.EndScrollView();

            float half = (width - 8) / 2;
            bool automaticWidth = placementKind == PlacementKind.Merge ||
                                  placementKind == PlacementKind.Piece && selectedPieceId == InGameTrackKit.CloseId;
            bool taper = placementKind == PlacementKind.Piece && selectedPieceId == InGameTrackKit.TaperId;
            bool merge = placementKind == PlacementKind.Merge;
            if (ToolButton(new Rect(x, 221, half, 26), merge ? "Surface · Auto" : "Surface · " + selectedSurface,
                    enabled: !merge))
                selectedSurface = selectedSurface == TrackRoadSurface.Conveyor ? TrackRoadSurface.Standard : (TrackRoadSurface)((int)selectedSurface + 1);
            if (ToolButton(new Rect(x + half + 8, 221, half, 26),
                    automaticWidth ? "Width · Auto" : $"{(taper ? "Entry" : "Width")} · {selectedWidth:0} m",
                    enabled: !automaticWidth))
            {
                selectedWidth = NextRoadWidth(selectedWidth);
                KeepTaperWidthsDistinct();
            }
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
            {
                taperExitWidth = NextRoadWidth(taperExitWidth);
                KeepTaperWidthsDistinct();
            }

            bool jump = placementKind == PlacementKind.Piece && InGameTrackKit.TryGet(selectedPieceId, out TrackPieceSpec road) &&
                TrackGapJump.IsJump(road);
            if (jump) DrawJumpSpeedTools(x, width);
            bool onlyStart = draft.Layout.Route.Count == 1;
            if (!taper && !jump && onlyStart && ToolButton(new Rect(x, 283, width, 26), $"Start width · {draft.RoadWidth:0} m"))
            {
                string before = CaptureDraft();
                float widthChoice = draft.RoadWidth == 7f ? 9f : draft.RoadWidth == 9f ? 12f :
                    draft.RoadWidth == 12f ? InGameTrackDraft.BoulevardWidth : draft.RoadWidth == 16f ? 24f : 7f;
                draft.SetRoadWidth(widthChoice);
                selectedWidth = widthChoice;
                KeepTaperWidthsDistinct();
                RecordEdit(before, $"Start width set to {widthChoice:0} m.");
            }
            bool canEditSurface = HasInspectedPiece && inspectedPieceIndex > 0;
            if (!taper && !jump && !onlyStart && ToolButton(new Rect(x, 283, width, 26), canEditSurface
                    ? $"Apply {selectedSurface} to #{inspectedPieceIndex + 1}"
                    : "Select road to edit surface", enabled: canEditSurface))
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
            if (ToolButton(new Rect(x, 310, half, 21), $"Walls · {WallLabel(placementWalls)}"))
                placementWalls = NextWalls(placementWalls);
            bool hasRoad = HasInspectedPiece;
            TrackPiecePlacement selectedRoad = hasRoad ? draft.Layout.Route[inspectedPieceIndex] : default;
            if (ToolButton(new Rect(x + half + 8, 310, half, 21), hasRoad
                    ? $"#{selectedRoad.PieceId} walls · {WallLabel(selectedRoad.Walls)}" : "Select road", enabled: hasRoad))
            {
                string before = CaptureDraft();
                TrackRoadWalls walls = NextWalls(selectedRoad.Walls);
                if (draft.Layout.TrySetWalls(selectedRoad.PieceId, walls))
                    RecordEdit(before, $"Piece #{selectedRoad.PieceId} walls set to {WallLabel(walls)}.");
            }
            DrawHistoryTools(x, width, 332f, 21f);
        }

        private static TrackRoadWalls NextWalls(TrackRoadWalls walls) => walls switch
        {
            TrackRoadWalls.None => TrackRoadWalls.Left,
            TrackRoadWalls.Left => TrackRoadWalls.Right,
            TrackRoadWalls.Right => TrackRoadWalls.Both,
            TrackRoadWalls.Both => TrackRoadWalls.Garden,
            TrackRoadWalls.Garden => TrackRoadWalls.Terrace,
            TrackRoadWalls.Terrace => TrackRoadWalls.Timber,
            _ => TrackRoadWalls.None
        };

        private static string WallLabel(TrackRoadWalls walls) => walls == TrackRoadWalls.None ? "Off" : walls.ToString();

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
                : "Click a road piece to select it.", 14, Ink);

            bool finish = layout.FinishPieceId != 0;
            bool checkpoint = selected && (layout.IsLegacyCheckpoints || piece.IsCheckpoint);
            if (ToolButton(new Rect(x, 181, half, 26), "Checkpoint", checkpoint, selected))
            {
                bool legacy = layout.IsLegacyCheckpoints;
                var before = CaptureDraft();
                if (!layout.TrySetCheckpoint(piece.PieceId, !checkpoint, out string error)) message = error;
                else RecordEdit(before, legacy ? "Converted automatic gates to editable checkpoints and removed this mark." :
                    checkpoint ? "Required checkpoint removed." : "Required checkpoint added.");
            }
            bool circuit = layout.RaceFormat == TrackRaceFormat.Circuit;
            if (circuit && ToolButton(new Rect(x + half + 8, 181, half, 26),
                    layout.IsClosed ? "Loop Closed" : "Close Loop", enabled: !layout.IsClosed,
                    selected: placementKind == PlacementKind.Piece && selectedPieceId == InGameTrackKit.CloseId))
            {
                SelectLoopConnector();
                message = TryPreview(out _, out string closeError) ? "Preview the connection, then choose Place Connector." : closeError;
            }
            if (!circuit && ToolButton(new Rect(x + half + 8, 181, half, 26), finish ? "Clear Finish" : "Snap to Finish",
                    finish, layout.MainRoute.Count > 1))
            {
                var before = CaptureDraft();
                string error;
                bool changed = finish ? layout.TrySetFinish(layout.FinishPieceId, out error) :
                    layout.TrySnapToFinish(out error);
                if (!changed) message = error;
                else
                {
                    SelectBranch(InGameTrackLayout.MainBranchId);
                    inspectedPieceIndex = layout.MainRoute[^1].PieceId - 1;
                    RecordEdit(before, finish ? "Point-to-point finish cleared." : "Finish snapped to the end of the main road.");
                }
            }
            if (ToolButton(new Rect(x, 213, half, 26), "Fork Left", placementKind == PlacementKind.ForkLeft, selected))
                ToggleJunctionPreview(PlacementKind.ForkLeft);
            if (ToolButton(new Rect(x + half + 8, 213, half, 26), "Fork Right", placementKind == PlacementKind.ForkRight, selected))
                ToggleJunctionPreview(PlacementKind.ForkRight);

            bool onSideBranch = layout.ActiveBranchId != InGameTrackLayout.MainBranchId &&
                                layout.TryGetOpenEnd(layout.ActiveBranchId, out _);
            if (ToolButton(new Rect(x, 245, half, 26), $"Join · {mergeStyle}", enabled: onSideBranch))
            {
                mergeStyle = (TrackMergeStyle)(((int)mergeStyle + 1) % 3);
                junctionShape = default;
                junctionPreviewCached = false;
            }
            if (ToolButton(new Rect(x + half + 8, 245, half, 26), "Merge to Selected",
                    placementKind == PlacementKind.Merge, onSideBranch && selected))
                ToggleJunctionPreview(PlacementKind.Merge);

            if (ToolButton(new Rect(x, 277, half, 26), $"Build · {BranchLabel(layout.ActiveBranchId)}",
                    enabled: layout.Branches.Count > 1)) SelectNextBranch();
            if (ToolButton(new Rect(x + half + 8, 277, half, 26), "Remove Last", enabled: layout.Route.Count > 1))
                RemoveLastPiece();
            bool selectedSplit = selected && piece.PieceId == draft.TimingSplitPieceId;
            bool canSetSplit = selected && piece.PieceId > 1 && piece.BranchId == InGameTrackLayout.MainBranchId;
            if (ToolButton(new Rect(x, 305, circuit ? half : width, 22),
                    selectedSplit ? "Remove Split" : "Set Timing Split", selectedSplit, canSetSplit))
            {
                string before = CaptureDraft();
                if (!draft.TrySetTimingSplit(selectedSplit ? 0 : piece.PieceId, out string error)) message = error;
                else RecordEdit(before, selectedSplit ? "Timing split removed." : "Shared timing split placed.");
            }
            if (circuit && ToolButton(new Rect(x + half + 8, 305, half, 22), "Snap to Finish",
                    enabled: !layout.IsClosed && layout.MainRoute.Count > 1))
            {
                SelectLoopConnector();
                PlacePreview();
            }
            DrawHistoryTools(x, width, 329f, 25f);
        }

        private void SelectLoopConnector()
        {
            if (draft.Layout.ActiveBranchId != InGameTrackLayout.MainBranchId)
                SelectBranch(InGameTrackLayout.MainBranchId);
            selectedPieceId = InGameTrackKit.CloseId;
            placementKind = PlacementKind.Piece;
            if (orbit != null) orbitSocketBranchId = InGameTrackLayout.MainBranchId;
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

        private void DrawHistoryTools(float x, float width, float y = 316f, float height = 27f)
        {
            float half = (width - 8) / 2;
            if (ToolButton(new Rect(x, y, half, height), "Undo  ·  Ctrl Z", enabled: undo.Count > 0)) Undo();
            if (ToolButton(new Rect(x + half + 8, y, half, height), "Redo  ·  Ctrl Y", enabled: redo.Count > 0)) Redo();
        }

        private static bool ShowInPalette(TrackPieceSpec piece, TrackSocket end, bool canAutoClose) =>
            !InGameTrackKit.IsWideDeckTightTurn(piece.Id) && !InGameTrackKit.IsMerge(piece.Id) &&
            (!piece.IsCurvedRamp || piece.ForwardCells >= 8) && (piece.Id switch
        {
            InGameTrackKit.StartId or "fork-left" or "fork-right" or "merge-left" or "merge-right" => false,
            InGameTrackKit.CloseId => canAutoClose,
            _ => piece.AcceptsHeading(end.Heading) && (!piece.RaisedOnly || end.Level != 0)
        });

        private void KeepTaperWidthsDistinct()
        {
            if (taperExitWidth == selectedWidth)
                taperExitWidth = NextRoadWidth(taperExitWidth);
        }

        private void SelectCompatiblePiece()
        {
            TrackSocket end = draft.Layout.OpenEnd;
            if (InGameTrackKit.TryGet(selectedPieceId, out TrackPieceSpec piece) &&
                ShowInPalette(piece, end, canAutoClose: false)) return;
            selectedPieceId = end.Heading % 2 == 0 ? "straight-short" : "diagonal-short";
            paletteScroll = Vector2.zero;
        }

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
            reshapingJunctionId = 0;
            junctionShape = default;
            junctionPreviewCached = false;
            placementKind = placementKind == kind ? PlacementKind.Piece : kind;
            if (placementKind == PlacementKind.Piece) message = "Junction preview canceled.";
            else if (kind == PlacementKind.Merge)
                message = "Preview the merge into the selected piece, then choose Place Merge.";
            else message = "Preview the fork after the selected piece, then choose Place Fork.";
        }

        private void SetRaceFormat(TrackRaceFormat format)
        {
            if (draft.Layout.RaceFormat == format) return;
            var before = CaptureDraft();
            if (!draft.Layout.TrySetRaceFormat(format, out string error)) { message = error; return; }
            placementKind = PlacementKind.Piece;
            if (format == TrackRaceFormat.PointToPoint && selectedPieceId == InGameTrackKit.CloseId)
                SelectCompatiblePiece();
            RecordEdit(before, format == TrackRaceFormat.Circuit ? "Connect the main road back to the start." :
                "Choose Snap to Finish to mark the end of the main road.");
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
            orbitSocketBranchId = null;
            reshapingJunctionId = 0;
            junctionShape = default;
            junctionPreviewCached = false;
            placementKind = PlacementKind.Piece;
            SelectCompatiblePiece();
            if (draft.Layout.TryGetOpenEnd(id, out TrackSocket end))
            {
                if (mapLevel.HasValue) SetMapLevel(end.Level);
                message = $"Building on {BranchLabel(id)} at {LevelLabel(end.Level)}.";
            }
            else message = $"{BranchLabel(id)} is connected. Select an open end to build or a road piece to fork.";
        }

        private bool HasSelectedProp => inspectedPropIndex >= 0 && inspectedPropIndex < draft.Props.Count;

        private InGameTrackPropSpec PlacementProp => movingProp ? draft.Props[inspectedPropIndex].Spec :
            InGameTrackPropKit.All[selectedPropIndex];

        private float PlacementPropSpeed => movingProp ? draft.Props[inspectedPropIndex].ConveyorSpeed : conveyorSpeed;

        private float PlacementSweeperRpm => movingProp ? draft.Props[inspectedPropIndex].SweeperRpm : sweeperRpm;

        private void DrawPropTools(float x, float width)
        {
            lab.Text(new Rect(x, 113, width, 22), "TRACKSIDE PROPS", 15, Ink, true);
            if (ToolButton(new Rect(x, 140, width, 30), "Prop · " + InGameTrackPropKit.All[selectedPropIndex].DisplayName))
                propPickerOpen = !propPickerOpen;
            if (propPickerOpen)
            {
                var view = new Rect(x, 175, width, 175);
                var items = InGameTrackPropKit.All;
                propPickerScroll = GUI.BeginScrollView(view, propPickerScroll,
                    new Rect(0f, 0f, width - 17f, items.Count * 26f));
                for (int i = 0; i < items.Count; i++)
                    if (ToolButton(new Rect(1, i * 26f, width - 20f, 24f), items[i].DisplayName, i == selectedPropIndex))
                    {
                        selectedPropIndex = i;
                        propPickerOpen = false;
                        placingProp = movingProp = false;
                    }
                GUI.EndScrollView();
                return;
            }
            if (ToolButton(new Rect(x, 176, width, 28), placingProp ?
                    PlacementProp.IsRamp ? "Placing · click ground or road" : "Placing · click a road" :
                    PlacementProp.IsPickupSpawn ? "Place Spawn" : "Place Prop", placingProp))
            {
                placingProp = !placingProp;
                movingProp = false;
                propYaw = 0f;
            }
            string propLabel = HasSelectedProp && draft.Props[inspectedPropIndex].Spec.IsPickupSpawn
                ? "Pickup Spawn" : placingProp && PlacementProp.IsConveyor
                ? $"Direction · {propYaw:0}° from road" : placingProp && PlacementProp.IsSweeper
                ? $"Start angle · {propYaw:0}° from road" : HasSelectedProp
                ? $"{draft.Props[inspectedPropIndex].Spec.DisplayName}  ·  {draft.Props[inspectedPropIndex].Yaw:0}°"
                : orbit == null ? "Click a prop on the map to select it." : "Click a prop to select it.";
            bool alignable = (placingProp || movingProp ? PlacementProp :
                HasSelectedProp ? draft.Props[inspectedPropIndex].Spec : null)?.IsConveyor == true;
            lab.Text(new Rect(x, 207, alignable ? width - 77 : width, 29), propLabel, 14, Ink, wrap: true);
            if (alignable && ToolButton(new Rect(x + width - 76, 208, 76, 26), "Align Road"))
            {
                if (placingProp || movingProp) propYaw = 0f;
                else
                {
                    InGameTrackProp anchor = draft.Props[inspectedPropIndex];
                    string before = CaptureDraft();
                    if (draft.TryMoveProp(inspectedPropIndex, anchor.RoutePiece, anchor.U, anchor.V, 0f, out string error))
                        RecordEdit(before, "Conveyor aligned with the road.");
                    else message = error;
                }
            }
            float half = (width - 8) * .5f;
            if (ToolButton(new Rect(x, 239, half, 27), movingProp ? "Moving…" : "Move Selected",
                    selected: movingProp, enabled: HasSelectedProp))
            {
                movingProp = !movingProp;
                placingProp = false;
                propYaw = draft.Props[inspectedPropIndex].Yaw;
            }
            if (ToolButton(new Rect(x + half + 8, 239, half, 27), "Remove", enabled: HasSelectedProp))
            {
                var before = CaptureDraft();
                if (draft.TryRemoveProp(inspectedPropIndex))
                {
                    inspectedPropIndex = -1;
                    movingProp = false;
                    RecordEdit(before, "Selected prop removed.");
                }
            }

            InGameTrackPropSpec selectedSpec = placingProp || movingProp ? PlacementProp :
                HasSelectedProp ? draft.Props[inspectedPropIndex].Spec : null;
            bool canRotate = selectedSpec != null && !selectedSpec.IsTeeterBridge && !selectedSpec.IsPickupSpawn;
            if (ToolButton(new Rect(x, 272, half, 27), "Rotate -15°", enabled: canRotate)) RotateProp(-15f);
            if (ToolButton(new Rect(x + half + 8, 272, half, 27), "Rotate +15°", enabled: canRotate)) RotateProp(15f);
            bool editSpeed = placingProp || !HasSelectedProp;
            InGameTrackPropSpec speedProp = editSpeed ? PlacementProp : draft.Props[inspectedPropIndex].Spec;
            if (speedProp.IsConveyor)
            {
                float speed = editSpeed ? conveyorSpeed : draft.Props[inspectedPropIndex].ConveyorSpeed;
                if (ToolButton(new Rect(x, 301, 38, 23), "−", enabled: !movingProp && speed > 0f))
                    ChangeConveyorSpeed(Mathf.Max(0f, speed - .5f), editSpeed);
                lab.Text(new Rect(x + 39, 301, width - 78, 23), $"Belt speed · {speed:0.0} m/s", 13, Ink,
                    alignment: TextAnchor.MiddleCenter);
                if (ToolButton(new Rect(x + width - 38, 301, 38, 23), "+",
                        enabled: !movingProp && speed < InGameTrackPropKit.MaximumConveyorSpeed))
                    ChangeConveyorSpeed(Mathf.Min(InGameTrackPropKit.MaximumConveyorSpeed, speed + .5f), editSpeed);
            }
            else if (speedProp.IsSweeper) DrawSweeperTools(x, width, editSpeed);
            else if ((placingProp || movingProp) && selectedSpec?.IsPickupSpawn != true)
                lab.Text(new Rect(x, 301, width, 24), $"Preview rotation  ·  {propYaw:0}°", 13, Ink);
            DrawHistoryTools(x, width, 326, 23);
            if (ToolButton(new Rect(x, 352, width, 24), draft.UseAutomaticPickups ? "Automatic pickups · On" : "Automatic pickups · Off"))
            {
                string before = CaptureDraft();
                draft.SetAutomaticPickups(!draft.UseAutomaticPickups);
                RecordEdit(before, draft.UseAutomaticPickups ? "Four automatic pickups enabled." :
                    "Only manually placed pickup spawns will be used.");
            }
        }

        private void DrawSweeperTools(float x, float width, bool forPlacement)
        {
            float rpm = forPlacement ? sweeperRpm : draft.Props[inspectedPropIndex].SweeperRpm;
            float speed = Mathf.Abs(rpm);
            float direction = Mathf.Sign(rpm);
            float speedWidth = width - 89f;
            if (ToolButton(new Rect(x, 301, 28, 23), "−", enabled: !movingProp && speed > InGameTrackPropKit.MinimumSweeperRpm))
                ChangeSweeperSpeed(direction * Mathf.Max(InGameTrackPropKit.MinimumSweeperRpm, speed - 5f), forPlacement);
            lab.Text(new Rect(x + 28, 301, speedWidth - 56, 23), $"{speed:0.#} rpm", 13, Ink,
                alignment: TextAnchor.MiddleCenter);
            if (ToolButton(new Rect(x + speedWidth - 28, 301, 28, 23), "+",
                    enabled: !movingProp && speed < InGameTrackPropKit.MaximumSweeperRpm))
                ChangeSweeperSpeed(direction * Mathf.Min(InGameTrackPropKit.MaximumSweeperRpm, speed + 5f), forPlacement);
            if (ToolButton(new Rect(x + speedWidth + 5, 301, width - speedWidth - 5, 23),
                    direction > 0f ? "Spin · CW" : "Spin · CCW", enabled: !movingProp))
                ChangeSweeperSpeed(-rpm, forPlacement);
        }

        private void ChangeSweeperSpeed(float rpm, bool forPlacement)
        {
            if (forPlacement) sweeperRpm = rpm;
            else
            {
                string before = CaptureDraft();
                if (draft.TrySetSweeperRpm(inspectedPropIndex, rpm))
                    RecordEdit(before, $"Sweeper set to {Mathf.Abs(rpm):0.#} rpm {(rpm > 0f ? "clockwise" : "counterclockwise")}.");
            }
        }

        private void ChangeConveyorSpeed(float speed, bool forPlacement)
        {
            if (forPlacement) conveyorSpeed = speed;
            else
            {
                string before = CaptureDraft();
                if (draft.TrySetConveyorSpeed(inspectedPropIndex, speed))
                    RecordEdit(before, $"Conveyor speed set to {speed:0.0} m/s.");
            }
        }

        private void RotateProp(float change)
        {
            InGameTrackPropSpec target = placingProp || movingProp ? PlacementProp :
                HasSelectedProp ? draft.Props[inspectedPropIndex].Spec : null;
            if (target?.IsTeeterBridge == true || target?.IsPickupSpawn == true) return;
            if (placingProp || movingProp)
            {
                propYaw = NormalizeYaw(propYaw + change);
                return;
            }
            if (!HasSelectedProp) return;
            InGameTrackProp prop = draft.Props[inspectedPropIndex];
            string before = CaptureDraft();
            if (draft.TryMoveProp(inspectedPropIndex, prop.RoutePiece, prop.U, prop.V,
                    NormalizeYaw(prop.Yaw + change), out string error))
                RecordEdit(before, "Prop rotated.");
            else message = error;
        }

        private static float NormalizeYaw(float value) => Mathf.Repeat(value + 180f, 360f) - 180f;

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
                draft.SetTheme(draft.ThemeId switch
                {
                    "workshop" => "patio",
                    "patio" => "courtyard",
                    "courtyard" => "market",
                    _ => "workshop"
                });
                RecordEdit(before, "Track theme changed.");
            }

            lab.Text(new Rect(x, 234, width - 106, 24), "LOCAL DRAFTS", 15, Ink, true);
            if (ToolButton(new Rect(x + width - 104, 232, 104, 25), "Import JSON")) BeginImport();
            var scroll = new Rect(x, 262, width, 88);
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
            bool paintMap = Event.current.type == EventType.Repaint;
            if (paintMap)
            {
                activeMapStrokes = mapRoads;
                mapRoads.Begin();
            }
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
                        TrackRoadSurface.Conveyor => new Color(.44f, .95f, .79f),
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
            if (showAiLine && bakedGuide != null && roadOverlaps.Count == 0 && firstPropIssue == null)
                DrawBakedGuide(bakedGuide, layout.MainRoute, centerX, centerY, scale);
            if (paintMap)
            {
                mapRoads.Draw(area);
                activeMapStrokes = mapOverlay;
                mapOverlay.Begin();
            }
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
                    DrawGate(preview, InGameTrackRuntimeBuilder.GateStation(preview, false), "CP", GateColor,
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
                if (paintMap) mapOverlay.Draw(area);
                bool jump = TrackGapJump.IsJump(preview.Spec);
                bool loop = TrackLoopGeometry.IsLoop(preview.Spec);
                Fill(new Rect(0, 0, area.width, jump || loop ? 47 : 24), Ink);
                lab.Text(new Rect(9, 0, area.width - (mainCircuit ? 105 : 18), 24),
                    $"{previewName}  ·  {ElevationLabel(preview)}  ·  {widthLabel}{checkpointLabel}", 13, Cream, true);
                if (mainCircuit)
                {
                    float gap = Vector2.Distance(landing, startPoint) / scale * InGameTrackRuntimeBuilder.CellSize;
                    lab.Text(new Rect(area.width - 94, 0, 85, 24), $"Gap · {gap:0.0} m", 12, Cream,
                        alignment: TextAnchor.MiddleRight);
                }
                if (jump || loop)
                    lab.Text(new Rect(9, 24, area.width - 18, 23), jump ? JumpPreviewLabel(preview) : LoopPreviewLabel(), 12, TimingSplitColor);
            }
            else
            {
                if (paintMap) mapOverlay.Draw(area);
            }
            activeMapStrokes = null;
            if (!hasPreview && (placementKind != PlacementKind.Piece || layout.TryGetOpenEnd(layout.ActiveBranchId, out _)))
            {
                Fill(new Rect(0, 0, area.width, 39), Ink);
                lab.Text(new Rect(9, 1, area.width - 18, 39),
                    "Preview unavailable · " + previewError, 13, Cream, true, wrap: true);
            }
            for (int propIndex = 0; propIndex < draft.Props.Count; propIndex++)
            {
                InGameTrackProp prop = draft.Props[propIndex];
                if (!PropOnMapLevel(prop)) continue;
                Vector3 world = InGameTrackRouteValidator.PropPosition(draft, prop);
                Vector2 point = new(centerX + world.x / InGameTrackRuntimeBuilder.CellSize * scale,
                    centerY - world.z / InGameTrackRuntimeBuilder.CellSize * scale);
                bool selected = propIndex == inspectedPropIndex;
                if (prop.Spec.IsPickupSpawn || prop.Spec.SignDirection != TrackSignDirection.None)
                {
                    Rect badge = new(point.x - 7f, point.y - 7f, 14f, 14f);
                    Fill(badge, selected ? TimingSplitColor : Ink);
                    lab.Text(badge, prop.Spec.IsPickupSpawn ? "P" : prop.Spec.SignMapLabel, 11, selected ? Ink : TimingSplitColor,
                        true, TextAnchor.MiddleCenter);
                    continue;
                }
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
            if (ToolButton(new Rect(panel.x + 363, toolbar, 54, 26), "Reset"))
            { mapPan = Vector2.zero; mapZoom = 1f; }
            if (ToolButton(new Rect(panel.x + 421, toolbar, 60, 26), "3D View"))
            {
                orbit = new InGameTrackOrbit();
                orbitDirty = orbitReset = orbitLevelDirty = true;
                SelectToolTab(toolTab == ToolTab.Props ? ToolTab.Props : ToolTab.Build);
                message = toolTab == ToolTab.Build ? "Click a labeled open socket to preview a road piece." :
                    "Choose a prop to place, or click an existing prop to edit it.";
            }
            float deckClearance = layout.UsesLegacyGeometry ? InGameTrackRouteValidator.MinimumDeckClearance :
                InGameTrackRouteValidator.BranchDeckClearance;
            string status = topologyIssues.Count > 0 ? topologyIssues[topologyIssueIndex] : roadOverlaps.Count > 0
                ? $"RED PIECES {roadOverlaps[0].First + 1} + {roadOverlaps[0].Second + 1} OVERLAP: " +
                  $"NEED {deckClearance:0.0} m HEIGHT GAP OR A REROUTE."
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

        private void DrawOrbit(Rect panel)
        {
            lab.Card(panel, Cream);
            float toolbar = panel.y + 8;
            int minLevel = draft.Layout.Route[0].Entry.Level, maxLevel = minLevel;
            foreach (TrackPiecePlacement piece in draft.Layout.Route)
            {
                minLevel = Math.Min(minLevel, Math.Min(piece.Entry.Level, piece.Exit.Level));
                maxLevel = Math.Max(maxLevel, Math.Max(piece.Entry.Level, piece.Exit.Level));
            }
            if (mapLevel.HasValue && (mapLevel.Value < minLevel || mapLevel.Value > maxLevel))
                SetMapLevel(Mathf.Clamp(mapLevel.Value, minLevel, maxLevel));
            string viewLabel = toolTab switch
            {
                ToolTab.Build => "3D BUILD",
                ToolTab.Route => "3D ROUTE",
                _ => "SCENERY VIEW"
            };
            lab.Text(new Rect(panel.x + 8, toolbar, 105, 26), viewLabel,
                12, Ink, true);
            if (ToolButton(new Rect(panel.x + 119, toolbar, 25, 26), "-"))
                SetMapLevel(mapLevel.HasValue && mapLevel.Value > minLevel ? mapLevel.Value - 1 :
                    mapLevel.HasValue ? null : maxLevel);
            if (ToolButton(new Rect(panel.x + 148, toolbar, 61, 26),
                    mapLevel.HasValue ? LevelLabel(mapLevel.Value) : "All", mapLevel.HasValue)) SetMapLevel(null);
            if (ToolButton(new Rect(panel.x + 213, toolbar, 25, 26), "+"))
                SetMapLevel(mapLevel.HasValue && mapLevel.Value < maxLevel ? mapLevel.Value + 1 :
                    mapLevel.HasValue ? null : minLevel);
            bool roadTools = toolTab == ToolTab.Build || toolTab == ToolTab.Route;
            bool canReshape = roadTools && HasInspectedPiece && placementKind == PlacementKind.Piece &&
                CanReshapeJunction(draft.Layout.Route[inspectedPieceIndex]);
            if (canReshape && ToolButton(new Rect(panel.x + 244, toolbar, 113, 26),
                    reshapingJunctionId == 0 ? "Adjust Junction" : "Cancel Adjust", reshapingJunctionId != 0))
            {
                TrackPiecePlacement selectedRoad = draft.Layout.Route[inspectedPieceIndex];
                reshapingJunctionId = reshapingJunctionId == 0 ? selectedRoad.PieceId : 0;
                junctionShape = reshapingJunctionId == 0 ? default : selectedRoad.Junction;
                junctionPreviewCached = false;
            }
            if (ToolButton(new Rect(panel.x + 363, toolbar, 54, 26), "Reset")) orbit.ResetView();
            if (ToolButton(new Rect(panel.x + 421, toolbar, 60, 26), "2D Map"))
            {
                CloseOrbit();
                return;
            }

            if (orbitDirty)
            {
                orbit.Rebuild(draft, orbitReset);
                orbitDirty = orbitReset = false;
                orbitLevelDirty = true;
            }
            if (orbitLevelDirty)
            {
                orbit.SetLevel(mapLevel);
                orbitLevelDirty = false;
            }
            orbit.Select(HasSelectedProp ? inspectedPropIndex : -1);

            bool junctionControls = roadTools && HasInspectedPiece && (reshapingJunctionId != 0 ||
                placementKind is PlacementKind.ForkLeft or PlacementKind.ForkRight ||
                placementKind == PlacementKind.Merge && mergeStyle == TrackMergeStyle.Road);
            var viewport = new Rect(panel.x + 8, panel.y + 42, panel.width - 16,
                panel.height - (junctionControls ? 151 : 91));
            orbit.Show(viewport.width / viewport.height);
            GUI.DrawTexture(viewport, orbit.Image);
            Border(viewport, Ink, 1);

            Event input = Event.current;
            bool inside = GUI.enabled && viewport.Contains(input.mousePosition);
            if (inside && input.type == EventType.MouseDrag && (input.button == 1 || input.button == 2))
            {
                if (input.button == 2 || input.shift) orbit.Pan(input.delta);
                else orbit.Orbit(input.delta);
                input.Use();
            }
            if (inside && input.type == EventType.ScrollWheel)
            {
                orbit.Zoom(input.delta.y);
                input.Use();
            }

            orbit.SelectRoad(roadTools && HasInspectedPiece ? inspectedPieceIndex : -1);
            if (roadTools)
            {
                DrawOrbitBuild(panel, viewport, junctionControls);
                if (inside && input.type == EventType.MouseDown && input.button == 0)
                {
                    Vector2 pick = Rect.PointToNormalized(viewport, input.mousePosition);
                    pick.y = 1f - pick.y;
                    if (orbit.PickRoad(pick, out int roadIndex, out float station, out _) &&
                        OnMapLevel(draft.Layout.Route[roadIndex], station))
                    {
                        InspectRoad(roadIndex);
                        input.Use();
                    }
                }
                return;
            }

            orbit.HideRoadPreview();
            bool editing = toolTab == ToolTab.Props && (placingProp || movingProp);
            Vector2 point = Rect.PointToNormalized(viewport, input.mousePosition);
            point.y = 1f - point.y;
            if (inside && editing && TryOrbitPropAnchor(point, out int pieceIndex, out float u, out float v))
            {
                orbit.Preview(new InGameTrackProp(PlacementProp, pieceIndex, u, v, PlacementPropYaw, PlacementPropSpeed,
                    PlacementSweeperRpm));
                if (input.type == EventType.MouseDown && input.button == 0)
                {
                    CommitPropAnchor(pieceIndex, u, v);
                    input.Use();
                }
            }
            else
            {
                orbit.HideGhost();
                if (inside && toolTab == ToolTab.Props && input.type == EventType.MouseDown && input.button == 0)
                {
                    if (editing) message = PlacementProp.IsTeeterBridge
                        ? "Choose a visible level straight with room for both bridge ramps."
                        : PlacementProp.IsRamp ? "Click the workshop floor or a visible road to anchor the ramp."
                        : "Click a visible road surface to anchor the prop.";
                    else
                    {
                        int picked = orbit.PickProp(point);
                        if (picked >= 0) SelectProp(picked);
                        else inspectedPropIndex = -1;
                    }
                    input.Use();
                }
            }

            lab.Text(new Rect(panel.x + 10, viewport.yMax + 3, panel.width - 20, 19),
                "Right-drag orbit  ·  Middle-drag pan  ·  Wheel zoom  ·  Q/E rotate", 12, Ink);
            RefreshMapDiagnostics();
            if (firstPropIssue != null)
                lab.Text(new Rect(panel.x + 10, viewport.yMax + 21, panel.width - 20, 27),
                    firstPropIssue, 12, Rust, wrap: true);
        }

        private void DrawOrbitBuild(Rect panel, Rect viewport, bool junctionControls)
        {
            orbit.HideGhost();
            if (junctionControls) DrawJunctionControls(panel, viewport.yMax + 2);
            bool hasPreview = TryOrbitRoadPreview(out TrackPiecePlacement preview, out string hint);
            bool junction = hasPreview && (InGameTrackKit.IsFork(preview.Spec.Id) || InGameTrackKit.IsMerge(preview.Spec.Id));
            if (hasPreview)
                orbit.PreviewRoad(preview, junction ? junctionPreviewDraft : null, junction ? junctionWallOpenings : null);
            else orbit.HideRoadPreview();

            var sockets = orbit.LayoutOpenSockets(viewport, mapLevel);
            if (Event.current.type == EventType.Repaint)
            {
                mapOverlay.Begin();
                if (hasPreview) DrawOrbitRoadEdges(viewport, preview);
                if (junction)
                    foreach (var cut in junctionWallCuts)
                        if (orbit.TryProject(cut.start, viewport, out Vector2 a) &&
                            orbit.TryProject(cut.end, viewport, out Vector2 b))
                            mapOverlay.Add(a - viewport.position, b - viewport.position, 4f, Orange, false, false);
                foreach (var socket in sockets)
                    mapOverlay.Add(socket.Point - viewport.position, socket.Button.center - viewport.position, 1.5f,
                        socket.BranchId == orbitSocketBranchId ? Color.cyan : Orange, true, true);
                mapOverlay.Draw(viewport);
            }
            foreach (var socket in sockets)
            {
                bool selected = socket.BranchId == orbitSocketBranchId;
                Fill(new Rect(socket.Point.x - 3f, socket.Point.y - 3f, 6f, 6f), selected ? Color.cyan : Orange);
                if (!ToolButton(socket.Button, $"{BranchLabel(socket.BranchId)} · {LevelLabel(socket.Level)}", selected))
                    continue;
                SelectOrbitSocket(socket);
            }
            Event input = Event.current;
            if (GUI.enabled && input.type == EventType.MouseDown && input.button == 0 && viewport.Contains(input.mousePosition))
            {
                int hit = -1;
                for (int i = 0; i < sockets.Count; i++)
                {
                    if ((sockets[i].Point - input.mousePosition).sqrMagnitude > 9f * 9f) continue;
                    if (hit >= 0)
                    {
                        message = "Those sockets overlap here. Choose a labeled socket or isolate a level.";
                        input.Use();
                        hit = -1;
                        break;
                    }
                    hit = i;
                }
                if (hit >= 0)
                {
                    SelectOrbitSocket(sockets[hit]);
                    input.Use();
                }
            }

            float footer = junctionControls ? viewport.yMax + 60 : viewport.yMax;
            var status = new Rect(panel.x + 10, footer + 3, panel.width - 172, 26);
            bool overlap = junction && junctionPreviewOverlap;
            lab.Text(status, !hasPreview ? hint : overlap ? "This join overlaps another road. Check its sweep and length." :
                OrbitPreviewLabel(preview), 12, overlap ? Rust : Ink, wrap: true);
            lab.Text(new Rect(panel.x + 10, footer + 27, panel.width - 172, 19),
                junction ? (junctionWallCuts.Count == 0 ? "No wall openings at this join" : "Amber marks wall openings") :
                hasPreview && TrackLoopGeometry.IsLoop(preview.Spec) ? LoopPreviewLabel() :
                hasPreview && TrackGapJump.IsJump(preview.Spec) ? JumpPreviewLabel(preview) :
                    "− / + isolate level  ·  Right-drag orbit  ·  Wheel zoom", 11, Ink);
            string confirm = reshapingJunctionId != 0 ? "Apply Junction" : PlacementLabel();
            if (ToolButton(new Rect(panel.xMax - 150, footer + 9, 142, 32), confirm,
                    enabled: hasPreview, accent: true))
            {
                if (reshapingJunctionId != 0)
                {
                    string before = CaptureDraft();
                    draft = junctionPreviewDraft;
                    reshapingJunctionId = 0;
                    junctionShape = default;
                    RecordEdit(before, "Junction updated. Connected pieces stayed snapped.");
                }
                else PlacePreview();
            }
        }

        private static bool CanReshapeJunction(TrackPiecePlacement piece) =>
            InGameTrackKit.IsFork(piece.Spec.Id) || piece.Spec.Id is "merge-left" or "merge-right";

        private void DrawJunctionControls(Rect panel, float top)
        {
            TrackPiecePlacement selected = draft.Layout.Route[inspectedPieceIndex];
            bool editing = reshapingJunctionId != 0;
            bool fork = editing ? InGameTrackKit.IsFork(selected.Spec.Id) : placementKind != PlacementKind.Merge;
            float gap = editing && !fork ? InGameTrackRuntimeBuilder.PlanLength(selected) : 44f;
            if (!editing && !fork && draft.Layout.TryGetOpenEnd(draft.Layout.ActiveBranchId, out TrackSocket open))
            {
                Vector3 chord = InGameTrackRuntimeBuilder.World(selected.Entry) - InGameTrackRuntimeBuilder.World(open);
                chord.y = 0f;
                gap = Mathf.Min(44f, chord.magnitude);
            }
            float limit = fork ? 36f : Mathf.Clamp(gap, 4f, 44f);
            float x = panel.x + 10;
            if (ToolButton(new Rect(x, top + 4, 88, 24), junctionShape.IsCustom ? "Custom" : "Standard", junctionShape.IsCustom))
            {
                float width = editing ? selected.WidthAt(.5f, draft.RoadWidth) :
                    fork ? selectedWidth : selected.EffectiveEntryWidth(draft.RoadWidth);
                junctionShape = junctionShape.IsCustom ? default :
                    new TrackJunctionShape(fork ? 31f : 0f, width, fork ? 20f : Mathf.Clamp(gap * .95f, 4f, limit));
            }
            float col = (panel.width - 120) / 3f;
            if (!junctionShape.IsCustom)
            {
                lab.Text(new Rect(x + 98, top + 4, panel.width - 120, 24),
                    "Switch to Custom to shape this junction.", 12, Ink);
                return;
            }

            float angle = Slider(0, fork ? "Fork angle" : "Sweep angle", junctionShape.Angle,
                fork ? 5f : -30f, fork ? 40f : 30f, 1f, "°");
            float widthValue = Slider(1, fork ? "Width" : "Blend width", junctionShape.Width, 3f, 12f, .25f, " m");
            float length = Slider(2, fork ? "Forward length" : "Blend length", junctionShape.Length,
                fork ? 10f : 4f, limit, .5f, " m");
            junctionShape = new TrackJunctionShape(angle, widthValue, length);

            float Slider(int column, string label, float value, float min, float max, float step, string units)
            {
                float left = x + 98 + column * col;
                lab.Text(new Rect(left, top, col - 5, 19), $"{label}  {value:0.##}{units}", 11, Ink, true);
                float chosen = GUI.HorizontalSlider(new Rect(left, top + 21, col - 12, 18), Mathf.Clamp(value, min, max), min, max);
                if (Mathf.Approximately(chosen, value)) return value;
                return Mathf.Clamp(Mathf.Round(chosen / step) * step, min, max);
            }
        }

        private void SelectOrbitSocket(InGameTrackOrbit.SocketMarker socket)
        {
            SelectBranch(socket.BranchId);
            reshapingJunctionId = 0;
            inspectedPieceIndex = -1;
            orbitSocketBranchId = socket.BranchId;
            message = $"Socket selected on {BranchLabel(socket.BranchId)} at {LevelLabel(socket.Level)}.";
        }

        private bool TryOrbitRoadPreview(out TrackPiecePlacement preview, out string hint)
        {
            InGameTrackLayout layout = draft.Layout;
            if (HasInspectedPiece && reshapingJunctionId != 0)
            {
                TrackPiecePlacement selected = layout.Route[inspectedPieceIndex];
                PrepareJunctionPreview(selected, reshapingJunctionId);
                preview = junctionPreviewDraft != null ? junctionPreviewDraft.Layout.Route[reshapingJunctionId - 1] : default;
                hint = junctionPreviewError;
                return junctionPreviewDraft != null;
            }
            if (placementKind != PlacementKind.Piece && HasInspectedPiece)
            {
                if (!TryPreview(out preview, out hint)) return false;
                PrepareJunctionPreview(preview, 0);
                if (junctionPreviewDraft != null) return true;
                hint = junctionPreviewError;
                return false;
            }
            if (placementKind == PlacementKind.Piece && orbitSocketBranchId == layout.ActiveBranchId &&
                layout.TryGetOpenEnd(orbitSocketBranchId, out TrackSocket end) &&
                (!mapLevel.HasValue || mapLevel.Value == end.Level))
                return TryPreview(out preview, out hint);
            preview = default;
            hint = "Click a labeled open socket on the deck you want to build on.";
            return false;
        }

        private void PrepareJunctionPreview(TrackPiecePlacement placement, int existingId)
        {
            if (junctionPreviewCached && junctionPreviewKey.Equals(placement) && junctionPreviewShape.Equals(junctionShape))
                return;
            junctionPreviewCached = true;
            junctionPreviewKey = placement;
            junctionPreviewShape = junctionShape;
            junctionPreviewDraft = null;
            junctionWallOpenings = null;
            junctionPreviewOverlap = false;
            junctionWallCuts.Clear();

            if (existingId != 0)
            {
                if (!store.TryReshapeJunction(draft, existingId, junctionShape, out junctionPreviewDraft, out junctionPreviewError))
                    return;
            }
            else
            {
                if (!store.TryRestoreSnapshot(CaptureDraft(), out InGameTrackDraft candidate, out junctionPreviewError))
                    return;
                int selectedId = inspectedPieceIndex + 1;
                bool placed = placementKind == PlacementKind.Merge
                    ? candidate.Layout.TryMerge(selectedId, mergeStyle, junctionShape, out junctionPreviewError)
                    : candidate.Layout.TryFork(selectedId, placementKind == PlacementKind.ForkLeft, selectedWidth,
                        selectedSurface, junctionShape, out junctionPreviewError);
                if (!placed) return;
                candidate.Layout.TrySetWalls(placement.PieceId, placementWalls);
                junctionPreviewDraft = candidate;
            }

            int junctionId = existingId == 0 ? placement.PieceId : existingId;
            foreach (var pair in InGameTrackRouteValidator.FindRoadOverlaps(junctionPreviewDraft.Layout, draft.RoadWidth))
                if (pair.First == junctionId - 1 || pair.Second == junctionId - 1)
                {
                    junctionPreviewOverlap = true;
                    break;
                }
            var oldOpenings = InGameTrackRouteValidator.FindWallOpenings(draft);
            junctionWallOpenings = InGameTrackRouteValidator.FindWallOpenings(junctionPreviewDraft);
            if (junctionWallOpenings == null) return;
            var localOpenings = InGameTrackRouteValidator.FindWallOpenings(junctionPreviewDraft, junctionId);
            foreach (TrackPiecePlacement road in junctionPreviewDraft.Layout.Route)
            {
                if (road.Walls == TrackRoadWalls.None) continue;
                if ((road.Walls & TrackRoadWalls.Left) != 0) AddCuts(road, -1f);
                if ((road.Walls & TrackRoadWalls.Right) != 0) AddCuts(road, 1f);
            }

            void AddCuts(TrackPiecePlacement road, float side)
            {
                bool[] after = InGameTrackRuntimeBuilder.WallSections(road, side, draft.RoadWidth, junctionWallOpenings);
                bool[] before = InGameTrackRuntimeBuilder.WallSections(road, side, draft.RoadWidth, oldOpenings);
                bool[] withoutOpening = InGameTrackRuntimeBuilder.WallSections(road, side, draft.RoadWidth, null);
                bool[] local = InGameTrackRuntimeBuilder.WallSections(road, side, draft.RoadWidth, localOpenings);
                for (int i = 0; i < after.Length; i++)
                    if (!after[i] && withoutOpening[i] && (before[i] || !local[i]))
                    {
                        float start = i / (float)after.Length, end = (i + 1f) / after.Length;
                        junctionWallCuts.Add((InGameTrackRuntimeBuilder.WallCenter(road, start, draft.RoadWidth, side),
                            InGameTrackRuntimeBuilder.WallCenter(road, end, draft.RoadWidth, side)));
                    }
            }
        }

        private void FollowOrbitSocketLevel()
        {
            if (orbit != null && toolTab == ToolTab.Build && mapLevel.HasValue &&
                orbitSocketBranchId == draft.Layout.ActiveBranchId &&
                draft.Layout.TryGetOpenEnd(orbitSocketBranchId, out TrackSocket end) && end.Level != mapLevel.Value)
                SetMapLevel(end.Level);
        }

        private string OrbitPreviewLabel(TrackPiecePlacement piece)
        {
            if (TrackGapJump.IsJump(piece.Spec))
            {
                TrackGapJump.Flight flight = TrackGapJump.Describe(piece);
                return $"Takeoff {flight.Takeoff.y:0.#} m → Landing {flight.Landing.y:0.#} m  ·  {WidthLabel(piece)} wide";
            }
            float from = piece.Entry.Level * InGameTrackRuntimeBuilder.LevelHeight;
            float to = piece.Exit.Level * InGameTrackRuntimeBuilder.LevelHeight;
            string meters = from == to ? $"{from:0.#} m" : $"{from:0.#} → {to:0.#} m";
            return $"{ElevationLabel(piece)} ({meters})  ·  {WidthLabel(piece)} wide" +
                (PreviewHasCheckpoint(piece) ? "  ·  Checkpoint" : string.Empty);
        }

        private void DrawJumpSpeedTools(float x, float width)
        {
            bool available = TryPreview(out TrackPiecePlacement piece, out _);
            TrackGapJump.Flight flight = available ? TrackGapJump.Describe(piece) : default;
            float speed = PreviewJumpSpeed(flight);
            if (ToolButton(new Rect(x, 283, 32, 26), "−", enabled: available && speed > 5f))
                jumpPreviewSpeedOffset = Mathf.Max(5f, speed - 2f) - flight.TargetKph;
            if (ToolButton(new Rect(x + width - 32, 283, 32, 26), "+", enabled: available && speed < 120f))
                jumpPreviewSpeedOffset = Mathf.Min(120f, speed + 2f) - flight.TargetKph;
            lab.Text(new Rect(x + 35, 283, width - 70, 26),
                available ? $"Flight · {speed:0} km/h" : "Flight speed", 14, Ink, alignment: TextAnchor.MiddleCenter);
        }

        private float PreviewJumpSpeed(TrackGapJump.Flight flight) =>
            Mathf.Clamp(flight.TargetKph + jumpPreviewSpeedOffset, 5f, 120f);

        private string JumpPreviewLabel(TrackPiecePlacement piece)
        {
            TrackGapJump.Flight flight = TrackGapJump.Describe(piece);
            return $"Gap {flight.Gap:0.#} m  ·  Est. {flight.MinimumKph:0}–{flight.MaximumKph:0} km/h  ·  Arc {PreviewJumpSpeed(flight):0}";
        }

        private static string LoopPreviewLabel() =>
            $"Minimum entry {Mathf.CeilToInt(TrackLoopGeometry.MinimumKph)} km/h  ·  Crest +{TrackLoopGeometry.Height:0.#} m";

        private void DrawOrbitRoadEdges(Rect viewport, TrackPiecePlacement piece)
        {
            Vector3 left = Edge(0f, -1), right = Edge(0f, 1);
            Stroke(left, right, Color.cyan);
            int sections = TrackLoopGeometry.IsLoop(piece.Spec) ? TrackLoopGeometry.Sections : InGameTrackRuntimeBuilder.DeckSections;
            for (int section = 1; section <= sections; section++)
            {
                float u = section / (float)sections;
                Vector3 nextLeft = Edge(u, -1), nextRight = Edge(u, 1);
                if (!TrackGapJump.IsAir(piece, (section - .5f) / sections))
                {
                    Stroke(left, nextLeft, Color.cyan);
                    Stroke(right, nextRight, Color.cyan);
                }
                if (TrackGapJump.IsJump(piece.Spec) &&
                    (section == sections / 3 || section == sections * 2 / 3))
                    Stroke(nextLeft, nextRight, TimingSplitColor);
                left = nextLeft;
                right = nextRight;
            }
            Stroke(left, right, Color.cyan);
            if (TrackGapJump.IsJump(piece.Spec))
            {
                var flight = TrackGapJump.Describe(piece);
                float speed = PreviewJumpSpeed(flight);
                Color arc = speed >= flight.MinimumKph && speed <= flight.MaximumKph ? TimingSplitColor : Rust;
                Vector3 previous = flight.Takeoff;
                const int steps = 24;
                float distance = flight.Gap + 17f;
                for (int i = 1; i <= steps; i++)
                {
                    float along = distance * i / steps;
                    Vector3 next = flight.BallisticPoint(along, speed);
                    float receiver = TrackGapJump.ReceiverHeight(piece, flight, along);
                    if (next.y < previous.y && next.y <= receiver)
                    {
                        float match = Mathf.InverseLerp(previous.y, next.y, receiver);
                        Stroke(previous, Vector3.Lerp(previous, next, match), arc);
                        break;
                    }
                    Stroke(previous, next, arc);
                    previous = next;
                }
            }

            Vector3 Edge(float u, int side) => InGameTrackRuntimeBuilder.DeckPoint(piece, u, draft.RoadWidth,
                piece.WidthAt(u, draft.RoadWidth) * .5f * side) +
                InGameTrackRuntimeBuilder.Normal(piece, u) * (InGameTrackRuntimeBuilder.RoadThickness * .5f + .02f);

            void Stroke(Vector3 a, Vector3 b, Color color)
            {
                if (orbit.TryProject(a, viewport, out Vector2 start) && orbit.TryProject(b, viewport, out Vector2 end))
                    mapOverlay.Add(start - viewport.position, end - viewport.position, 2f, color, true, true);
            }
        }

        private void CloseOrbit()
        {
            orbit?.Dispose();
            orbit = null;
            orbitSocketBranchId = null;
            reshapingJunctionId = 0;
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
            orbitLevelDirty = true;
            // A 3D move can start on one deck and finish on a different filtered deck.
            if (orbit == null || !movingProp)
            {
                inspectedPropIndex = -1;
                movingProp = false;
            }
            if (!HasInspectedPiece || OnMapLevel(draft.Layout.Route[inspectedPieceIndex])) return;
            inspectedPieceIndex = -1;
            reshapingJunctionId = 0;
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
                    DrawGate(checkpoints[i], InGameTrackRuntimeBuilder.GateStation(checkpoints[i], layout.IsLegacyCheckpoints),
                        $"CP {i + 1}", GateColor, centerX, centerY, scale);

            if (layout.RaceFormat == TrackRaceFormat.PointToPoint && layout.FinishPieceId != 0)
            {
                int finish = PieceIndex(layout.FinishPieceId);
                if (finish >= 0) DrawGate(layout.Route[finish], 1f, "FINISH", Color.white, centerX, centerY, scale);
            }
            else if (!layout.IsLegacyCheckpoints && layout.IsClosed)
                DrawGate(layout.MainRoute[layout.MainRoute.Count - 1], 1f, "LAP", Color.white, centerX, centerY, scale);

            int timing = PieceIndex(draft.TimingSplitPieceId);
            if (timing >= 0)
                DrawGate(layout.Route[timing], InGameTrackRuntimeBuilder.TimingSplitU, "SPLIT",
                    TimingSplitColor, centerX, centerY, scale, showRecovery: false);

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
            float centerX, float centerY, float scale, bool showRecovery = true)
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

            float recoveryU = InGameTrackRuntimeBuilder.RecoveryStation(piece);
            if (!showRecovery || !OnMapLevel(piece, recoveryU)) return;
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
            if (InGameTrackRouteValidator.GetTimingSplitIssue(draft) is string timingIssue)
            {
                var issues = new List<string>(topologyIssues) { timingIssue };
                topologyIssues = issues;
            }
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
                if (!PropOnMapLevel(prop)) continue;
                Vector3 world = InGameTrackRouteValidator.PropPosition(draft, prop);
                Vector2 point = new(centerX + world.x / InGameTrackRuntimeBuilder.CellSize * scale,
                    centerY - world.z / InGameTrackRuntimeBuilder.CellSize * scale);
                float distance = (point - mouse).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                selected = i;
            }
            if (selected < 0) return false;
            SelectProp(selected);
            return true;
        }

        private void SelectProp(int selected)
        {
            inspectedPropIndex = selected;
            inspectedPieceIndex = -1;
            placementKind = PlacementKind.Piece;
            InGameTrackProp chosen = draft.Props[selected];
            message = $"{chosen.Spec.DisplayName} selected on piece {chosen.RoutePiece + 1}.";

        }

        private void RefreshRoadOverlaps()
        {
            if (overlapLayout == draft.Layout && overlapRouteCount == draft.Layout.Route.Count &&
                overlapRoadWidth == draft.RoadWidth) return;
            overlapLayout = draft.Layout;
            overlapRouteCount = draft.Layout.Route.Count;
            overlapRoadWidth = draft.RoadWidth;
            roadOverlaps = InGameTrackRouteValidator.FindRoadOverlaps(draft.Layout, draft.RoadWidth);
            if (inspectedPieceIndex >= overlapRouteCount) inspectedPieceIndex = -1;
        }

        private bool IsOverlappingPiece(int index)
        {
            foreach (InGameTrackRouteValidator.RoadOverlap overlap in roadOverlaps)
                if (overlap.First == index || overlap.Second == index) return true;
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
            if (selected >= 0) InspectRoad(selected);
        }

        private void InspectRoad(int selected)
        {
            RefreshMapDiagnostics();
            inspectedPropIndex = -1;
            if (selected != inspectedPieceIndex)
            {
                if (reshapingJunctionId != 0) junctionShape = default;
                reshapingJunctionId = 0;
                junctionPreviewCached = false;
            }
            inspectedPieceIndex = selected;
            TrackPiecePlacement piece = draft.Layout.Route[selected];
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
            bool showEdges = edges || piece.Walls != TrackRoadWalls.None || piece.Spec.BankDegrees != 0f;
            if (showEdges) previousEdge = MapRoadEdge(piece, 0f, scale);
            int steps = TrackLoopGeometry.IsLoop(piece.Spec) ? 48 : TrackGapJump.IsJump(piece.Spec) ? 24 : 16;
            for (int step = 1; step <= steps; step++)
            {
                float u = step / (float)steps;
                Vector2 next = PiecePoint(piece, u, centerX, centerY, scale);
                float mid = (step - .5f) / steps;
                if (TrackGapJump.IsAir(piece, mid))
                {
                    if (edges && step % 2 != 0) DrawLine(previous, next, 2f, TimingSplitColor);
                    previous = next;
                    if (showEdges) previousEdge = MapRoadEdge(piece, u, scale);
                    continue;
                }
                float thickness = piece.WidthAt(mid, draft.RoadWidth) * scale /
                                  InGameTrackRuntimeBuilder.CellSize;
                DrawLine(previous, next, Mathf.Max(1.5f, thickness), color,
                    roundStart: step != 1, roundEnd: step != steps);
                if (showEdges)
                {
                    Vector2 nextEdge = MapRoadEdge(piece, u, scale);
                    bool left = (piece.Walls & TrackRoadWalls.Left) != 0;
                    bool right = (piece.Walls & TrackRoadWalls.Right) != 0;
                    Color wall = new(1f, .73f, .34f, color.a < .15f ? color.a : 1f);
                    float bank = InGameTrackRuntimeBuilder.BankSlope(piece, mid, draft.RoadWidth);
                    Color highEdge = new(.53f, .77f, 1f, color.a < .15f ? color.a : 1f);
                    if (left || edges || bank < -.04f)
                        DrawLine(previous - previousEdge, next - nextEdge, left ? 3f : 2f, left ? wall : bank < -.04f ? highEdge : Color.cyan);
                    if (right || edges || bank > .04f)
                        DrawLine(previous + previousEdge, next + nextEdge, right ? 3f : 2f, right ? wall : bank > .04f ? highEdge : Color.cyan);
                    if (edges && step == 1) DrawLine(previous - previousEdge, previous + previousEdge, 1f, Color.cyan);
                    if (edges && step == steps) DrawLine(next - nextEdge, next + nextEdge, 1f, Color.cyan);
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
            "corner-left-court" => "COURT RIGHT · R18",
            "corner-right-court" => "COURT LEFT · R18",
            "corner-right-square" => "SQUARE LEFT · R24",
            "restaurant" => "DINING HALL",
            "root-bed" => "GARDEN ROOTS",
            "plank-kicker" => "PLANK HOP",
            "drain-crossing" => "DRAIN SWEEP · 48 M OFFSET",
            "corner-left-boulevard" => "BOULEVARD RIGHT",
            "corner-right-boulevard" => "BOULEVARD LEFT",
            "ramp-down-right-boulevard" => "BOULEVARD DESCENT",
            "table-passage" => "UNDER THE TABLE",
            "timber-hump" => "TIMBER HUMP · 1.45 M",
            "gap-jump-canal" => "CANAL · 6 M GAP",
            "gap-jump-lock" => "LOCK · 8 M GAP",
            "straight-24m" => "STRAIGHT · 24 M",
            InGameTrackKit.TimberCrestId => "TIMBER CREST · 0.55 M",
            TrackLoopGeometry.Id => "VERTICAL LOOP",
            "gap-jump-skim" => "GAP JUMP · SKIM",
            "gap-jump-low" => "GAP JUMP · LOW",
            "gap-jump-short" => "GAP JUMP · SHORT",
            "gap-jump-medium" => "GAP JUMP · MEDIUM",
            "gap-jump-long" => "GAP JUMP · LONG",
            "gap-jump-cross-left" => "GAP JUMP · CROSS LEFT",
            "gap-jump-cross-right" => "GAP JUMP · CROSS RIGHT",
            "ramp-up-left" or "ramp-up-left-wide" => "CURVED RAMP UP · LEFT",
            "ramp-up-right" or "ramp-up-right-wide" => "CURVED RAMP UP · RIGHT",
            "ramp-down-left" or "ramp-down-left-wide" => "CURVED RAMP DOWN · LEFT",
            "ramp-down-right" or "ramp-down-right-wide" => "CURVED RAMP DOWN · RIGHT",
            "conveyor-straight" => "CONVEYOR ROAD",
            "transition-left-45" => "45° RIGHT TURN",
            "transition-right-45" => "45° LEFT TURN",
            "corner-left-tight" or "corner-left-tight-9m" or "corner-left-tight-12m" => "TIGHT RIGHT TURN",
            "corner-right-tight" or "corner-right-tight-9m" or "corner-right-tight-12m" => "TIGHT LEFT TURN",
            "corner-left-wide" => "WIDE RIGHT TURN",
            "corner-right-wide" => "WIDE LEFT TURN",
            "straight-banked-left" => "BANKED STRAIGHT LEFT",
            "straight-banked-right" => "BANKED STRAIGHT RIGHT",
            "corner-left-banked" => "BANKED RIGHT TURN",
            "corner-right-banked" => "BANKED LEFT TURN",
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
            {
                if (PlacementProp.IsRamp && (!mapLevel.HasValue || mapLevel.Value == draft.Layout.GroundLevel))
                    CommitPropAnchor(-1, (mouse.x - centerX) * InGameTrackRuntimeBuilder.CellSize / scale,
                        (centerY - mouse.y) * InGameTrackRuntimeBuilder.CellSize / scale);
                else message = "Click a surface on the selected level, or switch to ALL.";
                return;
            }
            float halfWidthPixels = route[bestPiece].WidthAt(bestU, draft.RoadWidth) * .5f * scale /
                                    InGameTrackRuntimeBuilder.CellSize;
            Vector2 heading = MapHeading(route[bestPiece], bestU);
            Vector2 right = new(-heading.y, heading.x);
            float v = Mathf.Clamp(Vector2.Dot(mouse - bestPoint, right) / halfWidthPixels, -1f, 1f);
            CommitPropAnchor(bestPiece, bestU, v);
        }

        private void CommitPropAnchor(int piece, float u, float v)
        {
            if (!TryPropAnchor(piece, ref u, ref v))
            {
                message = PlacementProp.IsTeeterBridge
                    ? "Choose a level straight with room for both bridge ramps."
                    : "Choose a road surface outside the jump gap or loop.";
                return;
            }
            bool moved = movingProp;
            var before = CaptureDraft();
            string error;
            bool success = moved
                ? draft.TryMoveProp(inspectedPropIndex, piece, u, v, PlacementPropYaw, out error)
                : draft.TryAddProp(PlacementProp.Id, piece, u, v, PlacementPropYaw, out error, conveyorSpeed, sweeperRpm);
            if (!success)
            { message = error; return; }
            if (moved) movingProp = false;
            else inspectedPropIndex = draft.Props.Count - 1;
            if (orbit != null) placingProp = false;
            RecordEdit(before, moved ? "Prop moved." : "Prop placed.");
        }

        private float PlacementPropYaw => PlacementProp.IsTeeterBridge ? 0f : propYaw;

        private bool PropOnMapLevel(InGameTrackProp prop) => prop.IsGroundMounted
            ? !mapLevel.HasValue || mapLevel.Value == draft.Layout.GroundLevel
            : OnMapLevel(draft.Layout.Route[prop.RoutePiece], prop.U);

        private bool TryOrbitPropAnchor(Vector2 point, out int piece, out float u, out float v)
        {
            if (orbit.PickRoad(point, out piece, out u, out v))
                return OnMapLevel(draft.Layout.Route[piece], u) && TryPropAnchor(piece, ref u, ref v);
            return PlacementProp.IsRamp && (!mapLevel.HasValue || mapLevel.Value == draft.Layout.GroundLevel) &&
                orbit.PickGround(point, out u, out v);
        }

        private bool TryPropAnchor(int piece, ref float u, ref float v)
        {
            if (piece == -1) return PlacementProp.IsRamp;
            TrackPiecePlacement road = draft.Layout.Route[piece];
            if (TrackLoopGeometry.IsLoop(road.Spec) || TrackGapJump.IsAir(road, u)) return false;
            if (PlacementProp.IsPickupSpawn)
            {
                if (piece == 0) return false;
                float margin = 2f * InGameTrackRouteValidator.PickupEdgeClearance / road.WidthAt(u, draft.RoadWidth);
                v = Mathf.Clamp(v, -1f + margin, 1f - margin);
                return true;
            }
            if (!PlacementProp.IsTeeterBridge) return true;
            v = 0f;
            return InGameTrackRouteValidator.TrySnapTeeterBridge(road, u, out u);
        }

        private void DrawLine(Vector2 a, Vector2 b, float thickness, Color color,
            bool roundStart = true, bool roundEnd = true) =>
            activeMapStrokes?.Add(a, b, thickness, color, roundStart, roundEnd);

        private bool TryPreview(out TrackPiecePlacement preview, out string error)
        {
            InGameTrackLayout layout = draft.Layout;
            int selectedId = HasInspectedPiece ? layout.Route[inspectedPieceIndex].PieceId : 0;
            bool valid = placementKind switch
            {
                PlacementKind.ForkLeft or PlacementKind.ForkRight => layout.TryPreviewFork(selectedId,
                    placementKind == PlacementKind.ForkLeft, selectedWidth, selectedSurface, junctionShape, out preview, out error),
                PlacementKind.Merge => layout.TryPreviewMerge(selectedId, mergeStyle, junctionShape, out preview, out error),
                _ => layout.TryPreview(selectedPieceId, selectedSurface, selectedWidth, PlacementExitWidth,
                    alignment, placeCheckpoint, out preview, out error)
            };
            if (valid && placementWalls != TrackRoadWalls.None)
                preview = preview.With(preview.Surface, preview.IsCheckpoint, placementWalls);
            return valid;
        }

        private float PlacementExitWidth => selectedPieceId == InGameTrackKit.TaperId ? taperExitWidth : selectedWidth;

        private bool PreviewHasCheckpoint(TrackPiecePlacement preview) =>
            preview.IsCheckpoint || placementKind != PlacementKind.Piece && placeCheckpoint;

        private string PlacementLabel() => placementKind switch
        {
            PlacementKind.ForkLeft or PlacementKind.ForkRight => "Place Fork",
            PlacementKind.Merge => "Place Merge",
            _ when selectedPieceId == InGameTrackKit.CloseId => "Place Connector",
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
                    placementKind == PlacementKind.ForkLeft, selectedWidth, selectedSurface, junctionShape, out error),
                PlacementKind.Merge => layout.TryMerge(selectedId, mergeStyle, junctionShape, out error),
                _ => layout.TryAppend(selectedPieceId, selectedSurface, selectedWidth, PlacementExitWidth,
                    alignment, placeCheckpoint, out error)
            };
            if (!placed) { message = error; return; }
            if (placementWalls != TrackRoadWalls.None)
                layout.TrySetWalls(layout.Route[^1].PieceId, placementWalls);

            string result = placementKind switch
            {
                PlacementKind.ForkLeft or PlacementKind.ForkRight =>
                    $"Fork placed. Now building on {BranchLabel(layout.ActiveBranchId)}.",
                PlacementKind.Merge => "Branch merged. Select another open end to continue building.",
                _ => layout.IsClosed ? "Circuit connected to the start." : "Piece snapped to the open end."
            };
            if (placementKind != PlacementKind.Piece && placeCheckpoint &&
                !layout.TrySetCheckpoint(layout.Route[layout.Route.Count - 1].PieceId, true, out error))
                result += " " + error;
            if (legacy && !layout.IsLegacyCheckpoints) result += " Automatic gates are now editable checkpoints.";
            placementKind = PlacementKind.Piece;
            junctionShape = default;
            SelectCompatiblePiece();
            RecordEdit(before, result);
            FollowOrbitSocketLevel();
        }

        private void RemoveLastPiece()
        {
            string branch = draft.Layout.ActiveBranchId;
            var before = CaptureDraft();
            if (!draft.TryRemoveBranchEnd(branch, out int removed))
            { message = "The last piece on this road is a start or still in use by a connection."; return; }
            inspectedPieceIndex = -1;
            inspectedPropIndex = -1;
            placementKind = PlacementKind.Piece;
            SelectCompatiblePiece();
            RecordEdit(before, $"Removed piece #{removed} from the end of {BranchLabel(branch)}.");
        }

        private void SwapSelectedRoad()
        {
            string before = CaptureDraft();
            if (!store.TrySwapRoad(draft, inspectedPieceIndex, selectedPieceId, taperExitWidth,
                    out InGameTrackDraft replacement, out string error))
            { message = error; return; }
            draft = replacement;
            RecordEdit(before, $"Swapped piece #{inspectedPieceIndex + 1} for {PieceLabel(selectedPieceId)}.");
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
            junctionPreviewCached = false;
            dirty = true;
            orbitDirty = true;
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
            reshapingJunctionId = 0;
            junctionShape = default;
            startLevelInput = draft.Layout.Route[0].Entry.Level.ToString();
            inspectedPieceIndex = -1;
            inspectedPropIndex = -1;
            placingProp = false;
            movingProp = false;
            placementKind = PlacementKind.Piece;
            SelectCompatiblePiece();
            MarkEdited(result);
            FollowOrbitSocketLevel();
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

        private void BeginImport()
        {
            if (dirty)
            {
                message = "Save current edits before importing a track.";
                return;
            }
#if UNITY_EDITOR
            ImportFile(UnityEditor.EditorUtility.OpenFilePanel("Import track JSON", "", "json"));
#elif UNITY_WEBGL
            previousKeyboardCapture = WebGLInput.captureAllKeyboardInput;
            WebGLInput.captureAllKeyboardInput = false;
            choosingImport = true;
            ReReVoltOpenTrackImport(InGameTrackDraftStore.MaximumFileBytes);
#else
            choosingImport = true;
            importPath = string.Empty;
#endif
        }

        private void CloseImport()
        {
            if (!choosingImport) return;
            choosingImport = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            ReReVoltCloseTrackImport();
            WebGLInput.captureAllKeyboardInput = previousKeyboardCapture;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        private void PollWebImport()
        {
            importBytes ??= new byte[InGameTrackDraftStore.MaximumFileBytes];
            int length = ReReVoltReadTrackImport(importBytes, importBytes.Length);
            if (length == -1) return;
            CloseImport();
            if (length > 0 && length <= importBytes.Length) ImportBytes(importBytes, length);
            else if (length == -2) message = "Track JSON has an invalid file size.";
            else if (length < 0) message = "Track JSON could not be read.";
        }
#else
        private void ImportFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (store.TryImportFile(path, out InGameTrackDraft imported, out string error)) OpenImportedDraft(imported);
            else message = error;
        }

#if !UNITY_EDITOR
        private void DrawImportDialog()
        {
            Fill(new Rect(0, 0, 800, 450), new Color(0f, 0f, 0f, .65f));
            var panel = new Rect(168, 153, 464, 137);
            Fill(panel, Cream);
            Border(panel, Ink, 2);
            lab.Text(new Rect(184, 165, 430, 26), "Path to the track JSON file", 16, Ink, true);
            importPath = GUI.TextField(new Rect(184, 196, 430, 24), importPath, 2048);
            if (ToolButton(new Rect(430, 240, 80, 28), "Cancel")) CloseImport();
            if (ToolButton(new Rect(518, 240, 96, 28), "Import", enabled: !string.IsNullOrWhiteSpace(importPath)))
            {
                CloseImport();
                ImportFile(importPath.Trim());
            }
        }
#endif
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
        private void ImportBytes(byte[] bytes, int length)
        {
            string json;
            try { json = new UTF8Encoding(false, true).GetString(bytes, 0, length); }
            catch (DecoderFallbackException)
            {
                message = "Track JSON must be UTF-8.";
                return;
            }
            if (store.TryImportPortableJson(json, out InGameTrackDraft imported, out string error)) OpenImportedDraft(imported);
            else message = error;
        }
#endif

        private void OpenImportedDraft(InGameTrackDraft imported)
        {
            SetDraft(imported);
            RefreshLibrary();
            catalogChanged();
            message = "Imported " + imported.Name + " into Local Drafts.";
        }

        private void PrepareTestDrive(bool reversed)
        {
            if (reversed && draft.Layout.RaceFormat != TrackRaceFormat.Circuit)
            { message = "Reverse Test Drive is available for circuits. This draft is point-to-point."; return; }
            IReadOnlyList<string> errors = InGameTrackRouteValidator.Validate(draft);
            if (errors.Count != 0) { message = errors[0]; return; }
            if (!Save()) return;
            if (!prepareTestDrive(draft, reversed))
            { message = "Could not prepare Test Drive. Return to the title and try again."; return; }
            open = false;
            CloseOrbit();
            confirmClose = false;
            if (presentation.PresentationCanvas != null) presentation.PresentationCanvas.enabled = true;
            message = reversed ? "Reverse Test Drive ready. Start the race from Setup after the track loads." :
                "Test Drive ready. Start the race from Setup after the track loads.";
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
            orbitSocketBranchId = null;
            draft = loaded;
            reshapingJunctionId = 0;
            junctionShape = default;
            junctionPreviewCached = false;
            jumpPreviewSpeedOffset = 0f;
            orbitDirty = orbitReset = true;
            nameBuffer = draft.Name;
            undo.Clear();
            redo.Clear();
            inspectedPropIndex = -1;
            inspectedPieceIndex = -1;
            movingProp = false;
            placingProp = false;
            placementKind = PlacementKind.Piece;
            selectedPieceId = "straight-short";
            paletteScroll = Vector2.zero;
            SelectCompatiblePiece();
            selectedWidth = draft.RoadWidth;
            taperExitWidth = RoadWidths[0];
            placeCheckpoint = false;
            placementWalls = TrackRoadWalls.None;
            conveyorSpeed = InGameTrackPropKit.DefaultConveyorSpeed;
            sweeperRpm = InGameTrackPropKit.DefaultSweeperRpm;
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
