using UnityEngine;

namespace Vehicle
{
    /// <summary>
    /// Display-only engine revs for an RC racer with no simulated gearbox. This never
    /// changes wheel torque, braking, traction, or race authority.
    /// </summary>
    public static class ArcadeEngineTachometer
    {
        public const float IdleRpm = 1100f;
        public const float RedlineRpm = 9000f;
        private const float RiseRpmPerSecond = 11000f;
        private const float FallRpmPerSecond = 12500f;

        public static float TargetRpm(float speedKph, float throttleInput, bool drifting)
        {
            float speed = Finite(speedKph) ? Mathf.Clamp(speedKph, 0f, 120f) : 0f;
            float throttle = Finite(throttleInput) ? Mathf.Clamp01(Mathf.Abs(throttleInput)) : 0f;

            // Four visual rev bands give a short, readable fall at each virtual shift.
            // The bands are presentation only; they do not model drivetrain gears.
            float rolling = speed < 26f ? Mathf.Lerp(IdleRpm, 8200f, speed / 26f) :
                speed < 50f ? Mathf.Lerp(3600f, 8500f, (speed - 26f) / 24f) :
                speed < 74f ? Mathf.Lerp(4100f, 8700f, (speed - 50f) / 24f) :
                Mathf.Lerp(4400f, RedlineRpm, (speed - 74f) / 16f);
            float freeRev = Mathf.Lerp(IdleRpm, 4700f, throttle);
            return Mathf.Clamp(Mathf.Max(rolling, freeRev) + (drifting ? 300f : 0f),
                IdleRpm, RedlineRpm);
        }

        public static float Step(float currentRpm, float speedKph, float throttleInput,
            bool drifting, float deltaSeconds)
        {
            float current = Finite(currentRpm) ? Mathf.Clamp(currentRpm, IdleRpm, RedlineRpm) : IdleRpm;
            float target = TargetRpm(speedKph, throttleInput, drifting);
            float rate = target >= current ? RiseRpmPerSecond : FallRpmPerSecond;
            return Mathf.MoveTowards(current, target, rate * Mathf.Max(0f, deltaSeconds));
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
