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
        MotorLoad,
        Impact,
        TireMat,
        TireWood,
        TireFoam,
        TireCardboard,
        TireMetal,
        TireRubber,
        SkidScrub,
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
        BuggyMotor,
        TruckMotor,
        DriftMotor,
        MotorBrake,
        BrakeScrub,
        Suspension,
        TireNeutral,
        Count
    }

    /// <summary>Creates and owns the deterministic runtime clips and mechanical alternates.</summary>
    public sealed class ProceduralAudioBank : IDisposable
    {
        public const int SampleRate = 22050;

        private readonly AudioClip[] clips = new AudioClip[(int)AudioCueId.Count];
        private readonly AudioClip[] alternates = new AudioClip[(int)AudioCueId.Count];
        private bool disposed;

        public ProceduralAudioBank()
        {
            try
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    var id = (AudioCueId)i;
                    AudioCueDefinition cue = RcAudioCueData.Get(id);
                    string label = "RC " + id;
                    clips[i] = cue.Recipe switch
                    {
                        AudioRecipe.Engine => CreateEngineLoop(id, label, cue),
                        AudioRecipe.Mechanical => CreateMechanicalCue(id, label, cue, false),
                        AudioRecipe.Weapon => CreateWeaponCue(id, label, cue),
                        AudioRecipe.Ambience => CreateVenueCue(id, label, cue),
                        _ => CreateTone(label, cue.Duration, cue.StartFrequency, cue.EndFrequency,
                            cue.Amplitude, cue.Recipe == AudioRecipe.HarmonicTone)
                    };
                    if (RcAudioCueData.HasAlternate(id))
                        alternates[i] = cue.Recipe == AudioRecipe.Weapon
                            ? CreateWeaponCue(id, label + " Alternate", cue, true)
                            : CreateMechanicalCue(id, label + " Alternate", cue, true);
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
                {
                    if (clips[i] != null) count++;
                    if (alternates[i] != null) count++;
                }
                return count;
            }
        }

        public AudioClip Get(AudioCueId cue, uint sequence = 0)
        {
            int index = (int)cue;
            if (disposed || index < (int)AudioCueId.Engine || index >= (int)AudioCueId.Count)
                return null;
            return (sequence & 1u) != 0 && alternates[index] != null ? alternates[index] : clips[index];
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ReleaseClips();
        }

        private void ReleaseClips()
        {
            ReleaseClips(clips);
            ReleaseClips(alternates);
        }

        private static void ReleaseClips(AudioClip[] bank)
        {
            for (int i = 0; i < bank.Length; i++)
            {
                AudioClip clip = bank[i];
                bank[i] = null;
                if (clip == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(clip);
                else UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        private static AudioClip CreateEngineLoop(AudioCueId id, string label, AudioCueDefinition cue)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * cue.Duration);
            float[] samples = new float[sampleCount];
            (Vector4 levels, Vector3 overtones, float commutationRate) = id switch
            {
                AudioCueId.BuggyMotor => (new Vector4(.43f, .31f, .24f, .20f), new Vector3(4, 8, 12), 18f),
                AudioCueId.TruckMotor => (new Vector4(.68f, .35f, .22f, .09f), new Vector3(2, 5, 11), 10f),
                AudioCueId.DriftMotor => (new Vector4(.45f, .26f, .33f, .14f), new Vector3(3, 7, 14), 14f),
                _ => (new Vector4(.56f, .30f, .23f, .13f), new Vector3(3, 6, 9), 12f)
            };
            for (int i = 0; i < sampleCount; i++)
            {
                float cycle = (float)i / SampleRate * Mathf.PI * 2f;
                float phase = cycle * cue.StartFrequency;
                // Each note and commutation envelope closes on an integer number of cycles.
                float commutation = 1f + .11f * Mathf.Sin(cycle * commutationRate);
                float motor = levels.x * Mathf.Sin(phase) + levels.y * Mathf.Sin(phase * overtones.x);
                float gear = levels.z * Mathf.Sin(phase * overtones.y + .14f * Mathf.Sin(phase)) +
                    levels.w * Mathf.Sin(phase * overtones.z);
                samples[i] = (motor + gear) * commutation * cue.Amplitude;
            }
            return CreateClip(label, samples);
        }

        private static AudioClip CreateVenueCue(AudioCueId kind, string name, AudioCueDefinition cue)
        {
            int length = Mathf.CeilToInt(SampleRate * cue.Duration);
            float[] samples = new float[length];
            float air = 0f, rumble = 0f, previousNoise = 0f;
            uint seed = cue.Seed;
            for (int i = 0; i < length; i++)
            {
                seed = seed * 1664525u + 1013904223u;
                float noise = (seed >> 8) / 8388608f - 1f;
                air += (noise - air) * .11f;
                rumble += (noise - rumble) * .016f;
                float rustle = air - rumble;
                float click = noise - previousNoise;
                previousNoise = noise;
                float time = (float)i / SampleRate;
                float progress = (float)i / length;
                float cycle = Mathf.PI * 2f * time;
                float sound = kind switch
                {
                    AudioCueId.RooftopAmbience =>
                        air * (.62f + .22f * Mathf.Sin(cycle * 5.3f)) + rumble * 1.2f +
                        Mathf.Sin(cycle * (97f - time * 24f)) * .1f,
                    AudioCueId.MarketAmbience =>
                        (Mathf.Sin(cycle * 60f) * .24f + Mathf.Sin(cycle * 120f) * .09f +
                        Mathf.Sin(cycle * 181f) * .055f + air * .38f) *
                        (.88f + .12f * Mathf.Sin(cycle * 10.1f)) +
                        click * .11f * VenuePulse(time, .17f, .025f),
                    AudioCueId.PatioAmbience =>
                        air * .27f + VenueChime(time, .13f, 638f) * .22f +
                        VenueChime(time, .27f, 972f) * .15f,
                    AudioCueId.ForestAmbience =>
                        rustle * (.39f + .19f * Mathf.Sin(cycle * 7.4f)) + rumble * .48f +
                        VenueBird(time, .12f, 1250f, 4890f) * .2f +
                        VenueBird(time, .27f, 1720f, -3730f) * .15f,
                    _ => air * .43f + rumble * .43f + VenueChime(time, .18f, 431f) * .13f +
                         VenueChime(time, .26f, 343f) * .075f
                };
                float envelope = Mathf.Sin(progress * Mathf.PI);
                samples[i] = sound * envelope * envelope * cue.Amplitude;
            }
            return CreateClip(name, samples);
        }

        private static float VenuePulse(float time, float start, float duration)
        {
            float progress = Mathf.Clamp01((time - start) / duration);
            return Mathf.Min(1f, progress * 12f) * (1f - progress) * (1f - progress);
        }

        private static float VenueChime(float time, float start, float frequency)
        {
            float phase = (time - start) * frequency * Mathf.PI * 2f;
            return (Mathf.Sin(phase) + .27f * Mathf.Sin(phase * 2.61f)) * VenuePulse(time, start, .11f);
        }

        private static float VenueBird(float time, float start, float frequency, float sweep)
        {
            float age = time - start;
            float phase = age * (frequency + sweep * age) * Mathf.PI * 2f;
            return (Mathf.Sin(phase) + .13f * Mathf.Sin(phase * 2f)) * VenuePulse(time, start, .092f);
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

        private static AudioClip CreateMechanicalCue(AudioCueId id, string name, AudioCueDefinition cue, bool alternate)
        {
            int sampleCount = Mathf.CeilToInt(SampleRate * cue.Duration * (alternate ? 1.08f : 1f));
            float[] samples = new float[sampleCount];
            uint seed = alternate ? cue.Seed ^ 0xA53C91F7u : cue.Seed;
            float phase = 0f, low = 0f, mid = 0f;
            float frequencyScale = alternate ? .91f : 1f;
            for (int i = 0; i < sampleCount; i++)
            {
                float time = (float)i / SampleRate;
                float progress = (float)i / (sampleCount - 1);
                seed = unchecked(seed * 1664525u + 1013904223u);
                float noise = (seed >> 8) / 8388608f - 1f;
                low += (noise - low) * .065f;
                mid += (noise - mid) * .31f;
                float grit = mid - low;
                float hiss = noise - mid;
                phase += Mathf.Lerp(cue.StartFrequency, cue.EndFrequency, progress) * frequencyScale * (2f * Mathf.PI / SampleRate);
                float resonator = Mathf.Sin(phase);
                float chatter = .64f + .36f * Mathf.Sin(time * (alternate ? 301f : 243f));
                float click = grit * Mathf.Exp(-time * 128f);
                float signal = id switch
                {
                    AudioCueId.MotorLoad => (.74f * grit + .45f * low + .11f * Mathf.Sin(phase * 3.96f)) *
                        (.48f + .52f * Mathf.Sin(progress * Mathf.PI)) * (.55f + .45f * Mathf.Abs(resonator)) + .24f * click,
                    AudioCueId.MotorBrake => (.62f * low + .77f * grit) * (0.44f + .56f * Mathf.Abs(resonator)) *
                        Mathf.Exp(-time * 9f) + .8f * click,
                    AudioCueId.TireMat => .85f * grit + .45f * low + .11f * resonator * chatter,
                    AudioCueId.TireWood => (.46f * grit + .77f * low + .13f * resonator) * chatter,
                    AudioCueId.TireFoam => 1.37f * low + .16f * grit + .073f * resonator,
                    AudioCueId.TireCardboard => (.91f * grit + .21f * hiss + .09f * resonator) * chatter,
                    AudioCueId.TireMetal => .68f * grit + (.13f * resonator + .08f * Mathf.Sin(phase * 2.23f)) * chatter,
                    AudioCueId.TireRubber => .44f * grit + 1.02f * low + .09f * resonator,
                    AudioCueId.TireNeutral => .59f * grit + .70f * low + .045f * resonator,
                    AudioCueId.SkidScrub => (.89f * grit + .24f * hiss + .18f * Mathf.Sin(phase + 5f * mid) * Mathf.Abs(grit)) *
                        (.74f + .26f * Mathf.Sin(time * 97f + 6f * low)),
                    AudioCueId.BrakeScrub => (.84f * grit + .71f * low + .24f * Mathf.Abs(hiss) * grit) * chatter,
                    AudioCueId.Impact => .92f * click + (.43f * resonator + .48f * low) * Mathf.Exp(-time * 32f),
                    AudioCueId.HeavyImpact => .95f * click + (.57f * resonator + .72f * low) * Mathf.Exp(-time * 18f) +
                        .36f * grit * Mathf.Exp(-Mathf.Abs(time - .037f) * 94f),
                    AudioCueId.Landing => (.64f * resonator + .49f * low) * Mathf.Exp(-time * 23f) + .57f * click +
                        .24f * Mathf.Sin(phase * 2.4f) * Mathf.Exp(-Mathf.Abs(time - .049f) * 63f),
                    AudioCueId.WallScrape => (.89f * grit + .22f * hiss + .14f * Mathf.Sin(phase + 3.5f * grit)) * chatter,
                    AudioCueId.Suspension => (.46f * resonator + .22f * Mathf.Sin(phase * 2.74f) + .61f * low) *
                        Mathf.Exp(-time * 36f) + .57f * click,
                    _ => 0f
                };
                float attack = Mathf.Clamp01(time / .006f);
                float tail = Mathf.Clamp01((1f - progress) / .33f);
                samples[i] = signal * cue.Amplitude * attack * tail;
            }
            return CreateClip(name, samples);
        }

        private static AudioClip CreateWeaponCue(AudioCueId id, string name, AudioCueDefinition cue, bool alternate = false)
        {
            float[] samples = new float[Mathf.CeilToInt(SampleRate * cue.Duration)];
            uint seed = alternate ? cue.Seed ^ 0x37F120EBu : cue.Seed;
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
                    AudioCueId.Pickup => .49f * CrateChime(time, cue.StartFrequency) +
                                         .78f * CrateChime(time - .071f, cue.EndFrequency) + .15f * click,
                    AudioCueId.BoltLaunch => .26f * (noise - filteredNoise) * Mathf.Exp(-time * 40f) +
                        .48f * noise * Mathf.Exp(-Mathf.Abs(time - (alternate ? .034f : .025f)) * 106f) +
                        (.61f * filteredNoise + .52f * (noise - filteredNoise) + .13f * Mathf.Sin(phase + 4f * filteredNoise)) *
                        VenuePulse(time, alternate ? .029f : .021f, .22f),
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

        private static float CrateChime(float time, float frequency)
        {
            if (time <= 0f) return 0f;
            float phase = time * frequency * 2f * Mathf.PI;
            float envelope = Mathf.Min(time * 360f, 1f) * Mathf.Exp(-18f * time);
            return (Mathf.Sin(phase) + .21f * Mathf.Sin(phase * 2.76f)) * envelope;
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
