using System;
using System.Collections.Generic;
using AI;
using Core;
using UnityEngine;

/// <summary>Builds race anchors and AI guidance from an editable scene's ordered main line.</summary>
internal static class TrackRaceAuthoring
{
    internal readonly struct Gate
    {
        internal readonly Vector3 Near;
        internal readonly float Width, Height, LateralOffset;
        internal readonly Vector3? Recovery;

        internal Gate(Vector3 near, float width, float height = 2.7f, float lateralOffset = 0f,
            Vector3? recovery = null)
        {
            Near = near;
            Width = width;
            Height = height;
            LateralOffset = lateralOffset;
            Recovery = recovery;
        }
    }

    internal static void Line(List<Vector3> route, Vector3 end)
    {
        Vector3 start = route[^1];
        int count = Mathf.CeilToInt(Vector3.Distance(start, end) / .52f);
        for (int i = 1; i <= count; i++) route.Add(Vector3.Lerp(start, end, i / (float)count));
    }

    internal static void Curve(List<Vector3> route, Vector3 first, Vector3 second, Vector3 end)
    {
        Vector3 start = route[^1];
        int count = Mathf.CeilToInt((Vector3.Distance(start, first) + Vector3.Distance(first, second) +
                                    Vector3.Distance(second, end)) / .48f);
        for (int i = 1; i <= count; i++)
        {
            float t = i / (float)count, d = 1 - t;
            route.Add(d * d * d * start + 3 * d * d * t * first +
                      3 * d * t * t * second + t * t * t * end);
        }
    }

    internal static int Nearest(IReadOnlyList<Vector3> route, Vector3 position)
    {
        int found = 0;
        for (int i = 1; i < route.Count - 1; i++)
            if ((route[i] - position).sqrMagnitude < (route[found] - position).sqrMagnitude) found = i;
        return found;
    }

    internal static Vector3 Direction(IReadOnlyList<Vector3> route, int index)
    {
        int count = route.Count - 1;
        return Vector3.ProjectOnPlane(route[(index + 1) % count] -
                                      route[(index + count - 1) % count], Vector3.up).normalized;
    }

    internal static Transform Node(Transform root, string name, Vector3 position, Quaternion rotation)
    {
        Transform item = new GameObject(name).transform;
        item.SetParent(root, false);
        item.SetLocalPositionAndRotation(position, rotation);
        return item;
    }

    internal static void Build(Transform root, RaceManager race, IReadOnlyList<Vector3> route,
        Gate[] gates, RaceCheckpoint[] checkpoints, Action<Transform, float> decorateGate)
    {
        if (gates.Length != checkpoints.Length)
            throw new ArgumentException("Gate definitions must match the declared checkpoint count.", nameof(gates));
        int count = route.Count - 1;
        int[] samples = Array.ConvertAll(gates, gate => Nearest(route, gate.Near));
        int travelledSamples = 0;
        for (int i = 0; i < gates.Length; i++)
        {
            int previous = samples[(i + gates.Length - 1) % gates.Length];
            int length = (samples[i] - previous + count) % count;
            if (length == 0)
                throw new InvalidOperationException("Consecutive checkpoints cannot use the same road sample.");
            travelledSamples += length;
        }
        if (travelledSamples != count)
            throw new InvalidOperationException("Checkpoints must follow a single lap of the main line.");

        for (int i = 0; i < gates.Length; i++)
        {
            Gate gate = gates[i];
            int point = samples[i];
            Quaternion heading = Quaternion.LookRotation(Direction(route, point));
            Vector3 crossing = route[point] + heading * (Vector3.right * gate.LateralOffset);
            int recoveryIndex = gate.Recovery.HasValue ? Nearest(route, gate.Recovery.Value) : point;
            Transform recovery = Node(root, $"Recovery {i + 1:00}", route[recoveryIndex],
                Quaternion.LookRotation(Direction(route, recoveryIndex)));
            Transform trigger = Node(root, $"Checkpoint {i + 1:00}",
                crossing + Vector3.up * (gate.Height * .5f - .12f), heading);
            var collider = trigger.gameObject.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(gate.Width, gate.Height, .85f);
            var checkpoint = trigger.gameObject.AddComponent<RaceCheckpoint>();
            checkpoint.Configure(race, i, recovery);
            checkpoints[i] = checkpoint;

            int previous = samples[(i + gates.Length - 1) % gates.Length];
            var guide = new List<Vector3> { route[previous] };
            for (int sample = (previous + 1) % count; sample != point; sample = (sample + 1) % count)
                guide.Add(route[sample]);
            guide.Add(route[point]);
            trigger.gameObject.AddComponent<AIBakedRacingLine>().Configure(guide.ToArray());
            if (i < gates.Length - 1)
                decorateGate(Node(trigger, "Paired checkpoint tape", Vector3.down * (gate.Height * .5f - .12f),
                    Quaternion.identity), gate.Width);
        }
    }
}
