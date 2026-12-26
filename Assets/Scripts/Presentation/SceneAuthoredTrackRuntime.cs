using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using Vehicle;

namespace Presentation
{
    public enum SceneTrackMode { Authoritative, VisualOnly }

    /// <summary>An inactive, validated scene owned by one peer until round composition.</summary>
    public sealed class SceneAuthoredTrackPreload : IDisposable
    {
        private Scene scene;
        private GameObject root;
        private bool taken;

        private SceneAuthoredTrackPreload(Scene scene, GameObject root)
        { this.scene = scene; this.root = root; }

        public bool IsReady => !taken && scene.IsValid() && scene.isLoaded && root != null;

        public static async Task<SceneAuthoredTrackPreload> LoadAsync(string scenePath,
            string expectedId, string expectedRevision, CancellationToken cancellation = default,
            TrackRaceFormat expectedRaceFormat = TrackRaceFormat.Circuit)
        {
            await Awaitable.MainThreadAsync();
            cancellation.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(scenePath) || string.IsNullOrWhiteSpace(expectedId) ||
                string.IsNullOrWhiteSpace(expectedRevision))
                throw new ArgumentException("A scene path, stable track ID and content revision are required.");
            // Unity serializes additive scene activation; local UDP tests can run both
            // peers in one process, so queue their loads rather than reject the second.
            while (!SceneAuthoredTrackRuntime.TryBeginLoad(scenePath))
            {
                cancellation.ThrowIfCancellationRequested();
                await Awaitable.NextFrameAsync();
            }
            Scene loaded = default;
            try
            {
                var before = new HashSet<Scene>();
                for (int i = 0; i < SceneManager.sceneCount; i++) before.Add(SceneManager.GetSceneAt(i));
                AsyncOperation operation = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Additive);
                if (operation == null) throw new InvalidOperationException("Could not load authored track: " + scenePath);
                while (!operation.isDone) await Awaitable.NextFrameAsync();
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    Scene candidate = SceneManager.GetSceneAt(i);
                    if (candidate.isLoaded && candidate.path == scenePath && !before.Contains(candidate))
                    { loaded = candidate; break; }
                }
                if (!loaded.IsValid()) throw new InvalidOperationException("Could not identify loaded track scene.");
                GameObject[] roots = loaded.GetRootGameObjects();
                if (roots.Length != 1 || roots[0].GetComponent<TrackAuthoringRoot>() == null)
                    throw new InvalidOperationException("Authored track scene has no unique track root.");
                GameObject root = roots[0];
                root.SetActive(false);
                cancellation.ThrowIfCancellationRequested();
                TrackAuthoringRoot authoring = root.GetComponent<TrackAuthoringRoot>();
                if (!string.Equals(authoring.StableId, expectedId, StringComparison.Ordinal))
                    throw new InvalidOperationException("Authored scene track ID mismatch.");
                if (!string.Equals(authoring.ContentRevision, expectedRevision, StringComparison.Ordinal))
                    throw new InvalidOperationException("Authored scene content revision mismatch.");
                if (authoring.RaceFormat != expectedRaceFormat)
                    throw new InvalidOperationException("Authored scene race format mismatch.");
                IReadOnlyList<string> errors = authoring.Validate();
                if (errors.Count != 0)
                    throw new InvalidOperationException("Authored scene invalid: " + string.Join("; ", errors));
                return new SceneAuthoredTrackPreload(loaded, root);
            }
            catch
            {
                if (loaded.IsValid() && loaded.isLoaded)
                {
                    AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
                    if (unload != null) while (!unload.isDone) await Awaitable.NextFrameAsync();
                }
                throw;
            }
            finally { SceneAuthoredTrackRuntime.EndLoad(scenePath); }
        }

        public SceneAuthoredTrackRuntime Bind(string expectedId, RaceManager race,
            VisualStyleController style, SceneTrackMode mode, bool reversed = false)
        {
            if (!IsReady) throw new InvalidOperationException("Authored track preload is not ready.");
            // BindLoadedScene disables every client collider before activating the root.
            SceneAuthoredTrackRuntime runtime = SceneAuthoredTrackRuntime.BindLoadedScene(scene,
                expectedId, race, style, mode, reversed);
            taken = true;
            root.SetActive(true);
            root = null;
            scene = default;
            return runtime;
        }

        public void Dispose()
        {
            if (taken) return;
            if (root != null) root.SetActive(false);
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            root = null;
            scene = default;
        }
    }

    /// <summary>
    /// Owns one additively loaded, Editor-authored track scene. The existing code-built
    /// tracks keep their synchronous ITrackRuntime construction path.
    /// </summary>
    public sealed class SceneAuthoredTrackRuntime : ITrackRuntime
    {
        private static readonly HashSet<string> LoadingPaths = new(StringComparer.Ordinal);
        internal static bool TryBeginLoad(string path) => LoadingPaths.Add(path);
        internal static void EndLoad(string path) => LoadingPaths.Remove(path);

        private readonly Scene scene;
        private readonly VisualStyleController visualStyle;
        private readonly Renderer[] registeredRenderers;
        private readonly RaceCheckpoint[] checkpoints;
        private readonly Transform[] grid;
        private readonly Vector3[] pickupPositions;
        private bool disposed;

        private SceneAuthoredTrackRuntime(Scene loadedScene, TrackAuthoringRoot authoring,
            Transform[] gridAnchors, RaceCheckpoint[] orderedCheckpoints, Vector3[] pickups,
            VisualStyleController style, Renderer[] registered, CameraObstacleMap cameraObstacles)
        {
            scene = loadedScene;
            Root = authoring.gameObject;
            grid = gridAnchors;
            checkpoints = orderedCheckpoints;
            pickupPositions = pickups;
            DrivableMask = authoring.DrivableMask;
            visualStyle = style;
            registeredRenderers = registered;
            CameraObstacles = cameraObstacles;
        }

        public GameObject Root { get; private set; }
        public Transform[] Grid => grid;
        public RaceCheckpoint[] Checkpoints => checkpoints;
        public LayerMask DrivableMask { get; }
        public IReadOnlyList<Vector3> PickupPositions => pickupPositions;
        public AsyncOperation UnloadOperation { get; private set; }
        public CameraObstacleMap CameraObstacles { get; }

        /// <summary>
        /// Loads a scene already included in the player build. Cancellation waits for Unity's
        /// non-cancelable load to finish, then unloads it before returning the cancellation.
        /// </summary>
        public static async Task<SceneAuthoredTrackRuntime> LoadAsync(string scenePath,
            string expectedId, string expectedRevision, RaceManager race, VisualStyleController style,
            SceneTrackMode mode, CancellationToken cancellationToken = default, bool reversed = false)
        {
            if (string.IsNullOrWhiteSpace(scenePath)) throw new ArgumentException("A track scene path is required.", nameof(scenePath));
            if (string.IsNullOrWhiteSpace(expectedRevision))
                throw new ArgumentException("A track content revision is required.", nameof(expectedRevision));
            await Awaitable.MainThreadAsync();
            if (!Application.isPlaying) throw new InvalidOperationException("Load authored track scenes during Play mode.");
            cancellationToken.ThrowIfCancellationRequested();
            if (!LoadingPaths.Add(scenePath))
                throw new InvalidOperationException("This track scene is already loading: " + scenePath);

            var before = new HashSet<Scene>();
            for (int index = 0; index < SceneManager.sceneCount; index++)
                before.Add(SceneManager.GetSceneAt(index));
            Scene loaded = default;
            try
            {
                AsyncOperation load = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Additive);
                if (load == null)
                    throw new InvalidOperationException("Unity could not load the authored track scene: " + scenePath);
                while (!load.isDone) await Awaitable.NextFrameAsync();
                for (int index = 0; index < SceneManager.sceneCount; index++)
                {
                    Scene candidate = SceneManager.GetSceneAt(index);
                    if (candidate.isLoaded && candidate.path == scenePath && !before.Contains(candidate))
                    {
                        loaded = candidate;
                        break;
                    }
                }
                if (!loaded.IsValid())
                    throw new InvalidOperationException("Loaded track scene could not be identified: " + scenePath);
                GameObject[] roots = loaded.GetRootGameObjects();
                if (roots.Length != 1 || !roots[0].TryGetComponent(out TrackAuthoringRoot authoring) ||
                    !string.Equals(authoring.ContentRevision, expectedRevision, StringComparison.Ordinal))
                    throw new InvalidOperationException("Loaded track scene content revision differs from its catalog entry.");
                cancellationToken.ThrowIfCancellationRequested();
                return BindLoadedScene(loaded, expectedId, race, style, mode, reversed);
            }
            catch
            {
                if (loaded.IsValid() && loaded.isLoaded)
                {
                    AsyncOperation unload = SceneManager.UnloadSceneAsync(loaded);
                    if (unload != null)
                        while (!unload.isDone) await Awaitable.NextFrameAsync();
                }
                throw;
            }
            finally { LoadingPaths.Remove(scenePath); }
        }

        /// <summary>
        /// Binds a scene already loaded by the caller. This also lets Editor PlayMode tests
        /// validate the asset before it is added to the player build scene list. A failed
        /// binding leaves scene unloading to the caller; it never starts race authority.
        /// </summary>
        public static SceneAuthoredTrackRuntime BindLoadedScene(Scene loadedScene,
            string expectedId, RaceManager race, VisualStyleController style, SceneTrackMode mode,
            bool reversed = false)
        {
            if (!loadedScene.IsValid() || !loadedScene.isLoaded)
                throw new ArgumentException("A loaded track scene is required.", nameof(loadedScene));
            if (string.IsNullOrWhiteSpace(expectedId))
                throw new ArgumentException("An expected stable track ID is required.", nameof(expectedId));
            if (!Enum.IsDefined(typeof(SceneTrackMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            if (mode == SceneTrackMode.Authoritative && race == null)
                throw new ArgumentNullException(nameof(race));
            if (mode == SceneTrackMode.VisualOnly && race != null)
                throw new ArgumentException("Visual-only tracks cannot own a RaceManager.", nameof(race));

            GameObject[] roots = loadedScene.GetRootGameObjects();
            if (roots.Length != 1 || roots[0].GetComponent<TrackAuthoringRoot>() == null)
                throw new InvalidOperationException("A track scene needs exactly one TrackAuthoringRoot as its only scene root.");
            TrackAuthoringRoot authoring = roots[0].GetComponent<TrackAuthoringRoot>();
            if (!string.Equals(authoring.StableId, expectedId, StringComparison.Ordinal))
                throw new InvalidOperationException("The loaded track ID differs from the selected track ID.");
            IReadOnlyList<string> errors = authoring.Validate(out int pickupCount);
            if (errors.Count != 0)
                throw new InvalidOperationException("Authored track validation failed: " + string.Join("; ", errors));
            if (reversed && authoring.RaceFormat != TrackRaceFormat.Circuit)
                throw new InvalidOperationException("Only circuits have a shared start and finish in reverse.");

            RaceCheckpoint[] found = authoring.GetComponentsInChildren<RaceCheckpoint>(true);
            if (mode == SceneTrackMode.Authoritative &&
                (race.RaceFormat != authoring.RaceFormat || race.TotalLaps != authoring.Laps ||
                 race.CheckpointCount != found.Length))
                throw new InvalidOperationException("Race rules do not match the authored track format and checkpoints.");

            var ordered = new RaceCheckpoint[found.Length];
            foreach (RaceCheckpoint checkpoint in found) ordered[checkpoint.CheckpointIndex] = checkpoint;
            Transform[] grid = OrderedAnchors(authoring, TrackAnchorKind.Grid, 4);
            Transform[] recovery = OrderedAnchors(authoring, TrackAnchorKind.Recovery, ordered.Length);
            Transform[] pickup = OrderedAnchors(authoring, TrackAnchorKind.Pickup, pickupCount);
            var pickupPositions = new Vector3[pickup.Length];
            for (int index = 0; index < pickup.Length; index++) pickupPositions[index] = pickup[index].position;

            CameraObstacleMap cameraObstacles = mode == SceneTrackMode.VisualOnly
                ? CameraObstacleMap.Capture(authoring.transform) : null;
            var registered = new List<Renderer>();
            try
            {
                if (reversed)
                {
                    ReverseCircuit.Apply(authoring.gameObject, ordered, grid, recovery);
                    authoring.HideForwardDirectionSigns();
                }
                if (mode == SceneTrackMode.VisualOnly)
                    foreach (Collider collider in authoring.GetComponentsInChildren<Collider>(true))
                        collider.enabled = false;

                if (style != null)
                    foreach (Renderer renderer in authoring.GetComponentsInChildren<Renderer>(true))
                    {
                        TrackAuthoringVisual visual = renderer.GetComponent<TrackAuthoringVisual>();
                        if (visual == null && renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue;
                        if (style.RegisterRenderer(renderer, visual != null && visual.OutlineEligible,
                                visual != null && visual.PreserveSourceMaterial, visual != null ? visual.OutlineWidth : 0f))
                            registered.Add(renderer);
                    }

                for (int index = 0; index < ordered.Length; index++)
                {
                    RaceCheckpoint checkpoint = ordered[index];
                    checkpoint.Configure(mode == SceneTrackMode.Authoritative ? race : null, index, recovery[index], reversed);
                    checkpoint.GetComponent<Collider>().enabled = mode == SceneTrackMode.Authoritative;
                }

                foreach (TrackTimingSplit split in authoring.GetComponentsInChildren<TrackTimingSplit>(true))
                {
                    if (reversed) split.Reverse(ordered.Length);
                    split.Bind(mode == SceneTrackMode.Authoritative ? race : null);
                }

                foreach (TrackConveyor conveyor in authoring.GetComponentsInChildren<TrackConveyor>(true))
                    conveyor.Bind(mode == SceneTrackMode.Authoritative ? race : null);
                foreach (TrackSweeper sweeper in authoring.GetComponentsInChildren<TrackSweeper>(true))
                    sweeper.Bind(mode == SceneTrackMode.Authoritative ? race : null);
                foreach (TrackSlalomPole pole in authoring.GetComponentsInChildren<TrackSlalomPole>(true))
                    pole.Bind(mode == SceneTrackMode.Authoritative ? race : null);
                foreach (TrackFoamChicaneBlock block in authoring.GetComponentsInChildren<TrackFoamChicaneBlock>(true))
                    block.Bind(mode == SceneTrackMode.Authoritative ? race : null);
                foreach (TrackTeeterBridge bridge in authoring.GetComponentsInChildren<TrackTeeterBridge>(true))
                    bridge.Bind(mode == SceneTrackMode.Authoritative ? race : null);
                foreach (TrackJumpRecovery jump in authoring.GetComponentsInChildren<TrackJumpRecovery>(true))
                    jump.Bind(mode == SceneTrackMode.Authoritative && !reversed ? race : null);
                foreach (TrackVerticalLoop loop in authoring.GetComponentsInChildren<TrackVerticalLoop>(true))
                    loop.Bind(mode == SceneTrackMode.Authoritative ? race : null);

                return new SceneAuthoredTrackRuntime(loadedScene, authoring, grid, ordered,
                    pickupPositions, style, registered.ToArray(), cameraObstacles);
            }
            catch
            {
                cameraObstacles?.Dispose();
                foreach (RaceCheckpoint checkpoint in ordered)
                    if (checkpoint != null) checkpoint.GetComponent<Collider>().enabled = false;
                foreach (TrackConveyor conveyor in authoring.GetComponentsInChildren<TrackConveyor>(true))
                    conveyor.Bind(null);
                foreach (TrackSweeper sweeper in authoring.GetComponentsInChildren<TrackSweeper>(true))
                    sweeper.Bind(null);
                foreach (TrackSlalomPole pole in authoring.GetComponentsInChildren<TrackSlalomPole>(true))
                    pole.Bind(null);
                foreach (TrackFoamChicaneBlock block in authoring.GetComponentsInChildren<TrackFoamChicaneBlock>(true))
                    block.Bind(null);
                foreach (TrackTeeterBridge bridge in authoring.GetComponentsInChildren<TrackTeeterBridge>(true))
                    bridge.Bind(null);
                foreach (TrackJumpRecovery jump in authoring.GetComponentsInChildren<TrackJumpRecovery>(true))
                    jump.Bind(null);
                foreach (TrackVerticalLoop loop in authoring.GetComponentsInChildren<TrackVerticalLoop>(true))
                    loop.Bind(null);
                if (style != null)
                    for (int index = registered.Count - 1; index >= 0; index--)
                        style.UnregisterRenderer(registered[index]);
                throw;
            }
        }

        private static Transform[] OrderedAnchors(TrackAuthoringRoot root, TrackAnchorKind kind, int count)
        {
            var result = new Transform[count];
            foreach (TrackAuthoringAnchor anchor in root.GetComponentsInChildren<TrackAuthoringAnchor>(true))
                if (anchor.Kind == kind) result[anchor.Index] = anchor.transform;
            return result;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            CameraObstacles?.Dispose();
            if (Root != null) Root.SetActive(false);
            for (int index = 0; index < checkpoints.Length; index++)
            {
                RaceCheckpoint checkpoint = checkpoints[index];
                if (checkpoint == null) continue;
                checkpoint.GetComponent<Collider>().enabled = false;
                checkpoint.Configure(null, checkpoint.CheckpointIndex);
            }
            if (visualStyle != null)
                for (int index = registeredRenderers.Length - 1; index >= 0; index--)
                    visualStyle.UnregisterRenderer(registeredRenderers[index]);
            if (scene.IsValid() && scene.isLoaded)
                UnloadOperation = SceneManager.UnloadSceneAsync(scene);
            Root = null;
        }

        public async Task DisposeAsync()
        {
            await Awaitable.MainThreadAsync();
            Dispose();
            AsyncOperation unload = UnloadOperation;
            if (unload != null)
                while (!unload.isDone) await Awaitable.NextFrameAsync();
        }
    }
}
