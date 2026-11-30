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
        public const float RecoveryU = .55f;
        internal const float RoadThickness = .22f;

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
            Transform parent = null, VisualStyleController style = null)
        {
            if (draft == null) throw new ArgumentNullException(nameof(draft));
            if (race == null) throw new ArgumentNullException(nameof(race));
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
                BuildGround(root.transform, route, materials[0], renderers);
                Transform roads = new GameObject("Roads").transform;
                roads.SetParent(root.transform, false);
                bool legacyGeometry = draft.Layout.UsesLegacyGeometry;
                for (int i = 0; i < route.Count; i++)
                    BuildPiece(roads, route[i], i, draft.RoadWidth, legacyGeometry, materials, renderers, meshes);
                BuildProps(root.transform, draft, materials, renderers);
                Transform[] grid = BuildGrid(root.transform, route[0], materials[3], renderers);
                RaceCheckpoint[] checkpoints = BuildCheckpoints(root.transform, draft, race,
                    racingLine, materials[3], renderers);
                Vector3[] pickups = BuildPickups(root.transform, draft.Layout.MainRoute, materials[4], renderers);
                Renderer[] ownedRenderers = renderers.ToArray();
                if (style != null)
                    foreach (Renderer renderer in ownedRenderers)
                        style.RegisterRenderer(renderer, false);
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

        private static void BuildGround(Transform parent, IReadOnlyList<TrackPiecePlacement> route,
            Material material, List<Renderer> renderers)
        {
            float minX = 0, maxX = 0, minZ = 0, maxZ = 0;
            int minLevel = 0;
            foreach (TrackPiecePlacement piece in route)
            {
                minX = Mathf.Min(minX, Mathf.Min(piece.Entry.GridX, piece.Exit.GridX));
                maxX = Mathf.Max(maxX, Mathf.Max(piece.Entry.GridX, piece.Exit.GridX));
                minZ = Mathf.Min(minZ, Mathf.Min(piece.Entry.GridZ, piece.Exit.GridZ));
                maxZ = Mathf.Max(maxZ, Mathf.Max(piece.Entry.GridZ, piece.Exit.GridZ));
                minLevel = Mathf.Min(minLevel, Mathf.Min(piece.Entry.Level, piece.Exit.Level));
            }
            float width = (maxX - minX) * CellSize + 30f;
            float depth = (maxZ - minZ) * CellSize + 30f;
            var center = new Vector3((minX + maxX) * CellSize * .5f, minLevel * LevelHeight - .6f,
                (minZ + maxZ) * CellSize * .5f);
            CreateBox(parent, "ClubGround", center, Quaternion.identity,
                new Vector3(width, .8f, depth), material, true, 0,
                TrackSurfaceKind.WorkbenchWood, renderers);
        }

        public static GameObject CreateKitPiece(Transform parent, string kitId, float entryWidth, float exitWidth)
        {
            if (!InGameTrackKit.TryGet(kitId, out TrackPieceSpec spec) || kitId == InGameTrackKit.CloseId ||
                !(entryWidth >= 3f && entryWidth <= 12f) || !(exitWidth >= 3f && exitWidth <= 12f))
                throw new ArgumentException("Choose a reusable road kit piece and supported widths.", nameof(kitId));
            Material material = Resources.Load<Material>("VehicleOpaqueMaterial");
            if (material == null) throw new InvalidOperationException("The road material template is missing.");
            var entry = new TrackSocket(0, 0, 0, spec.DiagonalOnly ? 1 : 0);
            var piece = new TrackPiecePlacement(spec, entry, InGameTrackKit.Exit(entry, spec),
                TrackRoadSurface.Standard, 0, string.Empty, entryWidth, exitWidth);
            var palette = new[] { material, material, material, material, material, material, material };
            return BuildPiece(parent, piece, 0, entryWidth, false, palette, new List<Renderer>(),
                new List<Mesh>());
        }

        private static GameObject BuildPiece(Transform parent, TrackPiecePlacement piece, int index, float roadWidth,
            bool legacy, Material[] materials, List<Renderer> renderers, List<Mesh> meshes)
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
                _ => materials[1]
            };
            TrackSurfaceKind surface = piece.Surface switch
            {
                TrackRoadSurface.Slick => TrackSurfaceKind.Metal,
                TrackRoadSurface.HighGrip => TrackSurfaceKind.Rubber,
                _ => TrackSurfaceKind.CuttingMat
            };
            float grip = piece.Surface switch
            {
                TrackRoadSurface.Slick => .72f,
                TrackRoadSurface.HighGrip => 1.15f,
                _ => 1f
            };

            if (legacy)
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
            else
            {
                Mesh mesh = BuildDeck(piece, roadWidth, origin, inverseRotation);
                meshes.Add(mesh);
                GameObject deck = new("Deck") { layer = DrivableLayer };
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
                Vector3 middle = Sample(piece, .5f);
                Vector3 side = Right(piece, .5f);
                float height = Mathf.Max(1f, middle.y);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 support = middle + side * (piece.WidthAt(.5f, roadWidth) * .5f + .35f) * sign;
                    support.y = height * .5f - .08f;
                    CreateBox(root, $"BridgeSupport_{index:000}_{sign}",
                        inverseRotation * (support - origin), inverseRotation, new Vector3(.45f, height, .45f),
                        materials[2], true, 0, TrackSurfaceKind.Metal, renderers);
                }
            }
            return root.gameObject;
        }

        private static Mesh BuildDeck(TrackPiecePlacement piece, float roadWidth, Vector3 origin,
            Quaternion inverseRotation)
        {
            const int sections = 24;
            var vertices = new Vector3[(sections + 1) * 4];
            var triangles = new List<int>(sections * 24 + 12);
            for (int section = 0; section <= sections; section++)
            {
                float u = section / (float)sections;
                Vector3 center = Sample(piece, u) - origin;
                Vector3 side = Right(piece, u) * (piece.WidthAt(u, roadWidth) * .5f);
                Vector3 halfDeck = Vector3.up * (RoadThickness * .5f);
                int vertex = section * 4;
                vertices[vertex] = inverseRotation * (center - side + halfDeck);
                vertices[vertex + 1] = inverseRotation * (center + side + halfDeck);
                vertices[vertex + 2] = inverseRotation * (center + side - halfDeck);
                vertices[vertex + 3] = inverseRotation * (center - side - halfDeck);
                if (section == sections) continue;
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
            triangles.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
            int last = sections * 4;
            triangles.AddRange(new[] { last, last + 2, last + 1, last, last + 3, last + 2 });
            var mesh = new Mesh { name = $"RoadDeck_{piece.PieceId}", vertices = vertices };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Transform[] BuildGrid(Transform parent, TrackPiecePlacement start,
            Material marker, List<Renderer> renderers)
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
                anchor.transform.SetLocalPositionAndRotation(roadPoint + Vector3.up * .72f, rotation);
                grid[i] = anchor.transform;
                CreateBox(parent, $"GridMark_{i + 1}", roadPoint + Vector3.up * .14f,
                    rotation, new Vector3(1.5f, .035f, 2f), marker, false, 0,
                    TrackSurfaceKind.Unclassified, renderers);
            }
            return grid;
        }

        private static RaceCheckpoint[] BuildCheckpoints(Transform parent, InGameTrackDraft draft,
            RaceManager race, Vector3[][] racingLine, Material marker, List<Renderer> renderers)
        {
            InGameTrackLayout layout = draft.Layout;
            var checkpoints = new RaceCheckpoint[layout.CheckpointCount];
            IReadOnlyList<TrackPiecePlacement> gates = layout.CheckpointPieces;
            var mainIndices = layout.MainRoute.Select((piece, index) => (piece.PieceId, index))
                .ToDictionary(value => value.PieceId, value => value.index);
            var pendingGuide = new List<Vector3>();
            int nextPiece = 0;
            int nextSample = 0;
            for (int i = 0; i < checkpoints.Length; i++)
            {
                bool final = !layout.IsLegacyCheckpoints && i == gates.Count;
                TrackPiecePlacement piece = final ? layout.MainRoute[^1] : gates[i];
                float u = layout.IsLegacyCheckpoints || final ? 1f : ManualCheckpointU;
                float width = piece.WidthAt(u, draft.RoadWidth) - .6f;
                Vector3 forward = Horizontal(Tangent(piece, u)).normalized;
                Quaternion rotation = Quaternion.LookRotation(forward, Vector3.up);
                Vector3 at = Sample(piece, u);
                GameObject recovery = new($"Recovery_{i:000}");
                recovery.transform.SetParent(parent, false);
                recovery.transform.SetLocalPositionAndRotation(Sample(piece, RecoveryU) + Vector3.up * .72f,
                    Quaternion.LookRotation(Horizontal(Tangent(piece, RecoveryU)).normalized, Vector3.up));
                GameObject trigger = new(final && layout.RaceFormat == TrackRaceFormat.PointToPoint
                    ? "Finish" : $"Checkpoint_{i:000}");
                trigger.transform.SetParent(parent, false);
                trigger.transform.SetLocalPositionAndRotation(at + Vector3.up * 1.2f, rotation);
                BoxCollider collider = trigger.AddComponent<BoxCollider>();
                collider.isTrigger = true;
                collider.size = new Vector3(width, 2.8f, 1f);
                RaceCheckpoint checkpoint = trigger.AddComponent<RaceCheckpoint>();
                checkpoint.Configure(race, i, recovery.transform);
                int pieceIndex = mainIndices[piece.PieceId];
                Vector3[] segment;
                if (layout.IsLegacyCheckpoints) segment = racingLine[pieceIndex];
                else
                {
                    int endSample = Mathf.RoundToInt(u * (racingLine[pieceIndex].Length - 1));
                    while (nextPiece <= pieceIndex)
                    {
                        Vector3[] samples = racingLine[nextPiece];
                        int end = nextPiece == pieceIndex ? endSample : samples.Length - 1;
                        for (int sample = nextSample; sample <= end; sample++)
                        {
                            Vector3 point = samples[sample];
                            if (pendingGuide.Count == 0 || (pendingGuide[^1] - point).sqrMagnitude > .0001f)
                                pendingGuide.Add(point);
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
                    pendingGuide.Clear();
                    pendingGuide.Add(segment[^1]);
                }
                trigger.AddComponent<AIBakedRacingLine>().Configure(segment);
                checkpoints[i] = checkpoint;
                CreateBox(parent, $"GateMark_{i:000}", at + Vector3.up * .15f, rotation,
                    new Vector3(width, .035f, .24f), marker, false, 0,
                    TrackSurfaceKind.Unclassified, renderers);
            }
            return checkpoints;
        }

        private static Vector3[] BuildPickups(Transform parent, IReadOnlyList<TrackPiecePlacement> route,
            Material marker, List<Renderer> renderers)
        {
            var pickups = new Vector3[4];
            for (int i = 0; i < pickups.Length; i++)
            {
                var (piece, u) = InGameTrackRouteValidator.PickupAnchor(route, i);
                Vector3 at = Sample(piece, u);
                pickups[i] = at + Vector3.up * .8f;
                CreateBox(parent, $"PickupPad_{i + 1}", at + Vector3.up * .14f,
                    Quaternion.identity, new Vector3(1.5f, .04f, 1.5f), marker, false, 0,
                    TrackSurfaceKind.Unclassified, renderers);
            }
            return pickups;
        }

        private static void BuildProps(Transform parent, InGameTrackDraft draft,
            Material[] materials, List<Renderer> renderers)
        {
            foreach (InGameTrackProp prop in draft.Props)
            {
                Vector3 road = InGameTrackRouteValidator.PropPosition(draft.Layout.Route[prop.RoutePiece],
                    prop, draft.RoadWidth);
                Vector3 scale = prop.Spec.Id switch
                {
                    "cardboard-crate" => new Vector3(1.6f, prop.Spec.Height, 1.6f),
                    "club-flag" => new Vector3(.25f, prop.Spec.Height, .25f),
                    _ => new Vector3(prop.Spec.Radius * 1.5f, prop.Spec.Height,
                        prop.Spec.Radius * 1.5f)
                };
                CreateBox(parent, "Prop_" + prop.Spec.Id,
                    road + Vector3.up * (scale.y * .5f + RoadThickness * .5f),
                    Quaternion.Euler(0f, prop.Yaw, 0f), scale, materials[2], prop.Spec.Collides,
                    0, TrackSurfaceKind.Unclassified, renderers);
            }
        }

        internal static Vector3 Sample(TrackPiecePlacement piece, float t)
        {
            Vector3 start = World(piece.Entry);
            Vector3 end = World(piece.Exit);
            Vector3 beginTangent = Direction(piece.Entry.Heading);
            Vector3 endTangent = Direction(piece.Exit.Heading);
            float distance = Vector3.Distance(Horizontal(start), Horizontal(end));
            float control = Mathf.Max(1f, distance * .32f);
            Vector3 p1 = start + beginTangent * control;
            Vector3 p2 = end - endTangent * control;
            float reverse = 1f - t;
            Vector3 result = reverse * reverse * reverse * start +
                3f * reverse * reverse * t * p1 +
                3f * reverse * t * t * p2 + t * t * t * end;
            result.y = Mathf.Lerp(start.y, end.y, t);
            return result;
        }

        internal static Vector3 Tangent(TrackPiecePlacement piece, float t) =>
            Sample(piece, Mathf.Min(1f, t + .005f)) - Sample(piece, Mathf.Max(0f, t - .005f));

        internal static Vector3 Right(TrackPiecePlacement piece, float u)
        {
            Vector3 forward = u <= 0f ? Direction(piece.Entry.Heading) :
                u >= 1f ? Direction(piece.Exit.Heading) : Horizontal(Tangent(piece, u)).normalized;
            return Vector3.Cross(Vector3.up, forward);
        }

        internal static Vector3 World(TrackSocket socket) =>
            new(socket.GridX * CellSize, .11f + socket.Level * LevelHeight, socket.GridZ * CellSize);

        private static Vector3 Direction(int heading) => heading switch
        {
            0 => Vector3.right, 1 => new Vector3(1f, 0f, -1f).normalized,
            2 => Vector3.back, 3 => new Vector3(-1f, 0f, -1f).normalized,
            4 => Vector3.left, 5 => new Vector3(-1f, 0f, 1f).normalized,
            6 => Vector3.forward, _ => new Vector3(1f, 0f, 1f).normalized
        };

        private static Vector3 Horizontal(Vector3 value) => new(value.x, 0f, value.z);

        private static Material[] CreatePalette(Material template, string themeId)
        {
            Color ground, road, trim;
            switch (themeId)
            {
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
                CloneMaterial(template, "Editor High Grip Road", Color.Lerp(road, Color.black, .3f))
            };
        }

        private static Material CloneMaterial(Material template, string name, Color color)
        {
            Material result = new(template) { name = name, color = color, enableInstancing = true };
            if (result.HasProperty("_BaseColor")) result.SetColor("_BaseColor", color);
            return result;
        }

        private static void CreateBox(Transform parent, string name, Vector3 position,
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
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
