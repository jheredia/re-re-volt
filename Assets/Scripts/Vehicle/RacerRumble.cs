using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;

namespace Vehicle
{
    /// <summary>A bounded rumble pulse sent only to a racer's paired gamepad.</summary>
    public sealed class RacerRumble
    {
        private readonly InputUser user;
        private Gamepad activePad;
        private float until;
#if !UNITY_WEBGL || UNITY_EDITOR
        private float strength;
#endif
        private bool suspended;
        private PresentationResponseLevel level;

        public RacerRumble(InputUser user, PresentationResponseLevel level)
        {
            this.user = user;
            this.level = level;
        }

        public void SetLevel(PresentationResponseLevel nextLevel)
        {
            if (nextLevel == level) return;
            Reset();
            level = nextLevel;
        }

        public void SetSuspended(bool value)
        {
            suspended = value;
            if (suspended) Reset();
        }

        public void Pulse(float low, float high, float seconds)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (suspended || level == PresentationResponseLevel.Off || !user.valid) return;
            Tick();
            float amplitude = Mathf.Max(low, high);
            if (activePad != null && amplitude < strength) return;
            foreach (InputDevice device in user.pairedDevices)
            {
                if (device is not Gamepad pad || !pad.added || !pad.enabled) continue;
                if (activePad != pad) Reset();
                float scale = level == PresentationResponseLevel.Reduced ? .42f : 1f;
                pad.SetMotorSpeeds(Mathf.Clamp01(low * scale), Mathf.Clamp01(high * scale));
                activePad = pad;
                strength = amplitude;
                until = Time.unscaledTime + Mathf.Clamp(seconds, .02f, .2f);
                return;
            }
#endif
        }

        public void Tick()
        {
            if (activePad != null && (Time.unscaledTime >= until || !activePad.added || !activePad.enabled))
                Reset();
        }

        public void Reset()
        {
            if (activePad != null && activePad.added && activePad.enabled) activePad.ResetHaptics();
            activePad = null;
#if !UNITY_WEBGL || UNITY_EDITOR
            strength = 0f;
#endif
        }
    }
}
