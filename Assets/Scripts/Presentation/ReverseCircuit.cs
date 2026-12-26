using System;
using AI;
using UnityEngine;
using Core;

namespace Presentation
{
    /// <summary>Rebinds a loaded circuit in the opposite direction without changing the authored asset.</summary>
    internal static class ReverseCircuit
    {
        private const float RecoveryClearance = .58f;

        // The last gate stays at the start/finish line in both directions.
        internal static int ForwardGate(int reverseGate, int gateCount) =>
            reverseGate == gateCount - 1 ? reverseGate : gateCount - 2 - reverseGate;

        internal static int ForwardSegment(int reverseSegment, int gateCount) => gateCount - 1 - reverseSegment;

        internal static void Apply(GameObject root, RaceCheckpoint[] checkpoints, Transform[] grid,
            Transform[] recovery)
        {
            int count = checkpoints.Length;
            if (count == 0)
                throw new InvalidOperationException("Reverse racing requires a finish gate.");

            var lines = new AIBakedRacingLine[count];
            var reversed = new (Vector3[] points, bool[] verticalEdges, float speedLimit)[count];
            for (int i = 0; i < count; i++)
            {
                if (!checkpoints[i].TryGetComponent(out lines[i]) || lines[i].Count < 2)
                    throw new InvalidOperationException("Reverse racing requires a complete baked racing line.");
                reversed[ForwardSegment(i, count)] = lines[i].ReversedSamples();
            }

            Vector3[] departure = reversed[^1].points;
            Vector3 line = departure[^1];
            Vector3 forward = Vector3.ProjectOnPlane(departure[^2] - line, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f)
                throw new InvalidOperationException("Reverse racing requires a drivable start straight.");
            foreach (Transform anchor in grid)
            {
                // Place the whole grid on the approach side of the line in the new direction.
                float offset = Vector3.Dot(anchor.position - line, forward);
                if (offset < 0f) anchor.position -= 2f * offset * forward;
                anchor.rotation *= Quaternion.Euler(0f, 180f, 0f);
            }

            var ordered = (RaceCheckpoint[])checkpoints.Clone();
            var anchors = (Transform[])recovery.Clone();
            for (int i = 0; i < count; i++)
            {
                int gate = ForwardGate(i, count);
                checkpoints[i] = ordered[gate];
                recovery[i] = anchors[gate];
                AIBakedRacingLine guide = lines[gate];
                var (points, verticalEdges, speedLimit) = reversed[i];
                guide.Configure(points, verticalEdges);
                guide.MaximumSpeedKph = speedLimit;

                // A recovery must start beyond the gate just accepted and face the next one.
                Vector3[] outgoing = reversed[(i + 1) % count].points;
                Pose pose = RecoveryPose(outgoing, recovery[i].rotation);
                recovery[i].SetPositionAndRotation(pose.position, pose.rotation);
            }

            if (root.TryGetComponent(out TrackProgressGuide progress)) progress.SetReversed();
            if (root.TryGetComponent(out AIBranchCourse branches)) branches.enabled = false;
        }

        private static Pose RecoveryPose(Vector3[] outgoing, Quaternion previousRotation)
        {
            const float distanceFromGate = 2f;
            float remaining = distanceFromGate;
            Vector3 direction = -(previousRotation * Vector3.forward);
            Vector3 point = outgoing[0];
            for (int i = 1; i < outgoing.Length; i++)
            {
                Vector3 edge = outgoing[i] - outgoing[i - 1];
                float length = edge.magnitude;
                if (length < .001f) continue;
                direction = edge / length;
                point = outgoing[i - 1] + direction * Mathf.Min(remaining, length * (i == outgoing.Length - 1 ? .5f : 1f));
                if (remaining <= length) break;
                remaining -= length;
            }
            return new Pose(point + Vector3.up * RecoveryClearance, Quaternion.LookRotation(direction, Vector3.up));
        }
    }
}
