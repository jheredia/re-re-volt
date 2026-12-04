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
        BatteryActivate,
        NoodleDeploy,
        NoodleHit,
        DecoyDrop,
        DecoyBurst,
        Landing,
        WallScrape,
        RooftopAmbience,
        MarketAmbience,
        PatioAmbience,
        ForestAmbience,
        FinalLap,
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
                        AudioRecipe.Ambience => CreateVenueCue((AudioCueId)i, label, cue),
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
                // Integer harmonics close the loop exactly at 41 turns, including the higher gear-mesh tones.
                float commutation = 1f + .09f * Mathf.Sin(time * 12f * Mathf.PI * 2f);
                samples[i] = (Mathf.Sin(phase) * .075f + Mathf.Sin(phase * 3f) * .035f +
                    Mathf.Sin(phase * 6f) * .025f + Mathf.Sin(phase * 9f) * .014f) * commutation;
            }
            return CreateClip("RC engine loop", samples);
        }

        private static AudioClip CreateVenueCue(AudioCueId kind, string name, AudioCueDefinition cue)
        {
            int length = Mathf.CeilToInt(SampleRate * cue.Duration);
            float[] samples = new float[length];
            float lowNoise = 0f;
            uint seed = cue.Seed;
            for (int i = 0; i < length; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float noise = (seed >> 8) / 8388608f - 1f;
                lowNoise = Mathf.Lerp(lowNoise, noise, kind == AudioCueId.MarketAmbience ? .03f : .09f);
                float t = (float)i / SampleRate;
                float progress = (float)i / length;
                float cycle = Mathf.PI * 2f * t;
                float flutter = Mathf.Sin(cycle * 1.7f) * .2f + .8f;
                float sound = kind switch
                {
                    AudioCueId.MarketAmbience => Mathf.Sin(cycle * 59f) * .27f +
                        Mathf.Sin(cycle * 118f) * .13f + lowNoise * .42f,
                    AudioCueId.PatioAmbience => lowNoise * .36f +
                        Mathf.Sin(cycle * 710f) * Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Abs(progress - .45f) * 9f), 3f) * .13f,
                    AudioCueId.ForestAmbience => lowNoise * .39f + Mathf.Sin(cycle * (960f - t * 75f)) *
                        Mathf.Pow(Mathf.Max(0f, Mathf.Sin(cycle * 1.65f)), 6f) * .18f,
                    _ => lowNoise * flutter * .77f + Mathf.Sin(cycle * 91f) * .075f
                };
                float envelope = Mathf.Sin(progress * Mathf.PI);
                samples[i] = sound * envelope * envelope * cue.Amplitude;
            }
            return CreateClip(name, samples);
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
                    AudioCueId.BatteryActivate => (.43f * Mathf.Sin(phase + .48f * Mathf.Sin(phase * 2f)) +
                        .22f * (noise - filteredNoise)) * Mathf.Lerp(.35f, 1f, sweep) *
                        (.68f + .32f * Mathf.Sin(time * (95f + age * 114f))) + .36f * click,
                    AudioCueId.NoodleDeploy => .63f * Mathf.Sin(phase + .62f * Mathf.Sin(phase * 1.8f)) *
                        Mathf.Exp(-age * 2f) + .34f * filteredNoise * Mathf.Sin(age * Mathf.PI),
                    AudioCueId.NoodleHit => (.72f * Mathf.Sin(phase) + .5f * filteredNoise +
                        .18f * Mathf.Sin(phase * 2.15f)) * Mathf.Exp(-time * 26f),
                    AudioCueId.DecoyDrop => (.54f * Mathf.Sin(phase) + .26f * Mathf.Sin(phase * 1.47f) +
                        .53f * filteredNoise) * Mathf.Exp(-time * 42f) + .22f * click,
                    AudioCueId.DecoyBurst => (.58f * Mathf.Sin(phase) + .32f * Mathf.Sin(phase * 1.63f)) *
                        Mathf.Exp(-time * 31f) + .47f * click + .69f * filteredNoise *
                        Mathf.Exp(-Mathf.Abs(time - .038f) * 75f),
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
    }
}
