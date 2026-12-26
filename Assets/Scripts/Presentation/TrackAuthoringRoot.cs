using AI;
using System;
using System.Collections.Generic;
using System.Linq;
using Core;
using UnityEngine;

namespace Presentation
{
    /// <summary>
    /// Scene-authored data only. A later scene loader binds these references to the existing
    /// ITrackRuntime owners; this component never starts a race or owns multiplayer authority.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TrackAuthoringRoot : MonoBehaviour
    {
        [SerializeField] private string stableId = "custom-beta-track";
        [SerializeField] private string contentRevision = "beta-template-v1";
        [Min(1)][SerializeField] private int laps = 3;
        [SerializeField] private TrackRaceFormat raceFormat;
        [SerializeField] private LayerMask drivableMask = 1 << PrototypeCircuitBuilder.DrivableLayer;
        [Tooltip("Direction signs and markings hidden when this circuit is run in reverse.")]
        [SerializeField] private GameObject[] forwardDirectionSigns = Array.Empty<GameObject>();

        public string StableId => stableId;
        public string ContentRevision => contentRevision;
        public int Laps => laps;
        public TrackRaceFormat RaceFormat => raceFormat;
        public LayerMask DrivableMask => drivableMask;

        internal void HideForwardDirectionSigns()
        {
            foreach (GameObject sign in forwardDirectionSigns)
                if (sign != null && sign.transform.IsChildOf(transform) && sign != gameObject)
                    sign.SetActive(false);
        }

        public void Configure(string id, int lapCount)
        {
            Configure(id, lapCount, contentRevision);
        }

        public void Configure(string id, int lapCount, string revision)
        {
            Configure(id, lapCount, revision, raceFormat);
        }

        public void Configure(string id, int lapCount, string revision, TrackRaceFormat format)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A track needs a stable ID.", nameof(id));
            if (lapCount < 1) throw new ArgumentOutOfRangeException(nameof(lapCount));
            if (!RaceManager.IsValidRaceFormat(format, lapCount))
                throw new ArgumentException("The race format is invalid for the supplied lap count.", nameof(format));
            if (string.IsNullOrWhiteSpace(revision)) throw new ArgumentException("A track needs a content revision.", nameof(revision));
            stableId = id.Trim();
            laps = lapCount;
            raceFormat = format;
            contentRevision = revision.Trim();
        }

        /// <summary>Returns actionable authoring errors without changing the scene.</summary>
        public IReadOnlyList<string> Validate() => Validate(out _);

        internal IReadOnlyList<string> Validate(out int pickupCount)
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(stableId)) errors.Add("Set a non-empty stable track ID.");
            if (string.IsNullOrWhiteSpace(contentRevision)) errors.Add("Set a non-empty content revision.");
            if (!RaceManager.IsValidRaceFormat(raceFormat, laps))
                errors.Add("Set a valid race format and lap count. Point-to-point tracks have one run.");
            if (drivableMask.value == 0) errors.Add("Assign a non-empty drivable layer mask.");

            TrackAuthoringAnchor[] anchors = GetComponentsInChildren<TrackAuthoringAnchor>(true);
            pickupCount = anchors.Count(anchor => anchor.Kind == TrackAnchorKind.Pickup);
            ValidateAnchors(anchors, TrackAnchorKind.Grid, 4, errors);
            ValidateAnchors(anchors, TrackAnchorKind.Pickup, pickupCount, errors);

            RaceCheckpoint[] checkpoints = GetComponentsInChildren<RaceCheckpoint>(true);
            if (checkpoints.Length == 0) errors.Add("Place a race gate at the finish.");
            var checkpointIndices = new HashSet<int>();
            foreach (RaceCheckpoint checkpoint in checkpoints)
            {
                if (!checkpointIndices.Add(checkpoint.CheckpointIndex))
                    errors.Add($"Duplicate checkpoint index {checkpoint.CheckpointIndex}.");
                Collider trigger = checkpoint.GetComponent<Collider>();
                if (trigger == null || !trigger.isTrigger)
                    errors.Add($"Checkpoint '{checkpoint.name}' needs a trigger Collider.");
                else if (trigger.enabled)
                    errors.Add($"Checkpoint '{checkpoint.name}' trigger must be disabled in the authored scene; the host loader enables it after binding race authority.");
            }
            for (int index = 0; index < checkpoints.Length; index++)
                if (!checkpointIndices.Contains(index)) errors.Add($"Missing checkpoint index {index}.");
            ValidateAnchors(anchors, TrackAnchorKind.Recovery, checkpoints.Length, errors);

            if (TryGetComponent(out TrackProgressGuide progress) && !progress.TryPrepare(checkpoints.Length))
                errors.Add("The road progress guide does not match the route or required checkpoints.");

            if (TryGetComponent(out AIBranchCourse branchCourse) && branchCourse.enabled && !branchCourse.HasValidJumps())
                errors.Add("Check AI jump entry and gap piece IDs, travel-facing anchor poses, and speed settings.");

            TrackTimingSplit[] splits = GetComponentsInChildren<TrackTimingSplit>(true);
            if (splits.Length > 1) errors.Add("Use at most one shared timing split.");
            foreach (TrackTimingSplit split in splits)
            {
                if (split.NextCheckpointIndex < 0 || split.NextCheckpointIndex >= checkpoints.Length)
                    errors.Add("The timing split must be placed before a valid next checkpoint.");
                if (split.GetComponent<BoxCollider>() is not { isTrigger: true, enabled: false })
                    errors.Add("The timing split needs a disabled BoxCollider trigger in the authored scene.");
            }

            int drivableCount = 0;
            foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            {
                if ((drivableMask.value & (1 << collider.gameObject.layer)) == 0) continue;
                drivableCount++;
                if (collider.isTrigger)
                    errors.Add($"Drivable collider '{collider.name}' must not be a trigger.");
                TrackSurfaceMarker marker = collider.GetComponentInParent<TrackSurfaceMarker>(true);
                if (marker == null || marker.Kind == TrackSurfaceKind.Unclassified)
                    errors.Add($"Drivable collider '{collider.name}' needs a classified TrackSurfaceMarker.");
            }
            if (drivableCount == 0) errors.Add("Place at least one marked drivable collider on the drivable layer.");
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                if (renderer is not MeshRenderer &&
                    renderer.GetComponent<TrackAuthoringVisual>() is { OutlineEligible: true })
                    errors.Add($"Renderer '{renderer.name}' needs a MeshRenderer to use ink outlines.");
            if (GetComponentInChildren<Camera>(true) != null || GetComponentInChildren<AudioListener>(true) != null)
                errors.Add("Track scene must not contain a Camera or AudioListener.");
            if (GetComponentInChildren<RaceManager>(true) != null || GetComponentInChildren<GameBootstrap>(true) != null)
                errors.Add("Track scene must not contain a RaceManager or GameBootstrap.");
            return errors;
        }

        private static void ValidateAnchors(TrackAuthoringAnchor[] anchors, TrackAnchorKind kind,
            int expectedCount, List<string> errors)
        {
            var seen = new HashSet<int>();
            int count = 0;
            foreach (TrackAuthoringAnchor anchor in anchors)
            {
                if (anchor.Kind != kind) continue;
                count++;
                if (!seen.Add(anchor.Index)) errors.Add($"Duplicate {kind} anchor index {anchor.Index}.");
                if (anchor.Index >= expectedCount)
                    errors.Add($"{kind} anchor index {anchor.Index} exceeds {expectedCount - 1}.");
            }
            if (count != expectedCount)
                errors.Add($"Expected {expectedCount} {kind} anchors; found {count}.");
            for (int index = 0; index < expectedCount; index++)
                if (!seen.Contains(index)) errors.Add($"Missing {kind} anchor index {index}.");
        }
    }
}
