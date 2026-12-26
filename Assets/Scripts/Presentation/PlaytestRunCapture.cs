using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Profiling;

namespace Presentation
{
    internal sealed class PlaytestRunCapture
    {
        private const int MaximumFrames = 120_000;
        private const int MaximumSnapshots = 24_000;
        private const double MemorySampleIntervalSeconds = 1;

        internal readonly struct Context
        {
            public readonly string Role, Track;
            public readonly int Humans, Bots;

            public Context(string role, string track, int humans, int bots)
            {
                Role = role;
                Track = track;
                Humans = humans;
                Bots = bots;
            }
        }

        [Serializable]
        private struct FrameSample
        {
            public double seconds;
            public float frameMs, raceSeconds, latestCpuMs, latestGpuMs;
            public int nextCheckpoint;
        }

        [Serializable]
        private struct MemorySample
        {
            public double seconds;
            public long managedUsedBytes, unityAllocatedBytes, unityReservedBytes;
            public int wasmHeapSizeMb;
        }

        [Serializable]
        private struct SnapshotSample
        {
            public double seconds;
            public float raceSeconds;
            public ulong sequence, rttMs, acknowledgedInput;
            public int payloadBytes, nextCheckpoint;
            public uint recoveryRevision;
            public bool reliable;
        }

        [Serializable]
        private sealed class Log
        {
            public int formatVersion = 1;
            public string startedUtc, gameVersion, buildGuid, platform, cpu, gpu, graphicsApi, role, track, visualStyle;
            public int width, height, targetFrameRate, vSyncCount, humanRacers, bots;
            public bool detailedFrameTiming, reachedSampleLimit;
            public List<FrameSample> frames = new(MaximumFrames);
            public List<MemorySample> memory = new(600);
            public List<SnapshotSample> snapshots;
        }

        private readonly Log log;
        private readonly double startedAt;
        private readonly string filename;
        private readonly FrameTiming[] timing;
        private double nextMemorySampleAt;
        private int startupFrames = 2;

        public bool IsOnline => log.snapshots != null;
        public bool AtLimit => log.frames.Count == MaximumFrames || log.snapshots?.Count == MaximumSnapshots;

        public PlaytestRunCapture(Context context, string visualStyle)
        {
            DateTime utc = DateTime.UtcNow;
            filename = "after-hours-run-" + utc.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) +
                "-" + context.Role + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json";
            if (FrameTimingManager.IsFeatureEnabled())
                timing = new FrameTiming[1];
            log = new Log
            {
                startedUtc = utc.ToString("O", CultureInfo.InvariantCulture),
                gameVersion = Application.version,
                buildGuid = Application.buildGUID,
                platform = Application.platform.ToString(),
                cpu = SystemInfo.processorType,
                gpu = SystemInfo.graphicsDeviceName,
                graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                role = context.Role,
                track = context.Track,
                visualStyle = visualStyle,
                width = Screen.width,
                height = Screen.height,
                targetFrameRate = Application.targetFrameRate,
                vSyncCount = QualitySettings.vSyncCount,
                humanRacers = context.Humans,
                bots = context.Bots,
                detailedFrameTiming = timing != null,
                snapshots = context.Role == "offline" ? null : new List<SnapshotSample>(MaximumSnapshots)
            };
            startedAt = Time.realtimeSinceStartupAsDouble;
        }

        public void AddFrame(float raceSeconds, int nextCheckpoint)
        {
            if (startupFrames > 0)
            {
                // The next frame's delta includes the cost of starting the capture.
                startupFrames--;
                return;
            }
            if (AtLimit) return;
            var sample = new FrameSample
            {
                seconds = Time.realtimeSinceStartupAsDouble - startedAt,
                frameMs = Time.unscaledDeltaTime * 1000f,
                raceSeconds = raceSeconds,
                nextCheckpoint = nextCheckpoint
            };
            if (timing != null)
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                {
                    sample.latestCpuMs = (float)timing[0].cpuFrameTime;
                    sample.latestGpuMs = (float)timing[0].gpuFrameTime;
                }
            }
            log.frames.Add(sample);
            if (sample.seconds >= nextMemorySampleAt)
            {
                log.memory.Add(ReadMemory(sample.seconds));
                nextMemorySampleAt = sample.seconds + MemorySampleIntervalSeconds;
            }
        }

        private static MemorySample ReadMemory(double seconds)
        {
            long allocated = Profiler.GetTotalAllocatedMemoryLong();
            long reserved = Profiler.GetTotalReservedMemoryLong();
            var sample = new MemorySample
            {
                seconds = seconds,
                managedUsedBytes = GC.GetTotalMemory(false),
                unityAllocatedBytes = allocated > 0 ? allocated : -1,
                unityReservedBytes = reserved > 0 ? reserved : -1,
                wasmHeapSizeMb = -1
            };
#if UNITY_WEBGL && !UNITY_EDITOR
            // In a web player Unity reports the current WASM heap size through this property.
            int heapSize = SystemInfo.systemMemorySize;
            if (heapSize > 0) sample.wasmHeapSizeMb = heapSize;
#endif
            return sample;
        }

        public void AddSnapshot(double observedAt, ulong sequence, float raceSeconds, ulong rttMs,
            int payloadBytes, bool reliable, int nextCheckpoint, ulong acknowledgedInput, uint recoveryRevision)
        {
            if (!IsOnline || AtLimit) return;
            log.snapshots.Add(new SnapshotSample
            {
                seconds = observedAt - startedAt,
                sequence = sequence,
                raceSeconds = raceSeconds,
                rttMs = rttMs,
                payloadBytes = payloadBytes,
                reliable = reliable,
                nextCheckpoint = nextCheckpoint,
                acknowledgedInput = acknowledgedInput,
                recoveryRevision = recoveryRevision
            });
        }

        public string Export()
        {
            log.reachedSampleLimit = AtLimit;
            string json = JsonUtility.ToJson(log);
#if UNITY_WEBGL && !UNITY_EDITOR
            DownloadJson(filename, json);
            return filename;
#else
            string directory = Path.Combine(Application.persistentDataPath, "PlaytestRuns");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, filename);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, path);
            return path;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal", EntryPoint = "ReReVoltDownloadTrackLayout")]
        private static extern void DownloadJson(string filename, string json);
#endif
    }
}
