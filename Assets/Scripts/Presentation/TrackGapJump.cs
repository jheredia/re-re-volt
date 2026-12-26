using UnityEngine;

namespace Presentation
{
    /// <summary>The two decks and their flight share one road and branch ID.</summary>
    internal static class TrackGapJump
    {
        internal const float LipU = 1f / 3f;
        internal const float LandingU = 2f / 3f;
        internal const float RecoveryU = .12f;
        private const float LandingSafety = .22f;

        internal static bool IsJump(TrackPieceSpec spec) => spec.Id is "merge-drop" or "merge-jump" ||
            spec.Id.StartsWith("gap-jump-", System.StringComparison.Ordinal);
        internal static bool IsAir(TrackPiecePlacement piece, float u) => IsJump(piece.Spec) && u > LipU && u < LandingU;

        internal readonly struct Flight
        {
            internal readonly Vector3 Takeoff, Landing, Direction;
            internal readonly float Slope, Gap, MinimumKph, MaximumKph, TargetKph, Gravity;

            internal Flight(Vector3 takeoff, Vector3 landing, Vector3 direction, float slope,
                float gap, float minimum, float maximum, float gravity)
            {
                Takeoff = takeoff;
                Landing = landing;
                Direction = direction;
                Slope = slope;
                Gap = gap;
                MinimumKph = minimum;
                MaximumKph = maximum;
                TargetKph = Mathf.Lerp(minimum, maximum, .34f);
                Gravity = gravity;
            }

            internal Vector3 BallisticPoint(float distance, float speedKph)
            {
                float horizontalSpeed = speedKph / (3.6f * Mathf.Sqrt(1f + Slope * Slope));
                float time = distance / horizontalSpeed;
                return Takeoff + Direction * distance + Vector3.up *
                    (distance * Slope - .5f * Gravity * time * time);
            }
        }

        private readonly struct Profile
        {
            internal readonly Vector3 Start, End, Forward, Lip, Touchdown, FlightDirection;
            internal readonly float Pitch, Cross;
            internal readonly bool Low;

            internal Profile(TrackPiecePlacement piece)
            {
                Start = InGameTrackRuntimeBuilder.World(piece.Entry);
                End = InGameTrackRuntimeBuilder.World(piece.Exit);
                Forward = InGameTrackRuntimeBuilder.Direction(piece.Entry.Heading);
                Low = piece.Spec.Id is "gap-jump-low" or "gap-jump-skim";
                Vector3 sideways = End - Start - Forward * Vector3.Dot(End - Start, Forward);
                sideways.y = 0f;
                Cross = sideways.magnitude;
                if (piece.Spec.Id is "merge-drop" or "merge-jump")
                {
                    Vector3 reach = Vector3.ProjectOnPlane(End - Start, Vector3.up);
                    bool drop = piece.Spec.Id == "merge-drop";
                    Lip = Start + reach * .25f + Vector3.up * (drop ? 0f : reach.magnitude * .06f);
                    Touchdown = End - reach * .27f + Vector3.up * .25f;
                    Pitch = drop ? 0f : .43f;
                }
                else if (Cross > 1f)
                {
                    sideways /= Cross;
                    Lip = Start + Forward * 22.8f + sideways * 7.5f + Vector3.up * 6.12f;
                    Touchdown = Start + Forward * 33.3f + sideways * 19.2f + Vector3.up * 2.3f;
                    Pitch = .55f;
                }
                else if (piece.Spec.Id is "gap-jump-canal" or "gap-jump-lock")
                {
                    bool wide = piece.Spec.Id == "gap-jump-lock";
                    Lip = Start + Forward * 12f + Vector3.up * (wide ? 1.66f : 1.38f);
                    Touchdown = Lip + Forward * (wide ? 8f : 6f) - Vector3.up * (wide ? 1.14f : .94f);
                    Pitch = wide ? .226f : .19f;
                }
                else if (piece.Spec.Id == "gap-jump-skim")
                {
                    // Same sockets and gap as Low, with less loft for a short, elevated runout.
                    Lip = Start + Forward * 9f + Vector3.up * .49f;
                    Touchdown = End - Forward * 9.4f + Vector3.up * .09f;
                    Pitch = .11f;
                }
                else if (Low)
                {
                    Lip = Start + Forward * 9f + Vector3.up * .92f;
                    Touchdown = End - Forward * 9.4f + Vector3.up * .23f;
                    Pitch = .23f;
                }
                else
                {
                    Lip = Start + Forward * 8f + Vector3.up * 1.7f;
                    Touchdown = End - Forward * 8f + Vector3.up * .65f;
                    Pitch = .43f;
                }
                FlightDirection = Vector3.ProjectOnPlane(Touchdown - Lip, Vector3.up).normalized;
            }
        }

        internal static Vector3 Sample(TrackPiecePlacement piece, float u)
        {
            var p = new Profile(piece);
            if (u <= LipU)
            {
                Vector3 lipTangent = p.FlightDirection + Vector3.up * p.Pitch;
                Vector3 startTangent = p.Forward + Vector3.up * (p.Cross > 1f ? .17f : 0f);
                return Curve(p.Start, p.Lip, startTangent, lipTangent, u / LipU);
            }
            if (u < LandingU) return Vector3.Lerp(p.Lip, p.Touchdown, Mathf.InverseLerp(LipU, LandingU, u));
            return Curve(p.Touchdown, p.End, p.FlightDirection - Vector3.up * (p.Cross > 1f ? .23f : p.Low ? .07f : .12f),
                InGameTrackRuntimeBuilder.Direction(piece.Exit.Heading), Mathf.InverseLerp(LandingU, 1f, u));
        }

        internal static Vector3 Tangent(TrackPiecePlacement piece, float u)
        {
            float from = Mathf.Max(0f, u - .004f), to = Mathf.Min(1f, u + .004f);
            if (u <= LipU) to = Mathf.Min(to, LipU);
            if (u >= LandingU) from = Mathf.Max(from, LandingU);
            return Sample(piece, to) - Sample(piece, from);
        }

        internal static Flight Describe(TrackPiecePlacement piece)
        {
            var p = new Profile(piece);
            var lift = Vector3.up * (InGameTrackRuntimeBuilder.RoadThickness * .5f);
            float gap = Vector3.Dot(p.Touchdown - p.Lip, p.FlightDirection);
            float gravity = Mathf.Max(.1f, -Physics.gravity.y);
            float minimum = RequiredSpeed(p.Touchdown, LandingSafety);
            float maximum = RequiredSpeed(Sample(piece, .93f), 0f);
            maximum = Mathf.Max(minimum + 2f, maximum);
            return new Flight(p.Lip + lift, p.Touchdown + lift, p.FlightDirection, p.Pitch, gap, minimum, maximum, gravity);

            float RequiredSpeed(Vector3 point, float clearance)
            {
                Vector3 delta = point - p.Lip;
                float distance = Vector3.Dot(delta, p.FlightDirection);
                float drop = Mathf.Max(.25f, p.Pitch * distance - delta.y - clearance);
                return 3.6f * distance * Mathf.Sqrt(gravity * (1f + p.Pitch * p.Pitch) / (2f * drop));
            }
        }

        internal static float ReceiverHeight(TrackPiecePlacement piece, Flight flight, float distance)
        {
            if (distance <= flight.Gap) return flight.Landing.y;
            float low = LandingU, high = 1f;
            for (int i = 0; i < 10; i++)
            {
                float u = (low + high) * .5f;
                if (Vector3.Dot(Sample(piece, u) - flight.Takeoff, flight.Direction) < distance) low = u;
                else high = u;
            }
            return Sample(piece, (low + high) * .5f).y + InGameTrackRuntimeBuilder.RoadThickness * .5f;
        }

        private static Vector3 Curve(Vector3 a, Vector3 b, Vector3 forward, Vector3 exit, float u)
        {
            float scale = Vector3.ProjectOnPlane(b - a, Vector3.up).magnitude;
            float u2 = u * u, u3 = u2 * u;
            return a + (b - a) * (3f * u2 - 2f * u3) +
                scale * (forward * (u3 - 2f * u2 + u) + exit * (u3 - u2));
        }
    }
}
