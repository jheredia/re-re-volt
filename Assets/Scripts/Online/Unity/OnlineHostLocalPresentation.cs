using System;
using System.Collections.Generic;
using Core;
using AudioPresentation;
using Presentation;
using ReReVolt.Online.Contracts;
using UnityEngine;
using Vehicle;

namespace ReReVolt.Online.Unity
{
    /// <summary>Peer-local chase views of the host's real cars; never owns race or vehicle state.</summary>
    public sealed class OnlineHostLocalPresentation : MonoBehaviour
    {
        private sealed class LocalView
        {
            public ChaseCamera Chase;
            public VehiclePresentationResponseOwner Response;
            public uint PreferredTargetId;
            public uint WatchedTargetId;
        }

        private readonly List<Camera> cameras = new List<Camera>(4);
        private readonly Dictionary<uint, LocalView> localChases = new Dictionary<uint, LocalView>(4);
        private OnlineRaceHostWorld world;
        private GameObject content;

        public int LocalCameraCount => cameras.Count;

        public void Initialize(LobbySnapshot roster, string localPeer, OnlineRaceHostWorld world,
            PresentationResponseLevel cameraMotion = PresentationResponseLevel.Full)
        {
            if (content != null) throw new InvalidOperationException("Host views are already initialized.");
            if (roster == null || roster.Racers == null || string.IsNullOrWhiteSpace(localPeer) ||
                world == null || !world.IsInitialized)
                throw new ArgumentException("Host views require a locked roster and initialized host world.");
            var owned = new List<LobbyRacer>(4);
            foreach (LobbyRacer racer in roster.Racers)
                if (racer != null && !racer.Bot && string.Equals(racer.Peer, localPeer, StringComparison.Ordinal))
                    owned.Add(racer);
            owned.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            if (owned.Count == 0) throw new InvalidOperationException("The host must own a human racer.");

            try
            {
                this.world = world;
                content = new GameObject("Online Host Local Views " + roster.Round);
                content.transform.SetParent(transform, false);
                for (int i = 0; i < owned.Count; i++)
                {
                    if (!world.TryGetVehicle(owned[i].Id, out VehicleController vehicle) || vehicle == null)
                        throw new InvalidOperationException("A host camera requires its authoritative vehicle.");
                    GameObject cameraObject = new GameObject("Online Host Player Camera " + (i + 1));
                    cameraObject.transform.SetParent(content.transform, false);
                    Camera camera = cameraObject.AddComponent<Camera>();
                    camera.nearClipPlane = .1f;
                    camera.farClipPlane = 500f;
                    camera.fieldOfView = 65f;
                    camera.depth = 10 + i;
                    Viewport viewport = LocalPlayerRules.GetViewport(owned.Count, i);
                    camera.rect = new Rect(viewport.X, viewport.Y, viewport.Width, viewport.Height);
                    ChaseCamera chase = cameraObject.AddComponent<ChaseCamera>();
                    chase.SetMotionLevel(cameraMotion);
                    chase.Initialize(vehicle.transform);
                    cameraObject.AddComponent<NearCameraPresentationOcclusion>().Initialize(vehicle.transform);
                    VehicleImpactAudioEmitter emitter = vehicle.GetComponent<VehicleImpactAudioEmitter>() ??
                        vehicle.gameObject.AddComponent<VehicleImpactAudioEmitter>();
                    emitter.Configure(i, 0f);
                    VehiclePresentationResponseOwner response = cameraObject.AddComponent<VehiclePresentationResponseOwner>();
                    response.Initialize(i, chase, vehicle, vehicle.GetComponent<VehicleRecovery>(), world.Race, emitter);
                    response.SetLevels(cameraMotion, PresentationResponseLevel.Full);
                    localChases.Add(owned[i].Id, new LocalView { Chase = chase, Response = response });
                    cameras.Add(camera);
                }
                world.Race.RacerFinished += OnRacerFinished;
                world.Race.RacerProgressChanged += OnRacerProgressChanged;
            }
            catch
            {
                Shutdown();
                throw;
            }
        }

        public void Shutdown()
        {
            if (world != null && world.Race != null)
            {
                world.Race.RacerFinished -= OnRacerFinished;
                world.Race.RacerProgressChanged -= OnRacerProgressChanged;
            }
            world = null;
            localChases.Clear();
            cameras.Clear();
            if (content == null) return;
            content.SetActive(false);
            if (Application.isPlaying) Destroy(content); else DestroyImmediate(content);
            content = null;
        }

        private void OnRacerFinished(RacerState _)
        {
            RefreshSpectatorTargets();
        }

        private void OnRacerProgressChanged(RacerState _)
        {
            RefreshSpectatorTargets();
        }

        private void RefreshSpectatorTargets()
        {
            if (world == null) return;
            foreach (KeyValuePair<uint, LocalView> entry in localChases)
            {
                LocalView view = entry.Value;
                if (view.Chase == null || !world.TryGetSpectatorTarget(entry.Key, view.PreferredTargetId,
                        out uint targetId, out VehicleController target)) continue;
                if (view.PreferredTargetId != 0 && view.PreferredTargetId != targetId)
                    view.PreferredTargetId = 0;
                view.WatchedTargetId = targetId;
                if (view.Chase.FollowTarget != target.transform) Follow(view, target.transform);
            }
        }

        /// <summary>Peer-local camera command; it never changes host race state.</summary>
        public bool TryCycleTarget(uint localRacerId)
        {
            if (world == null || !localChases.TryGetValue(localRacerId, out LocalView view) ||
                view.Chase == null ||
                !world.TryGetNextSpectatorTarget(localRacerId, view.WatchedTargetId,
                    out uint targetId, out VehicleController target) || targetId == view.WatchedTargetId)
                return false;
            view.PreferredTargetId = targetId;
            view.WatchedTargetId = targetId;
            Follow(view, target.transform);
            return true;
        }

        private static void Follow(LocalView view, Transform target)
        {
            view.Chase.Initialize(target);
            view.Chase.GetComponent<NearCameraPresentationOcclusion>().Initialize(target);
        }

        public void PresentWeaponHit(uint targetId, Vector3 position)
        {
            if (localChases.TryGetValue(targetId, out LocalView view) && view.WatchedTargetId == 0)
                view.Response.PresentWeaponHit(position);
        }

        internal void BindControllerRumble(OnlineLocalInputSender input, PresentationResponseLevel level)
        {
            foreach (KeyValuePair<uint, LocalView> entry in localChases)
                if (input.TryGetPairedUser(entry.Key, out var user)) entry.Value.Response.ConfigureRumble(user, level);
        }

        internal void SetRumbleSuspended(bool suspended)
        {
            foreach (LocalView view in localChases.Values) view.Response.SetRumbleSuspended(suspended);
        }

        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
