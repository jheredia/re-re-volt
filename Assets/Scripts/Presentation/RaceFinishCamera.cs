using System.Collections.Generic;
using Core;
using UnityEngine;
using Vehicle;

namespace Presentation
{
    /// <summary>Records bounded local highlights for the winning car.</summary>
    internal sealed class RaceFinishCamera
    {
        private const int FinishSampleCount = 41;
        private const int TracksideSampleCount = 81;
        private const float Step = .05f;
        private readonly Dictionary<RacerState, Recording> recordings = new(4);
        private readonly VisualStyleController style;
        private readonly CameraFeedbackTuning tuning;
        private TracksideReplay trackside;
        private Recording winner;
        private bool tracksidePlayback;
        private Renderer[] hidden;
        private bool[] previousVisibility;
        private Renderer[] previewRenderers;
        private GameObject preview;
        private VehicleFamilyVisual replayVisual;
        private ChaseCamera chase;
        private Vector3 finishFocus;
        private float startedAt, nextSample, yaw, pitch, distance, heading;
        private bool replay;

        internal RaceFinishCamera(VisualStyleController visualStyle)
        {
            style = visualStyle;
            tuning = CameraFeedbackTuning.Shared;
        }

        private sealed class PoseClip
        {
            private readonly Pose[] poses;
            private int next, count;
            internal bool CanReplay => count > 1;
            internal float Duration => (count - 1) * Step;

            internal PoseClip(int sampleCount) => poses = new Pose[sampleCount];

            internal void Clear() => count = 0;

            internal void Add(Pose pose)
            {
                if (count > 0 && (Read(count - 1).position - pose.position).sqrMagnitude > 36f)
                    Clear(); // Recovery cuts must never interpolate across the track.
                poses[next] = pose;
                next = (next + 1) % poses.Length;
                count = Mathf.Min(count + 1, poses.Length);
            }

            private Pose Read(int index) => poses[(next - count + poses.Length + index) % poses.Length];

            internal Pose At(float seconds)
            {
                float step = Mathf.Clamp(seconds / Step, 0f, count - 1);
                int index = Mathf.FloorToInt(step);
                Pose first = Read(index);
                Pose second = Read(Mathf.Min(index + 1, count - 1));
                return new Pose(Vector3.Lerp(first.position, second.position, step - index),
                    Quaternion.Slerp(first.rotation, second.rotation, step - index));
            }

            internal float ForwardSpeed(float seconds, Pose pose)
            {
                Pose ahead = At(seconds + Step);
                return Vector3.Dot(ahead.position - pose.position, pose.rotation * Vector3.forward) / Step;
            }
        }

        private sealed class Recording
        {
            internal readonly PoseClip Finish = new(FinishSampleCount);
            internal readonly PoseClip[] Trackside;
            internal readonly Transform Source;
            internal readonly VehicleFamilyId Family;
            private int activeShot = -1;

            internal Recording(Transform source, int shotCount)
            {
                Source = source;
                VehicleFamilyVisual visual = source.GetComponent<VehicleFamilyVisual>();
                Family = visual != null ? visual.FamilyId : VehicleFamilyCatalog.DefaultId;
                Trackside = new PoseClip[shotCount];
            }

            internal void Add(Pose pose, int shotIndex)
            {
                Finish.Add(pose);
                if (shotIndex >= 0)
                {
                    PoseClip clip = Trackside[shotIndex] ??= new PoseClip(TracksideSampleCount);
                    if (shotIndex != activeShot)
                    {
                        clip.Clear();
                        // A recovery to an earlier camera starts a new pass through the downstream shots.
                        for (int i = shotIndex + 1; i < Trackside.Length; i++) Trackside[i]?.Clear();
                    }
                    clip.Add(pose);
                }
                activeShot = shotIndex;
            }
        }

        internal bool Active => chase != null;
        internal bool InReplay => Active && replay;
        internal bool CanReplay => winner?.Finish.CanReplay == true;
        internal bool InTracksideReplay => Active && tracksidePlayback;
        internal bool CanFrame => winner != null && winner.Source != null;

        internal void SetTrackside(TracksideReplay authoredShots)
        {
            Reset();
            trackside = authoredShots != null && authoredShots.isActiveAndEnabled ? authoredShots : null;
        }

        internal bool ShouldRecord(float now)
        {
            if (now < nextSample) return false;
            nextSample = now + Step;
            return true;
        }

        internal void Record(RacerState racer, Transform source, bool finishing = false)
        {
            if (racer == null || source == null || (racer.IsFinished && !finishing)) return;
            if (!recordings.TryGetValue(racer, out Recording capture))
            {
                capture = new Recording(source, trackside != null ? trackside.Shots.Count : 0);
                recordings.Add(racer, capture);
            }
            capture.Add(new Pose(source.position, source.rotation), trackside != null ? trackside.ShotAt(source.position) : -1);
            if (finishing && racer.FinishPosition == 1) winner = capture;
        }

        internal bool Open(ChaseCamera camera, bool playReplay)
        {
            if (Active || !CanFrame || camera == null || (playReplay && !CanReplay)) return false;
            Pose finish = winner.Finish.At(winner.Finish.Duration);
            preview = PrototypeVehicleFactory.CreatePresentationProxy(finish, winner.Family);
            preview.name = "Club Finish Highlight";
            replayVisual = preview.GetComponent<VehicleFamilyVisual>();
            CopyPaint(winner.Source.GetComponent<VehicleFamilyVisual>(), replayVisual);
            previewRenderers = preview.GetComponentsInChildren<Renderer>(true);
            if (style != null)
                foreach (Renderer renderer in previewRenderers)
                    style.RegisterRenderer(renderer, renderer is MeshRenderer, outlineWidth: PrototypeVehicleFactory.InkOutlineWidth);
            hidden = winner.Source.GetComponentsInChildren<Renderer>(true);
            previousVisibility = new bool[hidden.Length];
            for (int i = 0; i < hidden.Length; i++)
            {
                previousVisibility[i] = hidden[i].forceRenderingOff;
                hidden[i].forceRenderingOff = true;
            }
            chase = camera;
            chase.enabled = false;
            chase.GetComponent<NearCameraPresentationOcclusion>()?.Initialize(preview.transform);
            replay = playReplay;
            tracksidePlayback = playReplay && trackside != null && winner.Trackside.Length > 0 &&
                winner.Trackside[^1]?.CanReplay == true;
            startedAt = Time.unscaledTime;
            yaw = tuning.finish.yaw;
            pitch = tuning.finish.pitch;
            distance = tuning.finish.distance;
            finishFocus = finish.position + Vector3.up * tuning.finish.aimHeight;
            Vector3 forward = finish.rotation * Vector3.forward;
            heading = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            Update(Vector2.zero, 0f);
            return true;
        }

        private static void CopyPaint(VehicleFamilyVisual source, VehicleFamilyVisual destination)
        {
            if (source == null || destination == null) return;
            IReadOnlyList<Renderer> originals = source.ColorableBodyRenderers;
            IReadOnlyList<Renderer> copies = destination.ColorableBodyRenderers;
            var paint = new MaterialPropertyBlock();
            for (int index = 0; index < Mathf.Min(originals.Count, copies.Count); index++)
            {
                if (originals[index] == null || copies[index] == null) continue;
                originals[index].GetPropertyBlock(paint);
                copies[index].SetPropertyBlock(paint);
            }
        }

        // False when playback has finished. Photo framing remains until the player exits.
        internal bool Update(Vector2 orbit, float zoom)
        {
            if (!Active || preview == null) return false;
            CameraFeedbackTuning.FinishSettings shot = tuning.finish;
            float playback = (Time.unscaledTime - startedAt) * shot.replaySpeed;
            float endHold = shot.replayEndHoldSeconds * shot.replaySpeed;
            if (tracksidePlayback) return PlayTrackside(playback, endHold);
            PoseClip clip = winner.Finish;
            if (replay && playback > clip.Duration + endHold) return false;
            Pose pose = clip.At(replay ? playback : clip.Duration);
            preview.transform.SetPositionAndRotation(pose.position, pose.rotation);
            if (replay)
                replayVisual?.SetRemoteWheelMotion(clip.ForwardSpeed(playback, pose) * shot.replaySpeed, 0f);
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            yaw = Mathf.Repeat(yaw + orbit.x * dt * 100f, 360f);
            pitch = Mathf.Clamp(pitch + orbit.y * dt * 72f, 5f, 78f);
            distance = Mathf.Clamp(distance + zoom * dt * 3f, 2.1f, 9f);
            Vector3 offset = Quaternion.Euler(-pitch, yaw + heading, 0f) * Vector3.forward * distance;
            Vector3 focus = pose.position + Vector3.up * shot.aimHeight;
            if (replay) offset = Vector3.ClampMagnitude(finishFocus + offset - focus, shot.replayMaximumDistance);
            chase.FrameShowcase(focus, offset, shot.fieldOfView);
            return true;
        }

        private bool PlayTrackside(float playback, float endHold)
        {
            if (trackside == null) return false;
            for (int i = 0; i < winner.Trackside.Length; i++)
            {
                PoseClip clip = winner.Trackside[i];
                TracksideReplay.Shot shot = trackside.Shots[i];
                if (clip?.CanReplay != true || shot?.CameraPosition == null) continue;
                float duration = clip.Duration + (i == winner.Trackside.Length - 1 ? endHold : 0f);
                if (playback > duration)
                {
                    playback -= duration;
                    continue;
                }

                Pose pose = clip.At(playback);
                preview.transform.SetPositionAndRotation(pose.position, pose.rotation);
                replayVisual?.SetRemoteWheelMotion(clip.ForwardSpeed(playback, pose) * tuning.finish.replaySpeed, 0f);
                Vector3 focus = pose.position + Vector3.up * tuning.finish.aimHeight;
                chase.FrameTrackside(shot.CameraPosition.position, focus, shot.FieldOfView);
                return true;
            }
            return false;
        }

        internal void Close()
        {
            if (chase != null)
            {
                chase.GetComponent<NearCameraPresentationOcclusion>()?.Initialize(chase.FollowTarget);
                chase.enabled = true;
                chase.SnapToTarget();
            }
            if (hidden != null)
                for (int i = 0; i < hidden.Length; i++)
                    if (hidden[i] != null) hidden[i].forceRenderingOff = previousVisibility[i];
            if (previewRenderers != null && style != null)
                foreach (Renderer renderer in previewRenderers) style.UnregisterRenderer(renderer);
            if (preview != null)
            {
                preview.SetActive(false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(preview);
                else UnityEngine.Object.DestroyImmediate(preview);
            }
            chase = null;
            hidden = previewRenderers = null;
            previousVisibility = null;
            preview = null;
            replayVisual = null;
            tracksidePlayback = false;
        }

        internal void Reset()
        {
            Close();
            winner = null;
            recordings.Clear();
            nextSample = 0f;
        }
    }
}
