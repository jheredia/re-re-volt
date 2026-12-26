using System;
using UnityEngine;

namespace AudioPresentation
{
    /// <summary>Per-cue gain trims for the shared race audio mix.</summary>
    public sealed class RaceSfxTuning : ScriptableObject
    {
        [Serializable]
        private struct CueTrim
        {
            public AudioCueId cue;
            [Range(0f, 2f)] public float gain;
        }

        [SerializeField, Tooltip("Gain multiplier for each cue. 0 mutes it, 1 uses its authored level.")]
        private CueTrim[] cueTrims;
        private float[] gains;

        internal static RaceSfxTuning Load() => Resources.Load<RaceSfxTuning>(nameof(RaceSfxTuning));

        internal float GainFor(AudioCueId cue)
        {
            int index = (int)cue;
            return gains != null && index >= 0 && index < gains.Length ? gains[index] : 1f;
        }

        private void OnEnable() => CacheGains();
        private void OnValidate() => CacheGains();

        private void CacheGains()
        {
            var updated = new float[(int)AudioCueId.Count];
            for (int i = 0; i < updated.Length; i++) updated[i] = 1f;
            if (cueTrims != null)
                foreach (CueTrim trim in cueTrims)
                {
                    int index = (int)trim.cue;
                    if (index >= 0 && index < updated.Length && !float.IsNaN(trim.gain))
                        updated[index] = Mathf.Clamp(trim.gain, 0f, 2f);
                }
            gains = updated;
        }
    }
}
