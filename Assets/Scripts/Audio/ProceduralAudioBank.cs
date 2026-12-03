using System;
using UnityEngine;

namespace AudioPresentation
{
    /// <summary>Stable Stage 8 identifiers followed by the bounded Stage 9B sound set.</summary>
    public enum AudioCueId
    {
        Engine,
        Countdown,
        Go,
        Finish,
        UiConfirm,
        Pickup,
        WeaponFire,
        Impact,
        TireMat,
        TireWood,
        TireFoam,
        TireCardboard,
        TireMetal,
        TireRubber,
        SkidStart,
        SkidScrub,
        SkidEnd,
        HeavyImpact,
        BoltLaunch,
        BoltHit,
        OilDrop,
        OilHit,
        Recovery,
        ClubAmbience,
        SpinnerLaunch,
        SpinnerBounce,
        Count
    }

    /// <summary>Creates and owns one deterministic runtime clip for every prototype cue.</summary>
    public sealed class ProceduralAudioBank : IDisposable
    {
        public const int SampleRate = 22050;

        private readonly AudioClip[] clips = new AudioClip[(int)AudioCueId.Count];
        private bool disposed;

        public ProceduralAudioBank()
        {
            try
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    AudioCueDefinition cue = RcAudioCueData.Get((AudioCueId)i);
                    string label = "RC " + (AudioCueId)i;
                    clips[i] = cue.Recipe switch
                    {
                        AudioRecipe.Engine => CreateEngineLoop(),
                        AudioRecipe.Noise => CreateNoiseBurst(label, cue.Duration, cue.StartFrequency,
                            cue.Amplitude, cue.Seed),
                        AudioRecipe.Weapon => CreateWeaponCue((AudioCueId)i, label, cue),
                        _ => CreateTone(label, cue.Duration, cue.StartFrequency, cue.EndFrequency,
                            cue.Amplitude, cue.Recipe == AudioRecipe.HarmonicTone)
                    };
                }
            }
            catch
            {
                ReleaseClips();
                disposed = true;
                throw;
            }
        }

        public int ClipCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < clips.Length; i++)
                    if (clips[i] != null) count++;
                return count;
            }
        }

        public AudioClip Get(AudioCueId cue)
        {
            int index = (int)cue;
            if (disposed || index < (int)AudioCueId.Engine || index >= (int)AudioCueId.Count)
                return null;
            return clips[index];
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ReleaseClips();
        }

        private void ReleaseClips()
        {
            for (int i = 0; i < clips.Length; i++)
            {
                AudioClip clip = clips[i];
                clips[i] = null;
                if (clip == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(clip);
                else UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        private static AudioClip CreateEngineLoop()
        {
            const float duration = .5f;
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float time = (float)i / SampleRate;
                float phase = time * 82f * Mathf.PI * 2f;
                // A quiet harmonic pulse reads as a small electric motor without importing an asset.
                samples[i] = (Mathf.Sin(phase) * .12f + Mathf.Sin(phase * 2f) * .045f +
                              Mathf.Sin(phase * 4.01f) * .018f) * SeamlessLoopEnvelope(i, sampleCount);
            }
            return CreateClip("RC engine loop", samples);
        }

        private static AudioClip CreateTone(string name, float duration, float startFrequency,
            float endFrequency, float amplitude, bool addHarmony = false)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[sampleCount];
            float phase = 0f;
            for (int i = 0; i < sampleCount; i++)
            {
                float normalized = (float)i / Mathf.Max(1, sampleCount - 1);
                float frequency = Mathf.Lerp(startFrequency, endFrequency, normalized);
                phase += frequency * Mathf.PI * 2f / SampleRate;
                float signal = Mathf.Sin(phase);
                if (addHarmony) signal += Mathf.Sin(phase * 1.5f) * .28f;
                samples[i] = signal * amplitude * OneShotEnvelope(normalized);
            }
            return CreateClip(name, samples);
        }

        private static AudioClip CreateNoiseBurst(string name, float duration, float bodyFrequency, float amplitude,
            uint seed)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * duration);
            float[] samples = new float[sampleCount];
            uint noiseState = seed;
            for (int i = 0; i < sampleCount; i++)
            {
                float normalized = (float)i / Mathf.Max(1, sampleCount - 1);
                noiseState = noiseState * 1664525u + 1013904223u;
                float noise = ((noiseState >> 8) / 8388607.5f) - 1f;
                float body = Mathf.Sin((float)i / SampleRate * bodyFrequency * Mathf.PI * 2f);
                samples[i] = (noise * .7f + body * .3f) * amplitude * OneShotEnvelope(normalized);
            }
            return CreateClip(name, samples);
        }

        private static AudioClip CreateWeaponCue(AudioCueId id, string name, AudioCueDefinition cue)
        {
            float[] samples = new float[Mathf.CeilToInt(SampleRate * cue.Duration)];
            uint seed = cue.Seed;
            float phase = 0f;
            float filteredNoise = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float time = (float)i / SampleRate;
                float age = (float)i / (samples.Length - 1);
                float sweep = 1f - (1f - age) * (1f - age);
                phase += Mathf.Lerp(cue.StartFrequency, cue.EndFrequency, sweep) * (2f * Mathf.PI / SampleRate);
                seed = unchecked(seed * 1664525u + 1013904223u);
                float noise = (seed >> 8) / 8388607.5f - 1f;
                filteredNoise = Mathf.Lerp(filteredNoise, noise, .14f);
                float click = noise * Mathf.Exp(-time * 145f);
                float signal = id switch
                {
                    AudioCueId.BoltLaunch => (.49f * Mathf.Sin(phase + .17f * Mathf.Sin(phase * 2f)) +
                                              .48f * (noise - filteredNoise)) *
                                             (.82f + .18f * Mathf.Cos(time * 140f)) + .19f * click,
                    AudioCueId.BoltHit => .86f * click + .31f * Mathf.Sin(phase) * Mathf.Exp(-age * 8f) +
                                          .32f * noise * Mathf.Exp(-Mathf.Abs(time - .035f) * 185f) +
                                          .17f * noise * Mathf.Exp(-Mathf.Abs(time - .063f) * 210f),
                    AudioCueId.OilDrop => .59f * Mathf.Sin(phase + .75f * Mathf.Sin(phase * .57f)) *
                                           (.65f + .35f * Mathf.Cos(time * 82f)) + .28f * click +
                                           .2f * Mathf.Sin(time * 2f * Mathf.PI * 1360f) * Mathf.Exp(-time * 65f),
                    AudioCueId.OilHit => (.44f * Mathf.Sin(phase + 1.9f * filteredNoise) +
                                          .75f * filteredNoise) * (.68f + .32f * Mathf.Cos(time * 133f)),
                    AudioCueId.SpinnerLaunch => .50f * click + (.32f * Mathf.Sin(phase) +
                        .60f * (noise - filteredNoise)) * Mathf.Exp(-time * 12f) *
                        (.58f + .42f * Mathf.Cos(time * 205f)),
                    AudioCueId.SpinnerBounce => .70f * click + (.32f * Mathf.Sin(phase) +
                        .17f * Mathf.Sin(phase * 2.69f)) * Mathf.Exp(-time * 39f),
                    _ => 0f
                };
                samples[i] = signal * cue.Amplitude * Mathf.Min(1f, time / .003f) *
                             Mathf.Clamp01((1f - age) / .3f);
            }
            return CreateClip(name, samples);
        }

        private static AudioClip CreateClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            if (clip == null || !clip.SetData(samples, 0))
            {
                if (clip != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(clip);
                    else UnityEngine.Object.DestroyImmediate(clip);
                }
                throw new InvalidOperationException($"Could not construct procedural audio clip '{name}'.");
            }
            return clip;
        }

        private static float OneShotEnvelope(float normalized)
        {
            float attack = Mathf.Clamp01(normalized / .08f);
            float release = Mathf.Clamp01((1f - normalized) / .28f);
            return attack * release;
        }

        private static float SeamlessLoopEnvelope(int index, int sampleCount)
        {
            const int edgeSamples = 96;
            if (index < edgeSamples) return (float)index / edgeSamples;
            int remaining = sampleCount - index - 1;
            return remaining < edgeSamples ? (float)remaining / edgeSamples : 1f;
        }
    }
}
