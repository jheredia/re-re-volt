using UnityEngine;

namespace AudioPresentation
{
    /// <summary>Original eight-bar breakbeat loop. The clip is rendered once and played by one session voice.</summary>
    internal static class ClubMusicScore
    {
        private const int SampleRate = 16000;
        private const int Bars = 8;
        private const int StepsPerBar = 16;
        private const float Tempo = 138f;
        private const float Tau = Mathf.PI * 2f;

        private static readonly int[] Roots = { 40, 40, 38, 38, 36, 36, 43, 38 };
        private static readonly int[] LeadSteps = { 0, 7, 12, 7, 0, 10, 7, 3 };
        private static readonly int[] BassSteps = { 0, 0, 0, 12, 0, 7, 0, 10 };

        internal static AudioClip Create()
        {
            float stepSeconds = 15f / Tempo;
            int count = Mathf.RoundToInt(SampleRate * stepSeconds * Bars * StepsPerBar);
            float[] samples = new float[count];
            uint noiseSeed = 0xb457153bu;
            float previousNoise = 0f;
            float duration = (float)count / SampleRate;
            float bassHz = 0f, leadHz = 0f, chordHz = 0f;
            int previousStep = -1;

            for (int sample = 0; sample < count; sample++)
            {
                float time = (float)sample / SampleRate;
                int step = Mathf.Min(Bars * StepsPerBar - 1, (int)(time / stepSeconds));
                int beatStep = step % StepsPerBar;
                int bar = step / StepsPerBar;
                float stepTime = time - step * stepSeconds;
                if (step != previousStep)
                {
                    int root = Roots[bar];
                    bassHz = Frequency(root + BassSteps[beatStep / 2]);
                    leadHz = Frequency(root + 24 + LeadSteps[(bar + beatStep / 2) % LeadSteps.Length]);
                    chordHz = Frequency(root + 12 + (bar < 2 ? 3 : 4));
                    previousStep = step;
                }

                noiseSeed = unchecked(noiseSeed * 1664525u + 1013904223u);
                float noise = (noiseSeed >> 8) / 8388608f - 1f;
                float hat = (noise - previousNoise) * (beatStep % 2 == 0 ? .055f : .032f) *
                    Envelope(stepTime, .001f, .047f);
                previousNoise = noise;

                float kick = (beatStep is 0 or 7 or 10) || (bar % 2 == 1 && beatStep == 14)
                    ? Mathf.Sin(Tau * (46f * stepTime + 4f * (1f - Mathf.Exp(-26f * stepTime)))) *
                        .43f * Envelope(stepTime, .002f, .088f)
                    : 0f;
                float snare = (beatStep is 4 or 12) || (bar == Bars - 1 && (beatStep is 13 or 15))
                    ? (noise * .29f + Mathf.Sin(Tau * 176f * stepTime) * .085f) * Envelope(stepTime, .002f, .097f)
                    : 0f;
                float bassTime = (beatStep % 2) * stepSeconds + stepTime;
                float bassPhase = Tau * bassHz * bassTime;
                float bass = (Mathf.Sin(bassPhase) + .34f * Mathf.Sin(bassPhase * 2f)) *
                    .19f * Envelope(bassTime, .007f, .183f) * (1f - .65f * Mathf.Abs(kick));
                float stab = beatStep is 2 or 6 or 11 or 15
                    ? (Mathf.Sin(Tau * leadHz * stepTime) + .7f * Mathf.Sin(Tau * chordHz * stepTime)) *
                        .075f * Envelope(stepTime, .008f, .102f)
                    : 0f;
                float edge = Mathf.Clamp01(Mathf.Min(time, duration - time) / .006f);
                float mix = kick + snare + hat + bass + stab;
                samples[sample] = edge * mix / (1f + Mathf.Abs(mix) * .36f);
            }

            AudioClip clip = AudioClip.Create("After Hours RC - Workbench Break", count, 1, SampleRate, false);
            if (clip != null && clip.SetData(samples, 0)) return clip;
            if (clip != null) Object.Destroy(clip);
            return null;
        }

        private static float Frequency(int note) => 440f * Mathf.Pow(2f, (note - 69f) / 12f);

        private static float Envelope(float time, float attack, float end)
        {
            float rise = Mathf.Clamp01(time / attack);
            float fall = Mathf.Clamp01((end - time) / (end - attack));
            return rise * fall * fall;
        }
    }
}
