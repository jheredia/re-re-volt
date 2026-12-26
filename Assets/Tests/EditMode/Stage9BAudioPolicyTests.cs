using AudioPresentation;
using NUnit.Framework;
using Presentation;
using UnityEngine;
using Vehicle;
using Weapons;

namespace Tests.EditMode
{
    public sealed class Stage9BAudioPolicyTests
    {
        [TestCase(WeaponKind.BatteryPack, true, AudioCueId.BatteryActivate)]
        [TestCase(WeaponKind.PoolNoodle, true, AudioCueId.NoodleDeploy)]
        [TestCase(WeaponKind.PoolNoodle, false, AudioCueId.NoodleHit)]
        [TestCase(WeaponKind.DecoyBox, true, AudioCueId.DecoyDrop)]
        [TestCase(WeaponKind.DecoyBox, false, AudioCueId.DecoyBurst)]
        public void PickupCuesRouteAndGenerateBoundedWaveforms(WeaponKind weapon, bool launch, AudioCueId cue)
        {
            Assert.That(launch ? RcAudioCueData.WeaponLaunch(weapon) : RcAudioCueData.WeaponContact(weapon),
                Is.EqualTo(cue));
            using var bank = new ProceduralAudioBank();
            AudioClip clip = bank.Get(cue);
            float[] samples = new float[clip.samples];
            Assert.That(clip.GetData(samples, 0), Is.True);
            float peak = 0f;
            bool finite = true;
            for (int i = 0; i < samples.Length; i++)
            {
                finite &= !float.IsNaN(samples[i]) && !float.IsInfinity(samples[i]);
                peak = Mathf.Max(peak, Mathf.Abs(samples[i]));
            }
            Assert.That(finite, Is.True);
            Assert.That(peak, Is.InRange(.03f, .35f));
            Assert.That(samples[0], Is.Zero);
            Assert.That(samples[samples.Length - 1], Is.Zero);
        }

        [Test]
        public void VehicleFamiliesHaveTheirOwnLoopWaveformsAndContactsHaveAlternates()
        {
            using var bank = new ProceduralAudioBank();
            AudioClip touring = bank.Get(RcAudioCueData.Motor(VehicleFamilyId.Touring));
            float[] baseline = new float[touring.samples];
            Assert.That(touring.GetData(baseline, 0), Is.True);
            foreach (VehicleFamilyId family in new[] { VehicleFamilyId.Buggy, VehicleFamilyId.RcTruck, VehicleFamilyId.Drift })
            {
                AudioClip clip = bank.Get(RcAudioCueData.Motor(family));
                Assert.That(clip, Is.Not.SameAs(touring));
                Assert.That(clip.samples, Is.EqualTo(touring.samples));
                float[] samples = new float[clip.samples];
                Assert.That(clip.GetData(samples, 0), Is.True);
                Assert.That(samples, Is.Not.EqualTo(baseline));
            }

            foreach (AudioCueId cue in new[] { AudioCueId.BrakeScrub, AudioCueId.Landing, AudioCueId.WallScrape,
                         AudioCueId.Suspension, AudioCueId.HeavyImpact, AudioCueId.TireWood })
            {
                AudioClip original = bank.Get(cue);
                AudioClip alternate = bank.Get(cue, 1);
                Assert.That(alternate, Is.Not.SameAs(original));
                float[] samples = new float[alternate.samples];
                Assert.That(alternate.GetData(samples, 0), Is.True);
                Assert.That(samples[0], Is.Zero);
                Assert.That(samples[^1], Is.Zero);
                float peak = 0f;
                foreach (float sample in samples) peak = Mathf.Max(peak, Mathf.Abs(sample));
                Assert.That(peak, Is.InRange(.01f, .5f), cue.ToString());
            }
        }

        [Test]
        public void EveryCueHasBoundedRecipeAndRepeatableRecipientVariation()
        {
            for (int i = 0; i < (int)AudioCueId.Count; i++)
            {
                AudioCueId cue = (AudioCueId)i;
                AudioCueDefinition data = RcAudioCueData.Get(cue);
                Assert.That(data.Duration, Is.InRange(.01f, .5f));
                Assert.That(data.Amplitude, Is.InRange(0f, .3f));
                Assert.That(data.Gain, Is.InRange(0f, 1f));
                Assert.That(data.Priority, Is.InRange(0, 4));
                for (uint sequence = 0; sequence < 32; sequence++)
                {
                    RcAudioCueData.Variation(cue, 2, sequence, out float pitch, out float gain);
                    RcAudioCueData.Variation(cue, 2, sequence, out float repeatedPitch, out float repeatedGain);
                    Assert.That(repeatedPitch, Is.EqualTo(pitch));
                    Assert.That(repeatedGain, Is.EqualTo(gain));
                    Assert.That(pitch, Is.InRange(1f - data.PitchVariation, 1f + data.PitchVariation));
                    Assert.That(gain, Is.InRange(data.Gain * (1f - data.GainVariation),
                        data.Gain * (1f + data.GainVariation)));
                }
            }
            RcAudioCueData.Variation(AudioCueId.BoltLaunch, 0, 0, out float first, out _);
            RcAudioCueData.Variation(AudioCueId.BoltLaunch, 1, 0, out float second, out _);
            Assert.That(first, Is.Not.EqualTo(second));
        }

        [Test]
        public void SurfaceCuesAreExplicitAndUnknownOrVehicleContactNeverInventTireMaterial()
        {
            for (int i = (int)TrackSurfaceKind.CuttingMat; i <= (int)TrackSurfaceKind.Rubber; i++)
            {
                Assert.That(RcAudioCueData.TrySurfaceCue((TrackSurfaceKind)i, out AudioCueId cue), Is.True);
                Assert.That(RcAudioCueData.Get(cue).Priority, Is.EqualTo(1));
            }
            Assert.That(RcAudioCueData.TrySurfaceCue(TrackSurfaceKind.Unclassified, out _), Is.False);
            Assert.That(RcAudioCueData.TrySurfaceCue(TrackSurfaceKind.VehicleContact, out _), Is.False);
            Assert.That(RcAudioCueData.TrySurfaceCue((TrackSurfaceKind)999, out _), Is.False);
        }

        [Test]
        public void SaturationDropsOrdinaryCuesAndStealsOnlyOldestLowerPriorityVoice()
        {
            float[] busy = { 10, 10, 10, 10, 10, 10 };
            float[] started = { 0, 1, 2, 3, 4, 5 };
            int[] priorities = { 4, 3, 1, 0, 2, 4 };
            Assert.That(RcAudioMixPolicy.SelectVoice(6, 2, busy, started, priorities, out bool stolen),
                Is.EqualTo(-1));
            Assert.That(stolen, Is.False);
            Assert.That(RcAudioMixPolicy.SelectVoice(6, 3, busy, started, priorities, out stolen), Is.EqualTo(2));
            Assert.That(stolen, Is.True);
            Assert.That(RcAudioMixPolicy.SelectVoice(6, 4, busy, started, priorities, out stolen), Is.EqualTo(1));
            Assert.That(stolen, Is.True);
            for (int i = 0; i < priorities.Length; i++) priorities[i] = 4;
            Assert.That(RcAudioMixPolicy.SelectVoice(6, 4, busy, started, priorities, out stolen), Is.EqualTo(-1));
            Assert.That(stolen, Is.False);
            busy[5] = 6;
            Assert.That(RcAudioMixPolicy.SelectVoice(6, 0, busy, started, priorities, out stolen), Is.EqualTo(5));
            Assert.That(stolen, Is.False);
        }

        [TestCase(1, 1f)]
        [TestCase(2, .7f)]
        [TestCase(3, .58f)]
        [TestCase(4, .5f)]
        public void MixScaleAndImportantCueDuckingAreDeclaredForEachPlayerCount(int players, float scale)
        {
            Assert.That(RcAudioMixPolicy.PlayerScale(players), Is.EqualTo(scale));
            Assert.That(RcAudioMixPolicy.DuckScale(2), Is.EqualTo(1f));
            Assert.That(RcAudioMixPolicy.DuckScale(3), Is.EqualTo(.55f));
            Assert.That(RcAudioMixPolicy.DuckScale(4), Is.EqualTo(.35f));
        }
    }
}
