using System;
using System.Collections.Generic;

namespace Presentation
{
    public enum TrackSignDirection { None, Left, Straight, Right }

    public sealed class InGameTrackPropSpec
    {
        internal InGameTrackPropSpec(string id, float radius, float height, bool collides,
            TrackSignDirection signDirection = TrackSignDirection.None)
        { Id = id; Radius = radius; Height = height; Collides = collides; SignDirection = signDirection; }

        public string Id { get; }
        public float Radius { get; }
        public float Height { get; }
        public bool Collides { get; }
        public TrackSignDirection SignDirection { get; }
        public bool IsPickupSpawn => Id == InGameTrackPropKit.PickupSpawnId;
        public bool IsConveyor => Id == InGameTrackPropKit.ConveyorId;
        public bool IsSweeper => Id == InGameTrackPropKit.SweeperId;
        public bool IsSlalomPole => Id == InGameTrackPropKit.SlalomPoleId;
        public bool IsFoamChicaneBlock => Id == InGameTrackPropKit.FoamChicaneBlockId;
        public bool IsTeeterBridge => Id == InGameTrackPropKit.TeeterBridgeId;
        public bool IsRamp => Id is InGameTrackPropKit.LaunchRampId or InGameTrackPropKit.LandingRampId;
        public string DisplayName => Id switch
        {
            InGameTrackPropKit.PickupSpawnId => "Pickup Spawn",
            InGameTrackPropKit.ConveyorId => "Conveyor",
            InGameTrackPropKit.SweeperId => "Rotating Sweeper",
            InGameTrackPropKit.SlalomPoleId => "Spring-back Slalom Pole",
            InGameTrackPropKit.FoamChicaneBlockId => "Foam Chicane Block",
            InGameTrackPropKit.TeeterBridgeId => "Teeter Bridge",
            InGameTrackPropKit.LaunchRampId => "Launch Ramp",
            InGameTrackPropKit.LandingRampId => "Landing Ramp",
            _ => SignDirection == TrackSignDirection.None ? Id : $"Direction Sign · {SignDirection}"
        };
        public string SignMapLabel => SignDirection switch
        {
            TrackSignDirection.Left => "L",
            TrackSignDirection.Right => "R",
            TrackSignDirection.Straight => "F",
            _ => string.Empty
        };
    }

    public readonly struct InGameTrackProp
    {
        public InGameTrackProp(InGameTrackPropSpec spec, int routePiece, float u, float v, float yaw,
            float conveyorSpeed = InGameTrackPropKit.DefaultConveyorSpeed,
            float sweeperRpm = InGameTrackPropKit.DefaultSweeperRpm)
        {
            Spec = spec;
            RoutePiece = routePiece;
            U = u;
            V = v;
            Yaw = yaw;
            ConveyorSpeed = conveyorSpeed;
            SweeperRpm = sweeperRpm;
        }

        public InGameTrackPropSpec Spec { get; }
        public int RoutePiece { get; }
        public bool IsGroundMounted => RoutePiece == -1;
        // Ground-mounted ramps store world X and Z in U and V.
        public float U { get; }
        // Continuous fraction of the road half-width, from -1 at left edge to +1 at right edge.
        public float V { get; }
        public float Yaw { get; }
        public float ConveyorSpeed { get; }
        // Positive is clockwise when viewed from above.
        public float SweeperRpm { get; }
    }

    /// <summary>Small allowlisted prop kit. Themes recolor props but never change collision hulls.</summary>
    public static class InGameTrackPropKit
    {
        public const string PickupSpawnId = "pickup-spawn";
        public const int MaximumManualPickups = 16;
        public const string ConveyorId = "conveyor";
        public const float DefaultConveyorSpeed = 2.5f;
        public const float MaximumConveyorSpeed = 8f;
        public const string SweeperId = "rotating-sweeper";
        public const float MinimumSweeperRpm = 5f;
        public const float MaximumSweeperRpm = 60f;
        public const float DefaultSweeperRpm = 20f;
        public const string SlalomPoleId = "slalom-pole";
        public const string FoamChicaneBlockId = "foam-chicane-block";
        public const string TeeterBridgeId = "teeter-bridge";
        public const string LaunchRampId = "launch-ramp";
        public const string LandingRampId = "landing-ramp";

        private static readonly InGameTrackPropSpec[] Items =
        {
            new("foam-cone", .52f, 1.1f, true),
            new("cardboard-crate", .9f, 1.55f, true),
            new("paint-tin", .62f, 1.1f, true),
            new("club-flag", .35f, 1.7f, false),
            new("direction-sign-left", .30f, 1.8f, false, TrackSignDirection.Left),
            new("direction-sign-straight", .30f, 1.8f, false, TrackSignDirection.Straight),
            new("direction-sign-right", .30f, 1.8f, false, TrackSignDirection.Right),
            new(ConveyorId, 1.5f, .06f, false),
            new(SweeperId, .4f, .66f, true),
            new(SlalomPoleId, .25f, 1.35f, true),
            new(FoamChicaneBlockId, 1.25f, .65f, true),
            new(TeeterBridgeId, .65f, .60f, false),
            new(LaunchRampId, 2f, 1.4f, true),
            new(LandingRampId, 2f, 1.4f, true),
            new(PickupSpawnId, .75f, .8f, false)
        };
        private static readonly IReadOnlyList<InGameTrackPropSpec> ReadOnlyItems = Array.AsReadOnly(Items);
        private static readonly Dictionary<string, InGameTrackPropSpec> ById = BuildIndex();

        public static IReadOnlyList<InGameTrackPropSpec> All => ReadOnlyItems;
        public static bool TryGet(string id, out InGameTrackPropSpec spec) =>
            ById.TryGetValue(id ?? string.Empty, out spec);

        private static Dictionary<string, InGameTrackPropSpec> BuildIndex()
        {
            var result = new Dictionary<string, InGameTrackPropSpec>(Items.Length, StringComparer.Ordinal);
            foreach (InGameTrackPropSpec item in Items) result.Add(item.Id, item);
            return result;
        }
    }
}
