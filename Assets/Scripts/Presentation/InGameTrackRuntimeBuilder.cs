using System;
using System.Collections.Generic;
using System.Linq;
using AI;
using Core;
using UnityEngine;
using Vehicle;

namespace Presentation
{
    /// <summary>Compiles a closed local layout into the same owned runtime contract as fixed tracks.</summary>
    public static class InGameTrackRuntimeBuilder
    {
        public const int DrivableLayer = PrototypeCircuitBuilder.DrivableLayer;
        public const float CellSize = InGameTrackLayout.CellSize;
        public const float LevelHeight = 3.5f;
        public const float ManualCheckpointU = .8f;
        public const float TimingSplitU = .45f;
        public const float RecoveryU = .55f;
        private const float GridClearance = .72f;
        internal const float RoadThickness = .22f;
        private static readonly float[] BridgeSupportStations = { .5f, .18f, .82f };
        internal const int DeckSections = 24;
        private const int CurvedDeckSections = 72;
        private const int TimberMaterialIndex = 9;
        private const int ClayIndex = 10, LaurelIndex = 11, LimestoneIndex = 12;

        private sealed class Runtime : ITrackRuntime
        {
            private readonly VisualStyleController style;
            private readonly Renderer[] renderers;
            private readonly Material[] materials;
            private readonly IReadOnlyList<Mesh> meshes;
            private bool disposed;

            internal Runtime(GameObject root, Transform[] grid, RaceCheckpoint[] checkpoints,
                Vector3[] pickups, VisualStyleController style, Renderer[] renderers, Material[] materials,
                IReadOnlyList<Mesh> meshes)
            {
                Root = root;
                Grid = grid;
                Checkpoints = checkpoints;
                PickupPositions = Array.AsReadOnly(pickups);
                this.style = style;
                this.renderers = renderers;
                this.materials = materials;
                this.meshes = meshes;
            }

            public GameObject Root { get; private set; }
            public Transform[] Grid { get; }
            public RaceCheckpoint[] Checkpoints { get; }
            public LayerMask DrivableMask => 1 << DrivableLayer;
            public IReadOnlyList<Vector3> PickupPositions { get; }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (style != null)
                    foreach (Renderer renderer in renderers)
                        if (renderer != null) style.UnregisterRenderer(renderer);
                foreach (Material material in materials) DestroyOwned(material);
                foreach (Mesh mesh in meshes) DestroyOwned(mesh);
                DestroyOwned(Root);
                Root = null;
            }
        }

        public static bool IsLayoutRuntime(ITrackRuntime runtime) => runtime is Runtime;

        public static ITrackRuntime Build(InGameTrackDraft draft, RaceManager race,
            Transform parent = null, VisualStyleController style = null, bool reversed = false)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            if (race == null) throw new ArgumentNullException(nameof(race));
            if (reversed && draft.Layout.RaceFormat != TrackRaceFormat.Circuit)
                throw new InvalidOperationException("Reverse Test Drive requires a circuit.");
            IReadOnlyList<string> issues = InGameTrackRouteValidator.Validate(draft);
            if (issues.Count != 0)
                throw new InvalidOperationException("Track layout is not raceable: " + string.Join("; ", issues));
            IReadOnlyList<TrackPiecePlacement> route = draft.Layout.Route;
            if (!InGameTrackRouteValidator.TryBakePassableLine(draft, out Vector3[][] racingLine))
                throw new InvalidOperationException("Track route has no continuous AI racing line.");

            Material template = Resources.Load<Material>("VehicleOpaqueMaterial");
            if (template == null)
                throw new InvalidOperationException("The player-safe opaque material template is missing.");
            GameObject root = new("LocalTrack_" + draft.LocalId);
            if (parent != null) root.transform.SetParent(parent, false);
            var renderers = new List<Renderer>();
            Material[] materials = CreatePalette(template, draft.ThemeId);
            var meshes = new List<Mesh>();
            try
            {
                BuildGround(root.transform, draft, materials[0], renderers);
                Transform roads = new GameObject("Roads").transform;
                roads.SetParent(root.transform, false);
                bool legacyGeometry = draft.Layout.UsesLegacyGeometry;
                Func<int, Vector3, bool> wallOpenings = InGameTrackRouteValidator.FindWallOpenings(draft);
                var wallJoins = FindWallJoins(draft, wallOpenings);
                for (int i = 0; i < route.Count; i++)
                {
                    GameObject road = BuildPiece(roads, route[i], i, draft.RoadWidth, legacyGeometry, materials, renderers, meshes, route,
                        wallOpenings, wallJoins);
                    ApplyCourtyardPaving(draft, route[i], road, false);
                    if (road.GetComponentInChildren<TrackConveyor>() is { } conveyor) conveyor.Bind(race);
                    if (TrackLoopGeometry.IsLoop(route[i].Spec)) road.GetComponent<TrackVerticalLoop>().Bind(race);
                }
                BuildProps(root.transform, draft, race, materials, renderers, meshes);
                Transform[] grid = BuildGrid(root.transform, route[0]);
                RaceCheckpoint[] checkpoints = BuildCheckpoints(root.transform, draft, race,
                    racingLine, materials[3], renderers, out Transform[] recovery);
                bool branchCourse = draft.Layout.Branches.Count > 1 || route.Any(piece => TrackGapJump.IsJump(piece.Spec));
                if (branchCourse || route.Any(piece => TrackLoopGeometry.IsLoop(piece.Spec))) BuildProgressGuide(root, draft);
                if (reversed)
                {
                    ReverseCircuit.Apply(root, checkpoints, grid, recovery);
                    for (int i = 0; i < checkpoints.Length; i++)
                        checkpoints[i].Configure(race, i, recovery[i], reverseDirection: true);
                    if (checkpoints.Length == 1)
                        MoveGridPastFinish(grid, checkpoints[0].GetComponent<AIBakedRacingLine>());
                }
                else if (branchCourse)
                    BakeBranchCourse(root, roads, draft, race, racingLine);
                for (int i = 0; i < grid.Length; i++)
                    CreateBox(root.transform, $"GridMark_{i + 1}", grid[i].localPosition - Vector3.up * (GridClearance - .14f),
                        grid[i].localRotation, new Vector3(1.5f, .035f, 2f), materials[3], false, 0,
                        TrackSurfaceKind.Unclassified, renderers);
                BuildTimingSplit(root.transform, draft, race, materials[3], renderers, reversed);
                Vector3[] pickups = BuildPickups(root.transform, draft, materials[4], renderers);
                Renderer[] ownedRenderers = renderers.ToArray();
                if (style != null)
                    foreach (Renderer renderer in ownedRenderers)
                        style.RegisterRenderer(renderer, false,
                            renderer.TryGetComponent(out TrackAuthoringVisual visual) && visual.PreserveSourceMaterial);
                return new Runtime(root, grid, checkpoints, pickups, style, ownedRenderers, materials, meshes);
            }
            catch
            {
                if (style != null)
                    foreach (Renderer renderer in renderers)
                        if (renderer != null) style.UnregisterRenderer(renderer);
                foreach (Material material in materials) DestroyOwned(material);
                foreach (Mesh mesh in meshes) DestroyOwned(mesh);
                DestroyOwned(root);
                throw;
            }
        }

        internal static void BuildGround(Transform parent, InGameTrackDraft draft,
            Material material, List<Renderer> renderers)
        {
            float minX = 0, maxX = 0, minZ = 0, maxZ = 0;
            foreach (TrackPiecePlacement piece in draft.Layout.Route)
            {
                minX = Mathf.Min(minX, Mathf.Min(piece.Entry.GridX, piece.Exit.GridX));
                maxX = Mathf.Max(maxX, Mathf.Max(piece.Entry.GridX, piece.Exit.GridX));
                minZ = Mathf.Min(minZ, Mathf.Min(piece.Entry.GridZ, piece.Exit.GridZ));
                maxZ = Mathf.Max(maxZ, Mathf.Max(piece.Entry.GridZ, piece.Exit.GridZ));
            }
            foreach (InGameTrackProp prop in draft.Props)
            {
                if (!prop.IsGroundMounted) continue;
                float x = prop.U / CellSize, z = prop.V / CellSize;
                minX = Mathf.Min(minX, x);
                maxX = Mathf.Max(maxX, x);
                minZ = Mathf.Min(minZ, z);
                maxZ = Mathf.Max(maxZ, z);
            }
            float width = (maxX - minX) * CellSize + 30f;
            float depth = (maxZ - minZ) * CellSize + 30f;
            var center = new Vector3((minX + maxX) * CellSize * .5f, draft.GroundHeight - .4f,
                (minZ + maxZ) * CellSize * .5f);
            CreateBox(parent, "ClubGround", center, Quaternion.identity,
                new Vector3(width, .8f, depth), material, true, draft.UsesCourtyardPaving ? DrivableLayer : 0,
                draft.UsesCourtyardPaving ? TrackSurfaceKind.CuttingMat : TrackSurfaceKind.WorkbenchWood, renderers);
        }

        internal static void ApplyCourtyardPaving(InGameTrackDraft draft, TrackPiecePlacement piece,
            GameObject road, bool keepPickingColliders)
        {
            if (!draft.UsesCourtyardPaving || piece.Surface != TrackRoadSurface.Standard ||
                piece.Entry.Level != draft.Layout.GroundLevel || piece.Exit.Level != draft.Layout.GroundLevel ||
                piece.Spec.CrestHeight != 0f || piece.Spec.BankDegrees != 0f ||
                piece.EntryBank.LeftHeight != 0f || piece.EntryBank.RightHeight != 0f ||
                piece.ExitBank.LeftHeight != 0f || piece.ExitBank.RightHeight != 0f ||
                TrackLoopGeometry.IsLoop(piece.Spec) || TrackGapJump.IsJump(piece.Spec) ||
                piece.Spec.Id is "conveyor-straight" or "merge-drop" or "merge-jump") return;

            foreach (Renderer deck in road.GetComponentsInChildren<Renderer>())
            {
                if (deck.gameObject.layer != DrivableLayer) continue;
                if (keepPickingColliders)
                {
                    // Keep the matching preview ribbon available for ray picks and selection tint.
                    deck.transform.localPosition += Vector3.up * .01f;
                    continue;
                }
                deck.enabled = false;
                deck.GetComponent<Collider>().enabled = false;
            }
        }

        public static GameObject CreateKitPiece(Transform parent, string kitId, float entryWidth, float exitWidth)
        {
            if (!InGameTrackKit.TryGet(kitId, out TrackPieceSpec spec) || kitId == InGameTrackKit.CloseId ||
                !(entryWidth >= 3f && entryWidth <= InGameTrackDraft.PlazaWidth) || !(exitWidth >= 3f && exitWidth <= InGameTrackDraft.PlazaWidth))
                throw new ArgumentException("Choose a reusable road kit piece and supported widths.", nameof(kitId));
            Material material = Resources.Load<Material>("VehicleOpaqueMaterial");
            if (material == null) throw new InvalidOperationException("The road material template is missing.");
            TrackPiecePlacement piece = KitPlacement(spec, entryWidth, exitWidth);
            var palette = Enumerable.Repeat(material, TimberMaterialIndex + 1).ToArray();
            return BuildPiece(parent, piece, 0, entryWidth, false, palette, new List<Renderer>(),
                new List<Mesh>());
        }

        public static Mesh CreateReusableBankDeck(TrackAuthoringRoadPiece road, out Hash128 revision)
        {
            if (!road || !road.TryGetBankSpec(out TrackPieceSpec spec))
                throw new ArgumentException("Choose a reusable banked road piece.", nameof(road));
            TrackBankProfile entry = default, exit = default;
            bool joinedEntry = false, joinedExit = false;
            if (road.BankBefore && road.BankBefore.BankAfter == road)
                road.BankBefore.TryGetBankJoin(road, out _, out entry, out joinedEntry);
            if (road.BankAfter && road.BankAfter.BankBefore == road)
                road.TryGetBankJoin(road.BankAfter, out exit, out _, out joinedExit);

            TrackPiecePlacement piece = KitPlacement(spec, road.EntryWidth, road.ExitWidth)
                .WithRoadSeams(entry, exit, 0f, 0f, joinedEntry, joinedExit);
            string dimensions = FormattableString.Invariant($"{spec.Id}/{road.EntryWidth:R}/{road.ExitWidth:R}");
            revision = Hash128.Compute($"bank-1/{dimensions}/{ProfileKey(entry, joinedEntry)}/{ProfileKey(exit, joinedExit)}");
            return BuildBankedDeck(piece, road.EntryWidth, World(piece.Entry),
                Quaternion.Inverse(Quaternion.LookRotation(Direction(piece.Entry.Heading), Vector3.up)));

            static string ProfileKey(TrackBankProfile profile, bool joined) => FormattableString.Invariant(
                $"{profile.LeftHeight:F4}/{profile.RightHeight:F4}/{profile.IsLinear}/{joined}");
        }

        private static TrackPiecePlacement KitPlacement(TrackPieceSpec spec, float entryWidth, float exitWidth)
        {
            var entry = new TrackSocket(0, 0, 0, spec.DiagonalOnly ? 1 : 0);
            return new TrackPiecePlacement(spec, entry, InGameTrackKit.Exit(entry, spec),
                TrackRoadSurface.Standard, 0, string.Empty, entryWidth, exitWidth);
        }

        internal static GameObject BuildPiece(Transform parent, TrackPiecePlacement piece, int index, float roadWidth,
            bool legacy, Material[] materials, List<Renderer> renderers, List<Mesh> meshes,
            IReadOnlyList<TrackPiecePlacement> route = null, Func<int, Vector3, bool> wallOpening = null,
            HashSet<(int pieceId, int side, bool entry)> wallJoins = null)
        {
            Transform root = new GameObject($"Road_{index:000}_{piece.Spec.Id}").transform;
            root.SetParent(parent, false);
            root.SetLocalPositionAndRotation(World(piece.Entry),
                Quaternion.LookRotation(Direction(piece.Entry.Heading), Vector3.up));
            Quaternion inverseRotation = Quaternion.Inverse(root.localRotation);
            Vector3 origin = root.localPosition;

            AddSocket("Entry", piece.Entry);
            AddSocket("Exit", piece.Exit);
            void AddSocket(string name, TrackSocket socket)
            {
                Transform t = new GameObject(name).transform;
                t.SetParent(root, false);
                t.SetLocalPositionAndRotation(inverseRotation * (World(socket) - origin),
                    inverseRotation * Quaternion.LookRotation(Direction(socket.Heading), Vector3.up));
            }

            Material material = piece.Surface switch
            {
                TrackRoadSurface.Slick => materials[5],
                TrackRoadSurface.HighGrip => materials[6],
                TrackRoadSurface.Conveyor => materials[7],
                _ => materials[piece.Spec.CrestHeight > 0f ? TimberMaterialIndex : 1]
            };
            TrackSurfaceKind surface = piece.Surface switch
            {
                TrackRoadSurface.Slick => TrackSurfaceKind.Metal,
                TrackRoadSurface.HighGrip => TrackSurfaceKind.Rubber,
                TrackRoadSurface.Conveyor => TrackSurfaceKind.Rubber,
                _ => piece.Spec.CrestHeight > 0f ? TrackSurfaceKind.WorkbenchWood : TrackSurfaceKind.CuttingMat
            };
            float grip = piece.Surface switch
            {
                TrackRoadSurface.Slick => .72f,
                TrackRoadSurface.HighGrip => 1.15f,
                _ => 1f
            };

            bool loop = TrackLoopGeometry.IsLoop(piece.Spec);
            bool jump = TrackGapJump.IsJump(piece.Spec);
            int sections = loop ? TrackLoopGeometry.Sections : jump || piece.Spec.IsCurvedRamp
                ? CurvedDeckSections : DeckSections;
            if (loop)
            {
                AddDeck("Deck", BuildRoadStrip("Loop Deck", origin, inverseRotation,
                    Profile, RoadThickness, normal: u => Normal(piece, u), sections: sections));
                var path = new Vector3[TrackLoopGeometry.Sections + 1];
                for (int i = 0; i < path.Length; i++)
                    path[i] = inverseRotation * (Sample(piece, i / (float)TrackLoopGeometry.Sections) - origin);
                root.gameObject.AddComponent<TrackVerticalLoop>().Configure(path, piece.EffectiveEntryWidth(roadWidth));
            }
            else if (jump)
            {
                AddDeck("Takeoff Ramp", BuildRoadStrip("Takeoff Ramp", origin, inverseRotation,
                    Profile, RoadThickness, u => u < TrackGapJump.LipU, sections: sections));
                AddDeck("Landing Ramp", BuildRoadStrip("Landing Ramp", origin, inverseRotation,
                    Profile, RoadThickness, u => u > TrackGapJump.LandingU, sections: sections));
                AddLip("Takeoff Marking", TrackGapJump.LipU - .008f);
                AddLip("Landing Marking", TrackGapJump.LandingU + .008f);
            }
            else if (legacy && piece.Entry.Level == piece.Exit.Level && piece.Surface != TrackRoadSurface.Conveyor)
            {
                int samples = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(World(piece.Entry),
                    World(piece.Exit)) / 2.5f), 3, 16);
                Vector3 previous = Sample(piece, 0f);
                for (int segment = 1; segment <= samples; segment++)
                {
                    Vector3 next = Sample(piece, segment / (float)samples);
                    Vector3 delta = next - previous;
                    if (delta.sqrMagnitude < .001f) continue;
                    Vector3 middle = (previous + next) * .5f;
                    Quaternion rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);
                    CreateBox(root, $"Road_{index:000}_{segment:00}", inverseRotation * (middle - origin),
                        inverseRotation * rotation, new Vector3(roadWidth, RoadThickness, delta.magnitude + .9f),
                        material, true, DrivableLayer, surface, renderers, grip);
                    previous = next;
                }
            }
            else AddDeck("Deck", BuildDeck(piece, roadWidth, origin, inverseRotation));

            (Vector3 center, Vector3 side) Profile(float u) =>
                (Sample(piece, u), Right(piece, u) * (piece.WidthAt(u, roadWidth) * .5f));

            if (piece.Spec.Id == "restaurant")
            {
                float half = piece.WidthAt(.5f, roadWidth) * .5f;
                int barrier = LayerMask.NameToLayer("TrackBarrier");
                void Part(string name, float x, float y, float z, float w, float h, float d, int paint) =>
                    CreateBox(root, name, new Vector3(x, y, z), Quaternion.identity, new Vector3(w, h, d),
                        materials[paint], true, barrier, TrackSurfaceKind.Unclassified, renderers);
                Part("Dining room ceiling", 0, 10, 21, 2 * half + 2, .55f, 42, TimberMaterialIndex);
                for (int side = -1; side <= 1; side += 2)
                {
                    Part("Paneled wall", side * (half + .5f), 5, 21, 1, 10, 42, ClayIndex);
                    Part("Door lintel", 0, 8, 21 + side * 20.6f, 2 * half, 3.5f, .8f, TimberMaterialIndex);
                    float x = side * (half - .65f);
                    float z = 21 + side * 9;
                    Part("Dining table", x, 4.6f, z, 4, .34f, 7, TimberMaterialIndex);
                    for (int leg = -1; leg <= 1; leg += 2)
                        Part("Table support", x - side * .55f, 2.34f, z + leg * 2.8f, .48f, 4.5f, .48f, TimberMaterialIndex);
                }
            }
            if (piece.Spec.Id == "table-passage")
            {
                // The opening stays clear between the four solid legs, including at chassis height.
                float span = Mathf.Max(4f, piece.WidthAt(.5f, roadWidth) * .89f);
                void Timber(string label, Vector3 at, Vector3 size) =>
                    CreateBox(root, label, at, Quaternion.identity, size, materials[TimberMaterialIndex],
                        true, LayerMask.NameToLayer("TrackBarrier"), TrackSurfaceKind.Unclassified, renderers);
                Timber("Dining top", new Vector3(0, 5.45f, 12), new Vector3(span + 1.6f, .38f, 8));
                for (int side = -1; side <= 1; side += 2)
                {
                    Timber("Apron", new Vector3(0, 5, 12 + side * 3), new Vector3(span, .52f, .4f));
                    for (int end = -1; end <= 1; end += 2)
                        Timber("Trestle", new Vector3(side * span / 2, 2.68f, 12 + end * 3),
                            new Vector3(.54f, 5.16f, .54f));
                }
            }

            void AddLip(string name, float u)
            {
                Vector3 at = Sample(piece, u) + Vector3.up * (RoadThickness * .5f + .025f);
                Quaternion facing = Quaternion.LookRotation(Tangent(piece, u));
                CreateBox(root, name, inverseRotation * (at - origin), inverseRotation * facing,
                    new Vector3(piece.WidthAt(u, roadWidth) * .94f, .018f, .16f),
                    materials[8], false, 0, TrackSurfaceKind.Unclassified, renderers);
            }

            void AddDeck(string name, Mesh mesh)
            {
                meshes.Add(mesh);
                GameObject deck = new(name) { layer = DrivableLayer };
                deck.transform.SetParent(root, false);
                deck.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = deck.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderers.Add(renderer);
                deck.AddComponent<MeshCollider>().sharedMesh = mesh;
                deck.AddComponent<TrackSurfaceMarker>().Configure(surface);
                if (!Mathf.Approximately(grip, 1f)) deck.AddComponent<RoadGripSurface>().Configure(grip);
            }

            if (piece.Entry.Level > 0 && piece.Spec.Id.StartsWith("bridge-", StringComparison.Ordinal))
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    foreach (float u in BridgeSupportStations)
                    {
                        Vector3 support = Sample(piece, u) + Right(piece, u) *
                            (piece.WidthAt(u, roadWidth) * .5f + .35f) * sign;
                        if (!InGameTrackRouteValidator.BridgeSupportFits(route, index, support, roadWidth)) continue;
                        float height = support.y;
                        support.y = height * .5f - .08f;
                        CreateBox(root, $"BridgeSupport_{index:000}_{sign}", inverseRotation * (support - origin),
                            inverseRotation, new Vector3(.45f, height, .45f), materials[2], true, 0,
                            TrackSurfaceKind.Metal, renderers);
                        break;
                    }
                }
            }
            if ((piece.Walls & TrackRoadWalls.Left) != 0) AddWall(-1, "Wall Left");
            if ((piece.Walls & TrackRoadWalls.Right) != 0) AddWall(1, "Wall Right");
            if (piece.Surface == TrackRoadSurface.Conveyor)
                BuildConveyorSurface(root, piece, roadWidth, origin, inverseRotation, materials, renderers);
            else if (piece.Spec.Id == "conveyor-straight")
            {
                float length = Vector3.Distance(World(piece.Entry), World(piece.Exit));
                float width = piece.WidthAt(.5f, roadWidth);
                BuildConveyor(root, InGameTrackPropKit.DefaultConveyorSpeed, inverseRotation * (Sample(piece, .5f) - origin),
                    Quaternion.identity, materials, renderers, width, length);
            }
            return root.gameObject;

            void AddWall(int side, string name)
            {
                bool[] wallSections = WallSections(piece, side, roadWidth, wallOpening);
                if (!loop && piece.Walls is TrackRoadWalls.Garden or TrackRoadWalls.Terrace or TrackRoadWalls.Timber)
                {
                    AddScenicEdge(side, wallSections);
                    return;
                }
                Mesh mesh = BuildRoadStrip(name, origin, inverseRotation, u =>
                    (WallCenter(piece, u, roadWidth, side), Right(piece, u) * (WallThickness * .5f)),
                    WallHeight, u => wallSections[Mathf.FloorToInt(u * sections)],
                    loop ? u => Normal(piece, u) : null, sections,
                    capEntry: wallJoins?.Contains((piece.PieceId, side, true)) != true,
                    capExit: wallJoins?.Contains((piece.PieceId, side, false)) != true);
                if (mesh == null) return;
                meshes.Add(mesh);
                var wall = new GameObject(name) { layer = LayerMask.NameToLayer("TrackBarrier") };
                wall.transform.SetParent(root, false);
                wall.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = wall.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[2];
                renderers.Add(renderer);
                wall.AddComponent<MeshCollider>().sharedMesh = mesh;
            }

            // Keep a smooth inner face at the same position as the standard barrier.
            // All decoration grows outwards, including through variable-width tapers.
            void AddScenicEdge(int side, bool[] visible)
            {
                bool timber = piece.Walls == TrackRoadWalls.Timber;
                bool planted = piece.Walls == TrackRoadWalls.Garden;
                bool junction = piece.Junction.IsCustom;
                float depth = timber || junction ? .32f : planted ? 1.18f : .83f;
                float height = timber ? 3.65f : planted ? 1.5f : .84f;
                string suffix = side < 0 ? " Left" : " Right";
                bool start = wallJoins?.Contains((piece.PieceId, side, true)) != true;
                bool end = wallJoins?.Contains((piece.PieceId, side, false)) != true;

                Mesh Strip(string label, float bottom, float thickness, float breadth, bool solid = false)
                {
                    Mesh strip = BuildRoadStrip(label + suffix, origin, inverseRotation, u =>
                    {
                        Vector3 right = Right(piece, u);
                        float lateral = side * (piece.WidthAt(u, roadWidth) * .5f + (depth - WallThickness) * .5f);
                        Vector3 point = DeckPoint(piece, u, roadWidth, lateral);
                        return (point + Vector3.up * (bottom + thickness * .5f), right * (breadth * .5f));
                    }, thickness, u => visible[Mathf.FloorToInt(u * sections)], sections: sections,
                        capEntry: !solid || start, capExit: !solid || end);
                    if (strip != null) meshes.Add(strip);
                    return strip;
                }

                void Render(Transform parent, Mesh strip, int index)
                {
                    parent.gameObject.AddComponent<MeshFilter>().sharedMesh = strip;
                    var renderer = parent.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = materials[index];
                    renderers.Add(renderer);
                }

                Mesh face = Strip("Boundary", 0f, height, depth, true);
                if (face == null) return;
                var edge = new GameObject((timber ? "Bridge rail" : planted ? "Laurel bed" : "Stone bench") + suffix);
                edge.layer = LayerMask.NameToLayer("TrackBarrier");
                edge.transform.SetParent(root, false);
                edge.AddComponent<MeshCollider>().sharedMesh = face;

                void Detail(string label, float bottom, float thickness, float breadth, int materialIndex)
                {
                    Transform part = new GameObject(label).transform;
                    part.SetParent(edge.transform, false);
                    Render(part, Strip(label, bottom, thickness, breadth), materialIndex);
                }

                if (timber)
                {
                    // Open slats share one full-height collision plane so a flying car
                    // cannot catch a beam end or escape between the beams.
                    Detail("Kickboard", 0f, .82f, depth, TimberMaterialIndex);
                    Detail("Middle rail", 1.78f, .26f, depth, TimberMaterialIndex);
                    Detail("Handrail", height - .27f, .27f, depth, TimberMaterialIndex);
                }
                else if (planted)
                {
                    Render(edge.transform, Strip("Trough", 0f, .68f, depth), ClayIndex);
                    Detail("Laurel", .66f, height - .66f, depth * .94f, LaurelIndex);
                }
                else
                {
                    Render(edge.transform, face, LimestoneIndex);
                }
            }
        }

        private const float WallThickness = .18f;
        private const float WallHeight = .55f;

        internal static HashSet<(int pieceId, int side, bool entry)> FindWallJoins(InGameTrackDraft draft,
            Func<int, Vector3, bool> wallOpening)
        {
            var joins = new HashSet<(int pieceId, int side, bool entry)>();
            foreach (TrackBranch branch in draft.Layout.Branches)
            {
                IReadOnlyList<TrackPiecePlacement> road = branch.Road;
                for (int i = 1; i < road.Count; i++) JoinWalls(road[i - 1], road[i]);
                if (branch.Id == InGameTrackLayout.MainBranchId && draft.Layout.IsClosed)
                    JoinWalls(road[^1], road[0]);
            }
            return joins;

            void JoinWalls(TrackPiecePlacement before, TrackPiecePlacement after)
            {
                TrackRoadWalls common = before.Walls & after.Walls;
                if (common == TrackRoadWalls.None) return;
                if (!Coincides(Right(before, 1f), Right(after, 0f)) ||
                    !Coincides(Normal(before, 1f), Normal(after, 0f))) return;
                JoinSide(TrackRoadWalls.Left, -1);
                JoinSide(TrackRoadWalls.Right, 1);

                void JoinSide(TrackRoadWalls wall, int side)
                {
                    if ((common & wall) == 0 || !Coincides(WallCenter(before, 1f, draft.RoadWidth, side),
                        WallCenter(after, 0f, draft.RoadWidth, side))) return;
                    if (wallOpening != null && (!WallSections(before, side, draft.RoadWidth, wallOpening)[^1] ||
                        !WallSections(after, side, draft.RoadWidth, wallOpening)[0])) return;

                    // Coincident end faces can catch a chassis already sliding against the wall.
                    joins.Add((before.PieceId, side, false));
                    joins.Add((after.PieceId, side, true));
                }
            }

            static bool Coincides(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= .001f * .001f;
        }

        internal static Vector3 WallCenter(TrackPiecePlacement piece, float u, float width, float side) =>
            DeckPoint(piece, u, width, side * piece.WidthAt(u, width) * .5f) +
            Normal(piece, u) * (RoadThickness * .5f + WallHeight * .5f);

        internal static bool[] WallSections(TrackPiecePlacement piece, float side, float width,
            Func<int, Vector3, bool> wallOpening)
        {
            bool loop = TrackLoopGeometry.IsLoop(piece.Spec), jump = TrackGapJump.IsJump(piece.Spec);
            int count = loop ? TrackLoopGeometry.Sections : jump || piece.Spec.IsCurvedRamp
                ? CurvedDeckSections : DeckSections;
            var sections = new bool[count];
            bool openedAtJunction = false;
            for (int index = 0; index < count; index++)
            {
                float u = (index + .5f) / count;
                if (piece.Walls != TrackRoadWalls.Timber && TrackGapJump.IsAir(piece, u)) continue;
                Vector3 edge = DeckPoint(piece, u, width, side * piece.WidthAt(u, width) * .5f) +
                    Right(piece, u) * (side * WallThickness);
                bool open = wallOpening?.Invoke(piece.PieceId, edge) == true;
                openedAtJunction |= open;
                sections[index] = !open;
            }
            if (openedAtJunction && !jump && !loop) TrimShortWallRuns(sections, piece, side, width);
            return sections;
        }

        // Remove isolated curb fragments left inside the shared throat of a junction.
        private static void TrimShortWallRuns(bool[] sections, TrackPiecePlacement piece, float side, float width)
        {
            // A shallow custom fork can briefly leave its neighbor's wall footprint, then
            // cross back into it. A detached curb there can sit in the incoming traffic lane.
            float minimumWallRun = piece.Junction.IsCustom && InGameTrackKit.IsFork(piece.Spec.Id) ? 4f : 2f;
            int index = 0;
            while (index < sections.Length)
            {
                if (!sections[index]) { index++; continue; }
                int start = index;
                float length = 0f;
                Vector3 previous = WallCenter(piece, index / (float)sections.Length, width, side);
                while (index < sections.Length && sections[index])
                {
                    Vector3 next = WallCenter(piece, ++index / (float)sections.Length, width, side);
                    length += Vector3.Distance(previous, next);
                    previous = next;
                }
                if (length < minimumWallRun) Array.Fill(sections, false, start, index - start);
            }
        }

        private static Mesh BuildDeck(TrackPiecePlacement piece, float roadWidth, Vector3 origin,
            Quaternion inverseRotation) => piece.Spec.BankDegrees == 0f && !piece.Spec.IsCurvedRamp
            ? BuildRoadStrip($"RoadDeck_{piece.PieceId}", origin, inverseRotation, u =>
                (Sample(piece, u), Right(piece, u) * (piece.WidthAt(u, roadWidth) * .5f)), RoadThickness,
                capEntry: !piece.JoinedEntry, capExit: !piece.JoinedExit)
            : BuildBankedDeck(piece, roadWidth, origin, inverseRotation);

        private static Mesh BuildBankedDeck(TrackPiecePlacement piece, float roadWidth, Vector3 origin,
            Quaternion inverseRotation)
        {
            const int lanes = 8;
            const int rowSize = lanes + 1;
            int sections = piece.Spec.IsCurvedRamp ? CurvedDeckSections : DeckSections;
            int surfaceSize = (sections + 1) * rowSize;
            var vertices = new Vector3[surfaceSize * 2];
            var triangles = new List<int>();
            Vector3 halfThickness = Vector3.up * (RoadThickness * .5f);
            for (int row = 0; row <= sections; row++)
            {
                float u = row / (float)sections;
                float width = piece.WidthAt(u, roadWidth);
                Vector3 center = Sample(piece, u);
                Vector3 side = Right(piece, u);
                int first = row * rowSize;
                for (int column = 0; column <= lanes; column++)
                {
                    float lateral = width * (column / (float)lanes - .5f);
                    Vector3 point = center + side * lateral + Vector3.up * BankHeight(piece, u, roadWidth, lateral) - origin;
                    int index = first + column;
                    vertices[index] = inverseRotation * (point + halfThickness);
                    vertices[index + surfaceSize] = inverseRotation * (point - halfThickness);
                    if (column == lanes) continue;
                    if (row < sections)
                    {
                        Quad(index, index + rowSize, index + 1, index + rowSize + 1);
                        int underside = index + surfaceSize;
                        Quad(underside, underside + 1, underside + rowSize, underside + rowSize + 1);
                    }
                    if (row == 0 && !piece.JoinedEntry) Quad(index, index + 1, index + surfaceSize, index + 1 + surfaceSize);
                    if (row == sections && !piece.JoinedExit) Quad(index, index + surfaceSize, index + 1, index + 1 + surfaceSize);
                }
                if (row == sections) continue;
                int last = first + lanes;
                Quad(first + surfaceSize, first + rowSize + surfaceSize, first, first + rowSize);
                Quad(last, last + rowSize, last + surfaceSize, last + rowSize + surfaceSize);
            }
            var mesh = new Mesh { name = $"RoadDeck_{piece.PieceId}", vertices = vertices };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;

            void Quad(int a, int b, int c, int d)
            {
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
                triangles.Add(c);
                triangles.Add(b);
                triangles.Add(d);
            }
        }

        private static Mesh BuildRoadStrip(string name, Vector3 origin, Quaternion inverseRotation,
            Func<float, (Vector3 center, Vector3 side)> profile, float height, Func<float, bool> include = null,
            Func<float, Vector3> normal = null, int sections = DeckSections, bool capEntry = true, bool capExit = true)
        {
            var vertices = new Vector3[(sections + 1) * 4];
            var triangles = new List<int>(sections * 24 + 12);
            var covered = new bool[sections];
            for (int section = 0; section < sections; section++)
                covered[section] = include?.Invoke((section + .5f) / sections) ?? true;
            for (int section = 0; section <= sections; section++)
            {
                (Vector3 center, Vector3 side) = profile(section / (float)sections);
                center -= origin;
                Vector3 halfDeck = (normal?.Invoke(section / (float)sections) ?? Vector3.up) * (height * .5f);
                int vertex = section * 4;
                vertices[vertex] = inverseRotation * (center - side + halfDeck);
                vertices[vertex + 1] = inverseRotation * (center + side + halfDeck);
                vertices[vertex + 2] = inverseRotation * (center + side - halfDeck);
                vertices[vertex + 3] = inverseRotation * (center - side - halfDeck);
                bool starts = section < sections && covered[section];
                bool ends = section > 0 && covered[section - 1];
                if (starts && !ends && (section != 0 || capEntry))
                    triangles.AddRange(new[] { vertex, vertex + 1, vertex + 2, vertex, vertex + 2, vertex + 3 });
                if (ends && !starts && (section != sections || capExit))
                    triangles.AddRange(new[] { vertex, vertex + 2, vertex + 1, vertex, vertex + 3, vertex + 2 });
                if (!starts) continue;
                for (int face = 0; face < 4; face++)
                {
                    int from = vertex + face;
                    int to = vertex + (face + 1) % 4;
                    triangles.Add(from);
                    triangles.Add(from + 4);
                    triangles.Add(to);
                    triangles.Add(to);
                    triangles.Add(from + 4);
                    triangles.Add(to + 4);
                }
            }
            if (triangles.Count == 0) return null;
            var mesh = new Mesh { name = name, vertices = vertices };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Transform[] BuildGrid(Transform parent, TrackPiecePlacement start)
        {
            var grid = new Transform[4];
            Vector3 forward = Horizontal(Tangent(start, .7f)).normalized;
            Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
            Vector3 right = rotation * Vector3.right;
            for (int i = 0; i < grid.Length; i++)
            {
                float t = i < 2 ? .72f : .42f;
                float lateral = i % 2 == 0 ? -1.35f : 1.35f;
                Vector3 roadPoint = Sample(start, t) + right * lateral;
                var anchor = new GameObject($"Grid_{i + 1}");
                anchor.transform.SetParent(parent, false);
                anchor.transform.SetLocalPositionAndRotation(roadPoint + Vector3.up * GridClearance, rotation);
                grid[i] = anchor.transform;
            }
            return grid;
        }

        private static void MoveGridPastFinish(Transform[] grid, AIBakedRacingLine line)
        {
            // On a finish-only circuit, crossing the line from the grid would count as a lap.
            // Stage on the outgoing road in single file to fit narrower joins.
            for (int i = 0; i < grid.Length; i++)
            {
                float distance = 2.5f + 3f * (grid.Length - 1 - i);
                Vector3 road = line.PointAlong(distance);
                Vector3 heading = Horizontal(line.PointAlong(distance + .5f) - road);
                grid[i].SetPositionAndRotation(road + Vector3.up * GridClearance,
                    Quaternion.LookRotation(heading, Vector3.up));
            }
        }

        private static void BuildProgressGuide(GameObject root, InGameTrackDraft draft)
        {
            InGameTrackLayout layout = draft.Layout;
            List<int>[] links = layout.BuildLinks();
            var roads = new TrackProgressGuide.Road[layout.Route.Count];
            for (int i = 0; i < roads.Length; i++)
            {
                TrackPiecePlacement piece = layout.Route[i];
                bool vertical = TrackLoopGeometry.IsLoop(piece.Spec);
                var center = new Vector3[(vertical ? TrackLoopGeometry.Sections : DeckSections) + 1];
                for (int sample = 0; sample < center.Length; sample++)
                    center[sample] = DeckCenter(piece, sample / (float)(center.Length - 1), draft.RoadWidth);
                roads[i] = new TrackProgressGuide.Road(center, piece.EffectiveEntryWidth(draft.RoadWidth),
                    piece.EffectiveExitWidth(draft.RoadWidth), links[piece.PieceId].ToArray(), piece.Spec.BankDegrees, vertical,
                    InGameTrackKit.IsMerge(piece.Spec.Id) ? piece.Junction.Width : 0f);
            }
            IReadOnlyList<TrackPiecePlacement> required = layout.CheckpointPieces;
            var gates = new TrackProgressGuide.Gate[layout.CheckpointCount];
            for (int i = 0; i < required.Count; i++)
                gates[i] = new TrackProgressGuide.Gate(required[i].PieceId, GateStation(required[i], layout.IsLegacyCheckpoints));
            gates[^1] = new TrackProgressGuide.Gate(layout.MainRoute[^1].PieceId, 1f);
            var guide = root.AddComponent<TrackProgressGuide>();
            guide.Configure(roads, gates);
            if (!guide.TryPrepare(gates.Length))
                throw new InvalidOperationException("The branched road progress guide could not be built.");
        }

        private static void BakeBranchCourse(GameObject root, Transform roadObjects, InGameTrackDraft draft, RaceManager race, Vector3[][] mainLine)
        {
            InGameTrackLayout layout = draft.Layout;
            List<int>[] links = layout.BuildLinks();
            var roads = new AIBranchCourse.Road[layout.Route.Count];
            var jumps = new List<AIBranchCourse.Jump>();
            foreach (TrackBranch branch in layout.Branches)
            {
                Vector3[][] line = mainLine;
                if (branch.Id != InGameTrackLayout.MainBranchId &&
                    !InGameTrackRouteValidator.TryBakeBranchLine(draft, branch, out line, out _))
                    continue;

                float width = branch.Road.Min(piece => Mathf.Min(piece.WidthAt(0f, draft.RoadWidth),
                    piece.WidthAt(.5f, draft.RoadWidth), piece.WidthAt(1f, draft.RoadWidth)));
                float narrowness = 1f - Mathf.InverseLerp(3f, 9f, width);
                int low = branch.Road.Min(piece => Mathf.Min(piece.Entry.Level, piece.Exit.Level));
                int high = branch.Road.Max(piece => Mathf.Max(piece.Entry.Level, piece.Exit.Level));
                float elevationRisk = Mathf.Clamp01((high - low) * .35f);
                float risk = Mathf.Clamp01(narrowness * .8f + elevationRisk * .45f);
                float comfortableKph = Mathf.Lerp(54f, 27f, risk);
                bool firstJump = branch.Id != InGameTrackLayout.MainBranchId;
                for (int i = 0; i < branch.Road.Count; i++)
                {
                    TrackPiecePlacement piece = branch.Road[i];
                    int id = piece.PieceId;
                    int preferred = i + 1 < branch.Road.Count ? branch.Road[i + 1].PieceId : branch.MergePieceId;
                    Vector3[] points = line[i];
                    if (TrackGapJump.IsJump(piece.Spec))
                    {
                        points = new Vector3[DeckSections + 1];
                        for (int sample = 0; sample < points.Length; sample++)
                            points[sample] = Sample(piece, sample / (float)DeckSections);
                        TrackGapJump.Flight flight = TrackGapJump.Describe(piece);
                        Transform takeoff = JumpMarker($"Takeoff_{id:000}", flight.Takeoff,
                            Quaternion.LookRotation(flight.Direction + Vector3.up * flight.Slope));
                        Transform landing = JumpMarker($"Landing_{id:000}", flight.Landing,
                            Quaternion.LookRotation(Tangent(piece, TrackGapJump.LandingU)));
                        Quaternion travel = Quaternion.LookRotation(flight.Direction);
                        Transform arm = JumpMarker($"JumpApproach_{id:000}",
                            flight.Takeoff - flight.Direction * .9f + Vector3.up * .65f, travel);
                        var trigger = arm.gameObject.AddComponent<BoxCollider>();
                        trigger.isTrigger = true;
                        trigger.size = new Vector3(piece.WidthAt(TrackGapJump.LipU, draft.RoadWidth), 1.65f, 2.2f);
                        var recovery = arm.gameObject.AddComponent<TrackJumpRecovery>();
                        Collider[] runout = ReceivingRoads(id);
                        recovery.Configure(takeoff, landing, runout);
                        recovery.Bind(race);
                        jumps.Add(new AIBranchCourse.Jump(firstJump ? branch.Road[0].PieceId : 0, id,
                            takeoff, landing, Mathf.Max(20f, flight.MinimumKph - 12f), flight.TargetKph, linkedRamps: true,
                            receivingRoads: runout));
                        firstJump = false;
                    }
                    roads[id - 1] = new AIBranchCourse.Road(branch.Id, points, preferred, links[id].ToArray(),
                        risk, comfortableKph, TrackLoopGeometry.IsLoop(piece.Spec));
                }
            }

            IReadOnlyList<TrackPiecePlacement> required = layout.CheckpointPieces;
            var gates = new AIBranchCourse.Gate[layout.CheckpointCount];
            for (int i = 0; i < required.Count; i++)
                gates[i] = new AIBranchCourse.Gate(required[i].PieceId, GateStation(required[i], layout.IsLegacyCheckpoints));
            gates[^1] = new AIBranchCourse.Gate(layout.MainRoute[^1].PieceId, 1f);
            var course = root.AddComponent<AIBranchCourse>();
            course.Configure(roads, gates);
            course.ConfigureJumps(jumps.ToArray());

            Collider[] ReceivingRoads(int id)
            {
                var result = new List<Collider>();
                Transform landing = roadObjects.GetChild(id - 1).Find("Landing Ramp");
                if (landing != null) result.Add(landing.GetComponent<Collider>());
                var visited = new HashSet<int> { id };
                var pending = new Queue<(int id, int depth)>();
                pending.Enqueue((id, 0));
                while (pending.Count > 0)
                {
                    var (from, depth) = pending.Dequeue();
                    if (depth >= 3) continue;
                    foreach (int next in links[from])
                    {
                        if (!visited.Add(next)) continue;
                        foreach (Collider collider in roadObjects.GetChild(next - 1).GetComponentsInChildren<Collider>())
                            if (collider.gameObject.layer == DrivableLayer) result.Add(collider);
                        pending.Enqueue((next, depth + 1));
                    }
                }
                return result.ToArray();
            }

            Transform JumpMarker(string name, Vector3 position, Quaternion rotation)
            {
                var marker = new GameObject(name).transform;
                marker.SetParent(root.transform, false);
                marker.SetLocalPositionAndRotation(position, rotation);
                return marker;
            }
        }

        private static RaceCheckpoint[] BuildCheckpoints(Transform parent, InGameTrackDraft draft,
            RaceManager race, Vector3[][] racingLine, Material marker, List<Renderer> renderers,
            out Transform[] recoveryAnchors)
        {
            InGameTrackLayout layout = draft.Layout;
            var checkpoints = new RaceCheckpoint[layout.CheckpointCount];
            recoveryAnchors = new Transform[checkpoints.Length];
            IReadOnlyList<TrackPiecePlacement> gates = layout.CheckpointPieces;
            var mainIndices = layout.MainRoute.Select((piece, index) => (piece.PieceId, index))
                .ToDictionary(value => value.PieceId, value => value.index);
            var pendingGuide = new List<Vector3>();
            var pendingLoopEdges = new List<bool>();
            int nextPiece = 0;
            int nextSample = 0;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                bool final = !layout.IsLegacyCheckpoints && i == gates.Count;
                TrackPiecePlacement piece = final ? layout.MainRoute[^1] : gates[i];
                float u = GateStation(piece, layout.IsLegacyCheckpoints || final);
                float width = piece.WidthAt(u, draft.RoadWidth) - .6f;
                Quaternion rotation = DeckRotation(piece, u);
                Vector3 at = DeckCenter(piece, u, draft.RoadWidth);
                GameObject recovery = new($"Recovery_{i:000}");
                recovery.transform.SetParent(parent, false);
                float recoveryU = RecoveryStation(piece);
                recovery.transform.SetLocalPositionAndRotation(DeckCenter(piece, recoveryU, draft.RoadWidth) +
                    Vector3.up * .72f, DeckRotation(piece, recoveryU));
                recoveryAnchors[i] = recovery.transform;
                GameObject trigger = new(final && layout.RaceFormat == TrackRaceFormat.PointToPoint
                    ? "Finish" : $"Checkpoint_{i:000}");
                trigger.transform.SetParent(parent, false);
                trigger.transform.SetLocalPositionAndRotation(at + rotation * (Vector3.up * 1.2f), rotation);
                BoxCollider collider = trigger.AddComponent<BoxCollider>();
                collider.isTrigger = true;
                collider.size = new Vector3(width, 2.8f, 1f);
                RaceCheckpoint checkpoint = trigger.AddComponent<RaceCheckpoint>();
                checkpoint.Configure(race, i, recovery.transform);
                int pieceIndex = mainIndices[piece.PieceId];
                Vector3[] segment;
                bool[] loopEdges;
                if (layout.IsLegacyCheckpoints)
                {
                    segment = racingLine[pieceIndex];
                    loopEdges = TrackLoopGeometry.IsLoop(piece.Spec) ? Enumerable.Repeat(true, segment.Length - 1).ToArray() : null;
                }
                else
                {
                    int endSample = Mathf.RoundToInt(u * (racingLine[pieceIndex].Length - 1));
                    while (nextPiece <= pieceIndex)
                    {
                        Vector3[] samples = racingLine[nextPiece];
                        bool vertical = TrackLoopGeometry.IsLoop(layout.MainRoute[nextPiece].Spec);
                        int end = nextPiece == pieceIndex ? endSample : samples.Length - 1;
                        for (int sample = nextSample; sample <= end; sample++)
                        {
                            Vector3 point = samples[sample];
                            if (pendingGuide.Count == 0 || (pendingGuide[^1] - point).sqrMagnitude > .0001f)
                            {
                                if (pendingGuide.Count > 0) pendingLoopEdges.Add(vertical);
                                pendingGuide.Add(point);
                            }
                        }
                        if (nextPiece == pieceIndex && end < samples.Length - 1)
                        {
                            nextSample = end + 1;
                            break;
                        }
                        nextPiece++;
                        nextSample = 0;
                    }
                    segment = pendingGuide.ToArray();
                    loopEdges = pendingLoopEdges.Contains(true) ? pendingLoopEdges.ToArray() : null;
                    pendingLoopEdges.Clear();
                    pendingGuide.Clear();
                    pendingGuide.Add(segment[^1]);
                }
                trigger.AddComponent<AIBakedRacingLine>().Configure(segment, loopEdges);
                checkpoints[i] = checkpoint;
                if (BankSlope(piece, u, draft.RoadWidth) == 0f)
                    CreateBox(parent, $"GateMark_{i:000}", at + Vector3.up * .15f, rotation,
                        new Vector3(width, .035f, .24f), marker, false, 0,
                        TrackSurfaceKind.Unclassified, renderers);
                else
                    for (int stripe = 0; stripe < 8; stripe++)
                        BuildBankedMark(parent, $"GateMark_{i:000}", piece, draft.RoadWidth, u,
                            (stripe - 3.5f) * width / 8f, width / 8f, .24f, marker, renderers);
            }
            return checkpoints;
        }

        private static Vector3[] BuildPickups(Transform parent, InGameTrackDraft draft,
            Material marker, List<Renderer> renderers)
        {
            var pickups = new List<Vector3>();
            foreach (var (piece, u, v, _) in InGameTrackRouteValidator.PickupSites(draft))
            {
                Vector3 at = InGameTrackRouteValidator.PickupPosition(piece, u, v, draft.RoadWidth);
                pickups.Add(at + Vector3.up * .8f);
                BuildPickupPad(parent, $"PickupPad_{pickups.Count}", PickupPadPose(piece, u, at), marker, renderers);
            }
            return pickups.ToArray();
        }

        internal static Pose PickupPadPose(TrackPiecePlacement piece, float u, Vector3 at) =>
            new(at + Vector3.up * .14f, piece.Spec.BankDegrees == 0f ? Quaternion.identity : DeckRotation(piece, u));

        private static GameObject BuildPickupPad(Transform parent, string name, Pose pose,
            Material marker, List<Renderer> renderers) =>
            CreateBox(parent, name, pose.position, pose.rotation,
                new Vector3(1.5f, .04f, 1.5f), marker, false, 0, TrackSurfaceKind.Unclassified, renderers);

        private static void BuildTimingSplit(Transform parent, InGameTrackDraft draft, RaceManager race,
            Material material, List<Renderer> renderers, bool reversed)
        {
            if (draft.TimingSplitPieceId == 0) return;
            InGameTrackLayout layout = draft.Layout;
            int nextCheckpoint = 0;
            foreach (TrackPiecePlacement road in layout.MainRoute)
            {
                if (road.PieceId == draft.TimingSplitPieceId) break;
                if (layout.IsLegacyCheckpoints || road.IsCheckpoint) nextCheckpoint++;
            }

            TrackPiecePlacement piece = layout.Route[draft.TimingSplitPieceId - 1];
            Vector3 point = DeckCenter(piece, TimingSplitU, draft.RoadWidth);
            Quaternion rotation = DeckRotation(piece, TimingSplitU);
            float width = piece.WidthAt(TimingSplitU, draft.RoadWidth);
            GameObject split = new("Shared Timing Split");
            split.transform.SetParent(parent, false);
            split.transform.SetLocalPositionAndRotation(point + rotation * Vector3.up, rotation);
            BoxCollider trigger = split.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(width, 2.4f, .75f);
            var timing = split.AddComponent<TrackTimingSplit>();
            timing.Configure(race, nextCheckpoint);
            if (reversed) timing.Reverse(layout.CheckpointCount);
            for (int index = 0; index < 7; index++)
            {
                float lateral = (index - 3) * width / 7f;
                if (piece.Spec.BankDegrees == 0f)
                    CreateBox(split.transform, "Timing stripe", new Vector3(lateral, -.875f, 0f),
                        Quaternion.identity, new Vector3(width / 10f, .023f, .34f), material, false, 0,
                        TrackSurfaceKind.Unclassified, renderers);
                else
                    BuildBankedMark(parent, "Timing stripe", piece, draft.RoadWidth, TimingSplitU,
                        lateral, width / 10f, .34f, material, renderers, split.transform);
            }
        }

        private static void BuildBankedMark(Transform parent, string label, TrackPiecePlacement piece, float roadWidth,
            float u, float lateral, float width, float depth, Material material, List<Renderer> renderers,
            Transform anchor = null)
        {
            Vector3 left = DeckPoint(piece, u, roadWidth, lateral - width * .5f);
            Vector3 right = DeckPoint(piece, u, roadWidth, lateral + width * .5f);
            Vector3 forward = Horizontal(Tangent(piece, u)).normalized;
            var rotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, right - left));
            Vector3 position = (left + right) * .5f + Vector3.up * .15f;
            if (anchor != null)
            {
                Quaternion inverse = Quaternion.Inverse(anchor.localRotation);
                position = inverse * (position - anchor.localPosition);
                rotation = inverse * rotation;
            }
            CreateBox(anchor != null ? anchor : parent, label, position, rotation,
                new Vector3(Vector3.Distance(left, right), .025f, depth), material, false, 0,
                TrackSurfaceKind.Unclassified, renderers);
        }

        private static void BuildProps(Transform parent, InGameTrackDraft draft, RaceManager race,
            Material[] materials, List<Renderer> renderers, List<Mesh> meshes)
        {
            foreach (InGameTrackProp prop in draft.Props)
            {
                if (prop.Spec.IsPickupSpawn) continue;
                GameObject instance = BuildProp(parent, draft, prop, materials, renderers, meshes);
                if (prop.Spec.IsConveyor) instance.GetComponent<TrackConveyor>().Bind(race);
                else if (prop.Spec.IsSweeper) instance.GetComponentInChildren<TrackSweeper>().Bind(race);
                else if (prop.Spec.IsSlalomPole) instance.GetComponent<TrackSlalomPole>().Bind(race);
                else if (prop.Spec.IsFoamChicaneBlock) instance.GetComponent<TrackFoamChicaneBlock>().Bind(race);
                else if (prop.Spec.IsTeeterBridge) instance.GetComponent<TrackTeeterBridge>().Bind(race);
            }
        }

        internal static GameObject BuildProp(Transform parent, InGameTrackDraft draft, InGameTrackProp prop,
            Material[] materials, List<Renderer> renderers, List<Mesh> meshes)
        {
            if (prop.Spec.IsRamp) return BuildRampProp(parent, draft, prop, materials, renderers, meshes);
            TrackPiecePlacement piece = draft.Layout.Route[prop.RoutePiece];
            Vector3 road = InGameTrackRouteValidator.PropPosition(piece, prop, draft.RoadWidth);
            if (prop.Spec.IsPickupSpawn)
                return BuildPickupPad(parent, "Pickup Spawn", PickupPadPose(piece, prop.U,
                    InGameTrackRouteValidator.PickupPosition(piece, prop.U, prop.V, draft.RoadWidth)), materials[4], renderers);
            if (prop.Spec.IsConveyor)
                return BuildConveyor(parent, prop.ConveyorSpeed, road, DeckPropRotation(piece, prop.U, prop.Yaw), materials, renderers);
            if (prop.Spec.IsSweeper)
                return BuildSweeper(parent, prop, road, Tangent(piece, prop.U), materials, renderers);
            if (prop.Spec.IsSlalomPole)
                return BuildSlalomPole(parent, prop, road, materials, renderers);
            if (prop.Spec.IsFoamChicaneBlock)
                return BuildFoamChicaneBlock(parent, prop, piece, road, materials, renderers);
            if (prop.Spec.IsTeeterBridge)
                return BuildTeeterBridge(parent, prop, piece, road, draft.RoadWidth, materials, renderers);
            if (prop.Spec.SignDirection != TrackSignDirection.None)
                return BuildDirectionSign(parent, prop, road, Tangent(piece, prop.U), materials, renderers);
            Vector3 scale = prop.Spec.Id switch
            {
                "cardboard-crate" => new Vector3(1.6f, prop.Spec.Height, 1.6f),
                "club-flag" => new Vector3(.25f, prop.Spec.Height, .25f),
                _ => new Vector3(prop.Spec.Radius * 1.5f, prop.Spec.Height, prop.Spec.Radius * 1.5f)
            };
            return CreateBox(parent, "Prop_" + prop.Spec.Id,
                road + Vector3.up * (scale.y * .5f + RoadThickness * .5f),
                Quaternion.Euler(0f, prop.Yaw, 0f), scale, materials[2], prop.Spec.Collides,
                0, TrackSurfaceKind.Unclassified, renderers);
        }

        internal static Pose RampPropPose(InGameTrackDraft draft, InGameTrackProp prop)
        {
            Vector3 position = InGameTrackRouteValidator.PropPosition(draft, prop);
            Quaternion yaw = Quaternion.Euler(0f, prop.Yaw, 0f);
            if (prop.IsGroundMounted) return new Pose(position, yaw);
            TrackPiecePlacement road = draft.Layout.Route[prop.RoutePiece];
            return new Pose(position + Normal(road, prop.U) * (RoadThickness * .5f),
                Quaternion.LookRotation(Horizontal(Tangent(road, prop.U))) * yaw);
        }

        private static GameObject BuildRampProp(Transform parent, InGameTrackDraft draft, InGameTrackProp prop,
            Material[] materials, List<Renderer> renderers, List<Mesh> meshes)
        {
            const float length = 5.5f, thickness = .16f;
            var ramp = new GameObject("Prop_" + prop.Spec.Id) { layer = DrivableLayer };
            ramp.transform.SetParent(parent, false);
            Pose pose = RampPropPose(draft, prop);
            ramp.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            bool landing = prop.Spec.Id == InGameTrackPropKit.LandingRampId;
            Mesh mesh = BuildRoadStrip(prop.Spec.DisplayName, Vector3.zero, Quaternion.identity, u =>
            {
                float grade = landing ? 1f - u : u;
                return (new Vector3(0f, grade * grade * prop.Spec.Height - thickness * .5f, (u - .5f) * length),
                    Vector3.right * prop.Spec.Radius);
            }, thickness, sections: 32);
            meshes.Add(mesh);
            ramp.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = ramp.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials[6];
            renderers.Add(renderer);
            ramp.AddComponent<MeshCollider>().sharedMesh = mesh;
            ramp.AddComponent<TrackSurfaceMarker>().Configure(TrackSurfaceKind.Rubber);
            return ramp;
        }

        private static GameObject BuildConveyor(Transform parent, float speed, Vector3 road,
            Quaternion rotation, Material[] materials, List<Renderer> renderers, float width = 3f, float length = 4.8f)
        {
            var belt = new GameObject("Prop_" + InGameTrackPropKit.ConveyorId);
            belt.transform.SetParent(parent, false);
            belt.transform.SetLocalPositionAndRotation(road + Vector3.up * (RoadThickness * .5f),
                rotation);
            var trigger = belt.AddComponent<BoxCollider>();
            trigger.center = new Vector3(0f, .62f, 0f);
            trigger.size = new Vector3(width, 1.4f, length);
            Plate(belt.transform, "Rubber belt", new Vector3(0f, .015f, 0f), Quaternion.identity,
                new Vector3(width, .03f, length), materials[7]);
            foreach (float side in new[] { -.5f * width + .07f, .5f * width - .07f })
                Plate(belt.transform, "Edge stripe", new Vector3(side, .036f, 0f), Quaternion.identity,
                    new Vector3(.12f, .014f, length), materials[8]);

            var arrows = new GameObject("Moving direction chevrons").transform;
            arrows.SetParent(belt.transform, false);
            for (float z = -.5f * length + .4f; z < .5f * length - 1.35f; z += 1.4f)
            {
                Plate(arrows, "Chevron left", new Vector3(-.35f, .045f, z), Quaternion.Euler(0f, -30f, 0f),
                    new Vector3(.82f, .016f, .14f), materials[8]);
                Plate(arrows, "Chevron right", new Vector3(.35f, .045f, z), Quaternion.Euler(0f, 30f, 0f),
                    new Vector3(.82f, .016f, .14f), materials[8]);
            }
            belt.AddComponent<TrackConveyor>().Configure(arrows, speed, 1.4f);
            return belt;

            void Plate(Transform root, string name, Vector3 position, Quaternion rotation, Vector3 scale,
                Material material)
            {
                GameObject plate = CreateBox(root, name, position, rotation, scale, material, false, 0,
                    TrackSurfaceKind.Unclassified, renderers);
                plate.AddComponent<TrackAuthoringVisual>().Configure(false, true);
            }
        }

        private static void BuildConveyorSurface(Transform road, TrackPiecePlacement piece, float roadWidth,
            Vector3 origin, Quaternion inverseRotation, Material[] materials, List<Renderer> renderers)
        {
            MeshCollider[] surfaces = road.GetComponentsInChildren<MeshCollider>()
                .Where(collider => collider.gameObject.layer == DrivableLayer).ToArray();
            if (surfaces.Length == 0) return;
            var belt = new GameObject("Conveyor Surface");
            belt.transform.SetParent(road, false);
            var trigger = belt.AddComponent<BoxCollider>();
            Bounds box = surfaces[0].sharedMesh.bounds;
            foreach (MeshCollider surface in surfaces) box.Encapsulate(surface.sharedMesh.bounds);
            box.Expand(new Vector3(.3f, 3f, .3f));
            trigger.center = box.center;
            trigger.size = box.size;
            var path = new Vector3[DeckSections + 1];
            for (int i = 0; i < path.Length; i++)
                path[i] = inverseRotation * (DeckCenter(piece, i / (float)DeckSections, roadWidth) - origin);
            belt.AddComponent<TrackConveyor>().ConfigureSurface(path, surfaces);

            int markings = Mathf.Max(2, Mathf.FloorToInt(Vector3.Distance(path[0], path[^1]) / 2.8f));
            for (int i = 0; i < markings; i++)
            {
                float u = (i + .5f) / markings;
                if (piece.Walls != TrackRoadWalls.Timber && TrackGapJump.IsAir(piece, u)) continue;
                Vector3 at = DeckCenter(piece, u, roadWidth) - origin + Normal(piece, u) * (RoadThickness * .5f + .028f);
                Quaternion along = inverseRotation * DeckPropRotation(piece, u, 0f);
                Mark(-1f);
                Mark(1f);

                void Mark(float side)
                {
                    Vector3 position = inverseRotation * at + along * (Vector3.right * (.29f * side));
                    CreateBox(belt.transform, "Belt direction", position, along * Quaternion.Euler(0f, 36f * side, 0f),
                        new Vector3(.74f, .016f, .13f), materials[8], false, 0, TrackSurfaceKind.Unclassified, renderers);
                }
            }
        }

        internal static Quaternion DeckPropRotation(TrackPiecePlacement piece, float u, float yaw) =>
            Quaternion.LookRotation(Tangent(piece, u).normalized, DeckRotation(piece, u) * Vector3.up) *
            Quaternion.Euler(0f, yaw, 0f);

        internal static Quaternion SweeperRotation(Vector3 travel, float yaw) =>
            Quaternion.LookRotation(Horizontal(travel).normalized) * Quaternion.Euler(0f, yaw, 0f);

        private static GameObject BuildSweeper(Transform parent, InGameTrackProp prop, Vector3 road,
            Vector3 travel, Material[] materials, List<Renderer> renderers)
        {
            var stand = new GameObject("Prop_" + InGameTrackPropKit.SweeperId);
            stand.transform.SetParent(parent, false);
            stand.transform.SetLocalPositionAndRotation(road + Vector3.up * (RoadThickness * .5f),
                SweeperRotation(travel, prop.Yaw));
            CreateBox(stand.transform, "Fixed foam hub", Vector3.up * .28f, Quaternion.identity,
                new Vector3(.68f, .56f, .68f), materials[7], true, LayerMask.NameToLayer("TrackBarrier"),
                TrackSurfaceKind.Rubber, renderers);

            var rotor = new GameObject("Sweeper Rotor");
            rotor.transform.SetParent(stand.transform, false);
            rotor.transform.localPosition = Vector3.up * .39f;
            var body = rotor.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            var arm = rotor.AddComponent<BoxCollider>();
            arm.center = Vector3.forward * 1.07f;
            arm.size = new Vector3(.32f, .34f, 1.66f);
            arm.isTrigger = true;
            arm.enabled = false;
            ArmPart("Padded sweep arm", arm.center, arm.size, materials[8]);
            for (int i = 0; i < 3; i++)
                ArmPart("Warning band", new Vector3(0f, 0f, .64f + .47f * i),
                    new Vector3(.34f, .36f, .14f), materials[7]);
            rotor.AddComponent<TrackSweeper>().Configure(prop.SweeperRpm);
            return stand;

            void ArmPart(string name, Vector3 at, Vector3 size, Material material)
            {
                GameObject part = CreateBox(rotor.transform, name, at, Quaternion.identity, size,
                    material, false, 0, TrackSurfaceKind.Unclassified, renderers);
                part.AddComponent<TrackAuthoringVisual>().Configure(false, true);
            }
        }

        internal static Pose TeeterBridgePose(TrackPiecePlacement piece, InGameTrackProp prop, Vector3 road) =>
            new(road + Vector3.up * (RoadThickness * .5f),
                Quaternion.LookRotation(Horizontal(Tangent(piece, prop.U))));

        private static GameObject BuildTeeterBridge(Transform parent, InGameTrackProp prop, TrackPiecePlacement piece,
            Vector3 road, float roadWidth, Material[] materials, List<Renderer> renderers)
        {
            var bridge = new GameObject("Prop_" + InGameTrackPropKit.TeeterBridgeId);
            bridge.transform.SetParent(parent, false);
            Pose pose = TeeterBridgePose(piece, prop, road);
            bridge.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            float width = piece.WidthAt(prop.U, roadWidth) - .24f;
            var support = CreateBox(bridge.transform, "Pivot support", Vector3.up * .09f, Quaternion.identity,
                new Vector3(width * .78f, .18f, .42f), materials[7], false, 0, TrackSurfaceKind.Unclassified, renderers);
            support.AddComponent<TrackAuthoringVisual>().Configure(false, true);
            Rigidbody deck = CreateSection("Teeter deck", TrackTeeterBridge.HalfDeck * 2f, materials[2]);
            deck.transform.localPosition = Vector3.up * TrackTeeterBridge.PivotHeight;
            Rigidbody entry = CreateSection("Entry ramp", 1f, materials[7]);
            Rigidbody exit = CreateSection("Exit ramp", 1f, materials[7]);
            bridge.AddComponent<TrackTeeterBridge>().Configure(deck, entry, exit);
            return bridge;

            Rigidbody CreateSection(string name, float length, Material material)
            {
                var section = new GameObject(name) { layer = DrivableLayer };
                section.transform.SetParent(bridge.transform, false);
                var hull = section.AddComponent<BoxCollider>();
                hull.center = Vector3.down * .055f;
                hull.size = new Vector3(width, .11f, length);
                hull.enabled = false;
                section.AddComponent<TrackSurfaceMarker>().Configure(TrackSurfaceKind.Rubber);
                Visual("Tread", hull.center, hull.size, material);
                foreach (float side in new[] { -1f, 1f })
                    Visual("Edge marking", Vector3.right * (side * (width * .5f - .07f)) + Vector3.up * .008f,
                        new Vector3(.12f, .016f, length), materials[8]);

                var body = section.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                return body;

                void Visual(string label, Vector3 at, Vector3 size, Material paint)
                {
                    GameObject item = CreateBox(section.transform, label, at, Quaternion.identity, size,
                        paint, false, 0, TrackSurfaceKind.Unclassified, renderers);
                    item.AddComponent<TrackAuthoringVisual>().Configure(false, true);
                }
            }
        }

        internal static Pose FoamBlockPose(TrackPiecePlacement piece, InGameTrackProp prop, Vector3 road)
        {
            Quaternion rotation = DeckPropRotation(piece, prop.U, prop.Yaw);
            return new Pose(road + Vector3.up * (RoadThickness * .5f) +
                rotation * Vector3.up * (prop.Spec.Height * .5f), rotation);
        }

        private static GameObject BuildFoamChicaneBlock(Transform parent, InGameTrackProp prop,
            TrackPiecePlacement piece, Vector3 road, Material[] materials, List<Renderer> renderers)
        {
            var block = new GameObject("Prop_" + InGameTrackPropKit.FoamChicaneBlockId);
            block.transform.SetParent(parent, false);
            var size = new Vector3(2.32f, prop.Spec.Height, .82f);
            Pose pose = FoamBlockPose(piece, prop, road);
            block.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);

            var hull = block.AddComponent<BoxCollider>();
            hull.size = size;
            hull.enabled = false;
            var body = block.AddComponent<Rigidbody>();
            body.mass = 8f;
            body.linearDamping = 2.5f;
            body.angularDamping = 4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.isKinematic = true;
            block.AddComponent<TrackFoamChicaneBlock>();

            FoamPart("Foam body", Vector3.zero, size, materials[8]);
            foreach (float side in new[] { -.76f, .76f })
                FoamPart("Grip band", Vector3.right * side, new Vector3(.20f, .66f, .832f), materials[7]);
            return block;

            void FoamPart(string name, Vector3 position, Vector3 dimensions, Material material)
            {
                GameObject part = CreateBox(block.transform, name, position, Quaternion.identity, dimensions,
                    material, false, 0, TrackSurfaceKind.Unclassified, renderers);
                part.AddComponent<TrackAuthoringVisual>().Configure(false, true);
            }
        }

        private static GameObject BuildSlalomPole(Transform parent, InGameTrackProp prop, Vector3 road,
            Material[] materials, List<Renderer> renderers)
        {
            var stand = new GameObject("Prop_" + InGameTrackPropKit.SlalomPoleId);
            stand.transform.SetParent(parent, false);
            stand.transform.SetLocalPositionAndRotation(road + Vector3.up * (RoadThickness * .5f),
                Quaternion.Euler(0f, prop.Yaw, 0f));
            var trigger = stand.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = Vector3.up * .65f;
            trigger.size = new Vector3(.46f, 1.3f, .46f);
            trigger.enabled = false;
            CreateBox(stand.transform, "Rubber base", Vector3.up * .05f, Quaternion.identity,
                new Vector3(.5f, .10f, .5f), materials[7], false, 0, TrackSurfaceKind.Unclassified, renderers);

            const float section = .42f;
            var joints = new Transform[3];
            Transform mount = stand.transform;
            for (int i = 0; i < joints.Length; i++)
            {
                Transform joint = new GameObject($"Flex section {i + 1}").transform;
                joint.SetParent(mount, false);
                joint.localPosition = Vector3.up * (i == 0 ? .08f : section);
                GameObject sleeve = CreateBox(joint, "Foam sleeve", Vector3.up * (section * .5f), Quaternion.identity,
                    new Vector3(.16f, section + .025f, .16f), materials[i == 1 ? 3 : 8], false, 0,
                    TrackSurfaceKind.Unclassified, renderers);
                sleeve.AddComponent<TrackAuthoringVisual>().Configure(false, true);
                joints[i] = mount = joint;
            }
            stand.AddComponent<TrackSlalomPole>().Configure(joints);
            return stand;
        }

        private static GameObject BuildDirectionSign(Transform parent, InGameTrackProp prop, Vector3 road,
            Vector3 travel, Material[] materials, List<Renderer> renderers)
        {
            Transform sign = new GameObject("Prop_" + prop.Spec.Id).transform;
            sign.SetParent(parent, false);
            sign.SetLocalPositionAndRotation(road + Vector3.up * (RoadThickness * .5f),
                Quaternion.LookRotation(-Horizontal(travel).normalized) * Quaternion.Euler(0f, prop.Yaw, 0f));
            CreateBox(sign, "Post", Vector3.up * .9f, Quaternion.identity,
                new Vector3(.16f, 1.8f, .16f), materials[1], false, 0, TrackSurfaceKind.Unclassified, renderers);
            CreateBox(sign, "Sign Board", Vector3.up * 1.8f, Quaternion.identity,
                new Vector3(1.65f, 1.25f, .15f), materials[1], false, 0, TrackSurfaceKind.Unclassified, renderers);

            // The positive Z face is visible on approach. Local +X is the driver's left.
            Vector2 direction = prop.Spec.SignDirection switch
            {
                TrackSignDirection.Left => Vector2.right,
                TrackSignDirection.Right => Vector2.left,
                _ => Vector2.up
            };
            Vector2 side = new(-direction.y, direction.x);
            Vector2 tip = direction * .43f;
            CreateArrowStroke(-tip, tip);
            CreateArrowStroke(tip, direction * .04f + side * .28f);
            CreateArrowStroke(tip, direction * .04f - side * .28f);
            return sign.gameObject;

            void CreateArrowStroke(Vector2 from, Vector2 to)
            {
                Vector2 middle = (from + to) * .5f;
                Vector2 delta = to - from;
                CreateBox(sign, "Arrow", new Vector3(middle.x, middle.y + 1.8f, .09f),
                    Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg),
                    new Vector3(delta.magnitude + .09f, .14f, .04f), materials[3], false, 0,
                    TrackSurfaceKind.Unclassified, renderers);
            }
        }

        internal static Vector3 Sample(TrackPiecePlacement piece, float t)
        {
            if (TrackGapJump.IsJump(piece.Spec)) return TrackGapJump.Sample(piece, t);
            if (TrackLoopGeometry.IsLoop(piece.Spec)) return TrackLoopGeometry.Sample(piece, t);
            Vector3 start = World(piece.Entry);
            Vector3 end = World(piece.Exit);
            if (t <= 0f) return start;
            if (t >= 1f) return end;
            Vector3 beginTangent = Direction(piece.Entry.Heading);
            Vector3 endTangent = Direction(piece.Exit.Heading);
            if (piece.Spec.IsCurvedRamp)
            {
                float angle = Mathf.Clamp01(t) * Mathf.PI * .5f;
                float radius = Horizontal(end - start).magnitude * .70710678f;
                Vector3 curve = start + (beginTangent * Mathf.Sin(angle) + endTangent * (1f - Mathf.Cos(angle))) *
                    radius;
                curve.y = start.y + ElevationChange(piece, t, end.y - start.y, radius * Mathf.PI * .5f);
                return curve;
            }
            float distance = Vector3.Distance(Horizontal(start), Horizontal(end));
            float control = piece.Spec.Id == InGameTrackKit.CloseId ? distance * .32f : Mathf.Max(1f, distance * .32f);
            bool shapedMerge = piece.Junction.IsCustom && InGameTrackKit.IsMerge(piece.Spec.Id);
            if (shapedMerge) control = piece.Junction.Length / 3f;
            if (piece.Spec.Id is "corner-left-tight" or "corner-right-tight" ||
                InGameTrackKit.IsWideDeckTightTurn(piece.Spec.Id) ||
                (piece.EntryWidth > 9f || piece.Spec.BankDegrees != 0f) && Mathf.Abs(piece.Spec.TurnSteps) == 2 &&
                piece.Spec.ForwardCells == piece.Spec.ExitCells)
                control = distance * .3905243f; // Quarter-circle Bézier handle relative to its chord.
            Vector3 p1 = start + beginTangent * control;
            Vector3 p2 = end - endTangent * control;
            float reverse = 1f - t;
            Vector3 result = reverse * reverse * reverse * start +
                3f * reverse * reverse * t * p1 +
                3f * reverse * t * t * p2 + t * t * t * end;
            if (shapedMerge)
            {
                Vector3 right = Vector3.Cross(Vector3.up, Horizontal(end - start).normalized);
                float sweep = Mathf.Tan(piece.Junction.Angle * Mathf.Deg2Rad) * piece.Junction.Length / 6f;
                float middle = 4f * t * reverse;
                result += right * (sweep * middle * middle);
            }
            result.y = start.y + ElevationChange(piece, t, end.y - start.y, control * 3f);
            if (piece.Spec.CrestHeight > 0f)
            {
                // Keep flat approaches on the long bridge and concentrate the rise on its middle span.
                float crestT = piece.Spec.Id is "timber-hump" or "plank-kicker" ? Mathf.InverseLerp(.25f, .75f, t) : t;
                float rise = Mathf.Sin(Mathf.PI * crestT * (piece.Spec.Id == "root-bed" ? 4f : 1f));
                result.y += piece.Spec.CrestHeight * rise * rise;
            }
            return result;
        }

        internal static float PlanLength(TrackPiecePlacement piece)
        {
            float chord = Horizontal(World(piece.Exit) - World(piece.Entry)).magnitude;
            return piece.Spec.IsCurvedRamp ? chord * Mathf.PI * .35355339f : Mathf.Max(.5f, chord);
        }

        private static float ElevationChange(TrackPiecePlacement piece, float u, float rise, float endTravel)
        {
            if (rise == 0f) return 0f;
            const float blend = .2f;
            float entry = piece.EntryGrade * endTravel;
            float exit = piece.ExitGrade * endTravel;
            // Integrate a grade that eases from each shared socket grade to the interior grade.
            // The interior grade compensates for both ends so the exit's saved elevation stays fixed.
            float middle = (rise - .5f * blend * (entry + exit)) / (1f - blend);
            if (u <= blend) return BlendHeight(u, entry);
            if (u >= 1f - blend) return rise - BlendHeight(1f - u, exit);
            return .5f * blend * (entry + middle) + (u - blend) * middle;

            float BlendHeight(float distance, float grade) => grade * distance + (middle - grade) * .5f *
                (distance - blend / Mathf.PI * Mathf.Sin(Mathf.PI * distance / blend));
        }

        internal static Vector3 Tangent(TrackPiecePlacement piece, float t) =>
            TrackGapJump.IsJump(piece.Spec) ? TrackGapJump.Tangent(piece, t) :
                Sample(piece, Mathf.Min(1f, t + .005f)) - Sample(piece, Mathf.Max(0f, t - .005f));

        internal static float RecoveryStation(TrackPiecePlacement piece) => TrackLoopGeometry.IsLoop(piece.Spec) ? .97f :
            TrackGapJump.IsJump(piece.Spec) ? TrackGapJump.RecoveryU : RecoveryU;

        internal static float GateStation(TrackPiecePlacement piece, bool atEnd) =>
            atEnd || TrackLoopGeometry.IsLoop(piece.Spec) ? 1f : ManualCheckpointU;

        internal static Vector3 Right(TrackPiecePlacement piece, float u)
        {
            if (TrackLoopGeometry.IsLoop(piece.Spec)) return TrackLoopGeometry.Right(piece, Tangent(piece, u));
            Vector3 forward = u <= 0f ? Direction(piece.Entry.Heading) :
                u >= 1f ? Direction(piece.Exit.Heading) : Horizontal(Tangent(piece, u)).normalized;
            return Vector3.Cross(Vector3.up, forward);
        }

        internal static Vector3 Normal(TrackPiecePlacement piece, float u) => TrackLoopGeometry.IsLoop(piece.Spec)
            ? Vector3.Cross(Tangent(piece, u).normalized, Right(piece, u)) : Vector3.up;

        internal static float BankSlope(float degrees, float u)
        {
            if (degrees == 0f || u <= 0f || u >= 1f) return 0f;
            float ease = Mathf.Sin(Mathf.PI * u);
            return Mathf.Tan(degrees * Mathf.Deg2Rad) * ease * ease;
        }

        internal static float BankSlope(TrackPiecePlacement piece, float u, float roadWidth)
        {
            TrackBankProfile seam = u < .5f ? piece.EntryBank : piece.ExitBank;
            float fade = Mathf.Cos(Mathf.PI * u);
            return BankSlope(piece.Spec.BankDegrees, u) +
                (seam.RightHeight - seam.LeftHeight) * fade * fade / piece.WidthAt(u, roadWidth);
        }

        internal static float BankHeight(TrackPiecePlacement piece, float u, float roadWidth, float lateral)
        {
            float width = piece.WidthAt(u, roadWidth);
            float across = Mathf.Clamp01(.5f + lateral / width);
            TrackBankProfile seam = u < .5f ? piece.EntryBank : piece.ExitBank;
            float fade = Mathf.Cos(Mathf.PI * u);
            return BankHeight(BankSlope(piece.Spec.BankDegrees, u), width, lateral) + seam.Height(across) * fade * fade;
        }

        // The bank climbs gently from the low edge and gets steeper toward the rim.
        internal static float BankHeight(float slope, float width, float lateral)
        {
            if (slope == 0f) return 0f;
            float across = Mathf.Clamp01(.5f + Mathf.Sign(slope) * lateral / width);
            return Mathf.Abs(slope) * width * across * across;
        }

        internal static Vector3 DeckCenter(TrackPiecePlacement piece, float u, float roadWidth) =>
            Sample(piece, u) + Vector3.up * BankHeight(piece, u, roadWidth, 0f);

        internal static Vector3 DeckPoint(TrackPiecePlacement piece, float u, float roadWidth, float lateral) =>
            Sample(piece, u) + Right(piece, u) * lateral + Vector3.up *
            BankHeight(piece, u, roadWidth, lateral);

        internal static Vector3 DeckRight(TrackPiecePlacement piece, float u) =>
            Right(piece, u) + Vector3.up * BankSlope(piece, u, InGameTrackDraft.LegacyRoadWidth);

        private static Quaternion DeckRotation(TrackPiecePlacement piece, float u)
        {
            if (TrackLoopGeometry.IsLoop(piece.Spec)) return Quaternion.LookRotation(Tangent(piece, u), Normal(piece, u));
            Vector3 forward = Horizontal(Tangent(piece, u)).normalized;
            return Quaternion.LookRotation(forward, Vector3.Cross(forward, DeckRight(piece, u)));
        }

        internal static Vector3 World(TrackSocket socket) =>
            new(socket.GridX * CellSize, .11f + socket.Level * LevelHeight, socket.GridZ * CellSize);

        internal static Vector3 Direction(int heading) => heading switch
        {
            0 => Vector3.right, 1 => new Vector3(1f, 0f, -1f).normalized,
            2 => Vector3.back, 3 => new Vector3(-1f, 0f, -1f).normalized,
            4 => Vector3.left, 5 => new Vector3(-1f, 0f, 1f).normalized,
            6 => Vector3.forward, _ => new Vector3(1f, 0f, 1f).normalized
        };

        private static Vector3 Horizontal(Vector3 value) => new(value.x, 0f, value.z);

        internal static Material[] CreatePalette(Material template, string themeId)
        {
            Color ground, road, trim;
            switch (themeId)
            {
                case "courtyard":
                    ground = road = new Color(.55f, .34f, .25f);
                    trim = new Color(.65f, .48f, .31f); break;
                case "patio":
                    ground = new Color(.51f, .29f, .18f); road = new Color(.31f, .30f, .25f);
                    trim = new Color(.98f, .71f, .38f); break;
                case "market":
                    ground = new Color(.52f, .41f, .24f); road = new Color(.27f, .28f, .27f);
                    trim = new Color(.75f, .85f, .41f); break;
                default:
                    ground = new Color(.34f, .23f, .14f); road = new Color(.08f, .23f, .21f);
                    trim = new Color(.96f, .68f, .12f); break;
            }
            return new[]
            {
                CloneMaterial(template, "Editor Ground", ground),
                CloneMaterial(template, "Editor Standard Road", road),
                CloneMaterial(template, "Editor Bridge Support", trim),
                CloneMaterial(template, "Editor Road Mark", new Color(.9f, .88f, .77f)),
                CloneMaterial(template, "Editor Pickup Pad", trim),
                CloneMaterial(template, "Editor Slick Road", Color.Lerp(road, Color.gray, .5f)),
                CloneMaterial(template, "Editor High Grip Road", Color.Lerp(road, Color.black, .3f)),
                CloneMaterial(template, "Conveyor rubber", new Color(.075f, .105f, .115f)),
                CloneMaterial(template, "Conveyor safety yellow", new Color(1f, .68f, .14f)),
                CloneMaterial(template, "Crest timber", new Color(.51f, .31f, .17f)),
                CloneMaterial(template, "Fired clay", new Color(.69f, .31f, .18f)),
                CloneMaterial(template, "Laurel", new Color(.24f, .42f, .16f)),
                CloneMaterial(template, "Honed limestone", new Color(.87f, .72f, .51f))
            };
        }

        private static Material CloneMaterial(Material template, string name, Color color)
        {
            Material result = new(template) { name = name, color = color, enableInstancing = true };
            if (result.HasProperty("_BaseColor")) result.SetColor("_BaseColor", color);
            return result;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 position,
            Quaternion rotation, Vector3 size, Material material, bool collides, int layer,
            TrackSurfaceKind surface, List<Renderer> renderers, float roadGrip = 1f)
        {
            GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name = name;
            item.layer = layer;
            item.transform.SetParent(parent, false);
            item.transform.SetLocalPositionAndRotation(position, rotation);
            item.transform.localScale = size;
            Renderer renderer = item.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderers.Add(renderer);
            Collider collider = item.GetComponent<Collider>();
            if (!collides)
            {
                collider.enabled = false;
                DestroyOwned(collider);
            }
            else if (surface != TrackSurfaceKind.Unclassified)
                item.AddComponent<TrackSurfaceMarker>().Configure(surface);
            if (collides && !Mathf.Approximately(roadGrip, 1f))
                item.AddComponent<RoadGripSurface>().Configure(roadGrip);
            return item;
        }

        internal static void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
