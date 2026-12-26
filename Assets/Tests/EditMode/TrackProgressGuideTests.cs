using System.Reflection;
using NUnit.Framework;
using Presentation;
using UnityEngine;

namespace Tests.EditMode
{
    public sealed class TrackProgressGuideTests
    {
        private GameObject root;
        private TrackProgressGuide guide;

        [SetUp]
        public void CreateCrossing()
        {
            root = new GameObject("Track progress test");
            guide = root.AddComponent<TrackProgressGuide>();
            var start = Vector3.zero;
            var merge = new Vector3(20, 0, 0);
            var upperEntry = new Vector3(6, 4, -8);
            var upperExit = new Vector3(14, 4, 8);
            guide.Configure(new[]
            {
                Road(new Vector3(-10, 0, 0), start, 2, 3),
                Road(start, merge, 6),
                Road(start, upperEntry, 4),
                Road(upperEntry, upperExit, 5),
                Road(upperExit, merge, 6),
                Road(merge, new Vector3(30, 0, 0))
            }, new[] { new TrackProgressGuide.Gate(1, .8f), new TrackProgressGuide.Gate(6, 1f) });
            Assert.That(guide.TryPrepare(2), Is.True);
        }

        [TearDown]
        public void DestroyGuide() => Object.DestroyImmediate(root);

        [Test]
        public void SameFractionOfUnequalRoutesProducesTheSameRaceProgress()
        {
            // The raised route covers more meters and changes height, but both drivers are halfway to the merge.
            float low = Sample(new Vector3(10f, .6f, 0f), out var lower);
            float high = Sample(new Vector3(10f, 4.6f, 0f), out var upper);
            Assert.That(lower.PieceId, Is.EqualTo(2));
            Assert.That(upper.PieceId, Is.EqualTo(4));
            Assert.That(high, Is.EqualTo(low).Within(.0001f));

            Assert.That(Sample(new Vector3(12f, .6f, 0f), out _), Is.GreaterThan(high));
            Assert.That(Sample(new Vector3(8f, .6f, 0f), out _), Is.LessThan(high));
        }

        [Test]
        public void BothEdgesOfABankedRoadCountAtTheSameStation()
        {
            float slope = Mathf.Tan(12f * Mathf.Deg2Rad);
            float centerHeight = slope * 3f;
            guide.Configure(new[]
            {
                new TrackProgressGuide.Road(new[] { Vector3.zero, new Vector3(10f, centerHeight, 0f),
                    new Vector3(20f, 0f, 0f) }, 12f, 12f, System.Array.Empty<int>(), 12f)
            }, new[] { new TrackProgressGuide.Gate(1, 1f) });
            Assert.That(guide.TryPrepare(1), Is.True);
            var low = default(TrackProgressGuide.Cursor);
            var high = default(TrackProgressGuide.Cursor);
            Assert.That(guide.TrySample(new Vector3(10f, .6f + slope * .5f * .5f / 12f, 5.5f),
                0, ref low, out float lowProgress), Is.True);
            Assert.That(guide.TrySample(new Vector3(10f, .6f + slope * 11.5f * 11.5f / 12f, -5.5f),
                0, ref high, out float highProgress), Is.True);
            Assert.That(lowProgress, Is.EqualTo(highProgress).Within(.0001f));
        }

        [Test]
        public void CrossingDoesNotSwitchDecksOrSnapAcrossAnAirborneGap()
        {
            Sample(new Vector3(10, .6f, 0), out var lower);
            Sample(new Vector3(10, 4.6f, 0), out var upper);
            Vector3 upperPoint = new(10, 4.6f, 0);
            Vector3 lowerPoint = new(10, .6f, 0);
            Assert.That(guide.TrySample(upperPoint, 1, ref lower, out _), Is.False);
            Assert.That(lower.PieceId, Is.EqualTo(2));
            Assert.That(guide.TrySample(lowerPoint, 1, ref upper, out _), Is.False);
            Assert.That(upper.PieceId, Is.EqualTo(4));
            Assert.That(guide.TrySample(new Vector3(10, 2.4f, 0), 1, ref lower, out _), Is.False);
            Assert.That(guide.TrySample(upperPoint, 0, ref upper, out _), Is.False,
                "A driver who missed the required gate must not project into the next interval.");
        }

        [Test]
        public void BothRoutesJoinTheSameMergeStationWithoutAPlacementJump()
        {
            float fromLower = Sample(new Vector3(19.9f, .6f, 0), out var lower);
            Vector3 raisedApproach = Vector3.Lerp(new Vector3(14, 4, 8), new Vector3(20, 0, 0), .99f);
            float fromUpper = Sample(raisedApproach + Vector3.up * .6f, out var upper);
            Assert.That(lower.PieceId, Is.EqualTo(2));
            Assert.That(upper.PieceId, Is.EqualTo(5));

            Vector3 joined = new(21.25f, .6f, 0f);
            Assert.That(guide.TrySample(joined, 1, ref lower, out float lowerAfter), Is.True);
            Assert.That(guide.TrySample(joined, 1, ref upper, out float upperAfter), Is.True);
            Assert.That(lower.PieceId, Is.EqualTo(6));
            Assert.That(upper.PieceId, Is.EqualTo(6));
            Assert.That(lowerAfter, Is.EqualTo(upperAfter));
            Assert.That(lowerAfter - fromLower, Is.InRange(0f, .05f));
            Assert.That(upperAfter - fromUpper, Is.InRange(0f, .05f));
        }

        [Test]
        public void CircuitStartProjectsIntoTheNewLapRatherThanOntoTheOverlappingFinishSocket()
        {
            Vector3 start = Vector3.zero;
            Vector3 fork = new(10, 0, 0);
            Vector3 merge = new(10, 0, 10);
            Vector3 lastTurn = new(0, 0, 10);
            guide.Configure(new[]
            {
                Road(start, fork, 2, 3),
                Road(fork, merge, 4),
                Road(fork, new Vector3(15, 0, 5), 5),
                Road(merge, lastTurn, 6),
                Road(new Vector3(15, 0, 5), merge, 4),
                Road(lastTurn, start)
            }, new[] { new TrackProgressGuide.Gate(1, .8f), new TrackProgressGuide.Gate(6, 1f) });
            Assert.That(guide.TryPrepare(2), Is.True);

            var beforeFinish = default(TrackProgressGuide.Cursor);
            Assert.That(guide.TrySample(new Vector3(0, .6f, .25f), 1, ref beforeFinish, out float finish), Is.True);
            Assert.That(beforeFinish.PieceId, Is.EqualTo(6));
            Assert.That(finish, Is.GreaterThan(.95f));

            var afterFinish = default(TrackProgressGuide.Cursor);
            Assert.That(guide.TrySample(new Vector3(.25f, .6f, 0), 0, ref afterFinish, out float nextLap), Is.True);
            Assert.That(afterFinish.PieceId, Is.EqualTo(1));
            Assert.That(nextLap, Is.LessThan(.1f));

            const BindingFlags runtimeMethod = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(TrackProgressGuide).GetMethod("SetReversed", runtimeMethod).Invoke(guide, null);
            var reverseFinish = (TrackProgressGuide.Cursor)typeof(TrackProgressGuide)
                .GetMethod("AtAcceptedGate", runtimeMethod).Invoke(guide, new object[] { 1 });
            Assert.That(guide.TrySample(new Vector3(0, .6f, 1f), 0, ref reverseFinish, out float reverseStart),
                Is.True);
            Assert.That(reverseFinish.PieceId, Is.EqualTo(6));
            Assert.That(guide.TrySample(new Vector3(0, .6f, 3f), 0, ref reverseFinish, out float reverseProgress),
                Is.True);
            Assert.That(reverseProgress, Is.GreaterThan(reverseStart));
        }

        private float Sample(Vector3 point, out TrackProgressGuide.Cursor cursor)
        {
            cursor = default;
            Assert.That(guide.TrySample(point, 1, ref cursor, out float progress), Is.True, point.ToString());
            return progress;
        }

        private static TrackProgressGuide.Road Road(Vector3 from, Vector3 to, params int[] next) =>
            new(new[] { from, to }, 5f, 5f, next);
    }
}
