using AI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Tests.EditMode
{
    public sealed class AIDrivingPolicyTests
    {
        [Test]
        public void StraightGuidanceUsesNeutralForwardCommand()
        {
            AIDrivingDecision decision = AIDrivingPolicy.Evaluate(new Vector3(0f, 0f, 10f), 12f);

            Assert.That(decision.Throttle, Is.EqualTo(.92f).Within(.001f));
            Assert.That(decision.Steer, Is.Zero.Within(.001f));
            Assert.That(decision.Brake, Is.Zero);
        }

        [TestCase(-10f, -1f)]
        [TestCase(10f, 1f)]
        public void SideGuidanceSteersTowardTarget(float targetX, float expectedSign)
        {
            AIDrivingDecision decision = AIDrivingPolicy.Evaluate(new Vector3(targetX, 0f, 1f), 30f);

            Assert.That(Mathf.Sign(decision.Steer), Is.EqualTo(expectedSign));
            Assert.That(decision.Brake, Is.GreaterThan(0f));
            Assert.That(decision.Throttle, Is.LessThan(.6f));
        }

        [Test]
        public void BehindGuidanceRemainsBoundedAndTurnsDeterministically()
        {
            AIDrivingDecision decision = AIDrivingPolicy.Evaluate(new Vector3(.1f, 0f, -5f), 40f);

            Assert.That(decision.Throttle, Is.InRange(-1f, 1f));
            Assert.That(decision.Steer, Is.InRange(-1f, 1f));
            Assert.That(decision.Brake, Is.InRange(0f, 1f));
            Assert.That(decision.Steer, Is.GreaterThan(0f));
        }

        [Test]
        public void PerpendicularRouteLegsUseLaneAlignedCornerInsteadOfDiagonalBarrierCut()
        {
            bool found = AIDrivingPolicy.TryCalculateTurnPoint(
                new Vector3(-8f, .2f, -14.35f), Vector3.left,
                new Vector3(-15.65f, .2f, 0f), Vector3.forward,
                out Vector3 turnPoint);

            Assert.That(found, Is.True);
            Assert.That(Vector3.Distance(turnPoint, new Vector3(-15.65f, .2f, -14.35f)),
                Is.LessThan(.0001f));
        }

        [Test]
        public void ParallelRouteLegsContinueDirectlyToCheckpoint()
        {
            bool found = AIDrivingPolicy.TryCalculateTurnPoint(
                new Vector3(-15.65f, .2f, 0f), Vector3.forward,
                new Vector3(-15.65f, .2f, 10f), Vector3.forward,
                out _);

            Assert.That(found, Is.False);
        }

        [TestCase(-16.4f, -.65f)]
        [TestCase(-13.6f, .65f)]
        public void SpawnSideSelectsMatchingLaneWithoutCrossingTheGrid(float gridX, float expectedOffset)
        {
            float laneOffset = AIDrivingPolicy.CalculateSpawnLaneOffset(
                new Vector3(gridX, .76f, -7f),
                new Vector3(-15f, 1.2f, 0f),
                Vector3.right);

            Assert.That(laneOffset, Is.EqualTo(expectedOffset));
        }

        [Test]
        public void UpcomingPerpendicularTurnCapsApproachAndBrakesBeforeTheCheckpoint()
        {
            AIDrivingDecision decision = AIDrivingPolicy.Evaluate(Vector3.forward * 12f, 38f, true);

            Assert.That(decision.Throttle, Is.EqualTo(.52f));
            Assert.That(decision.Steer, Is.Zero);
            Assert.That(decision.Brake, Is.EqualTo(.65f));
        }

        [Test]
        public void BakedDrivingAcceleratesOnStraightAndBrakesToCornerSpeed()
        {
            Vector3 straightAhead = Vector3.forward * 8f;
            AIDrivingDecision straight = AIDrivingPolicy.EvaluateBaked(straightAhead, 55f, float.PositiveInfinity);
            AIDrivingDecision approaching = AIDrivingPolicy.EvaluateBaked(straightAhead, 35f, 20f);
            AIDrivingDecision slow = AIDrivingPolicy.EvaluateBaked(straightAhead, 12f, 20f);

            Assert.That(straight.Throttle, Is.EqualTo(1f));
            Assert.That(straight.Brake, Is.Zero);
            Assert.That(approaching.Throttle, Is.Zero);
            Assert.That(approaching.Brake, Is.EqualTo(.65f));
            Assert.That(slow.Throttle, Is.EqualTo(1f));
            Assert.That(slow.Brake, Is.Zero);
        }

        [Test]
        public void BakedGuideAnticipatesCornerAcrossGateWithoutBrakingAlongWholeStraight()
        {
            GameObject checkpoint = new("BakedTurnTestCheckpoint");
            GameObject next = new("BakedTurnNextCheckpoint");
            try
            {
                AIBakedRacingLine line = checkpoint.AddComponent<AIBakedRacingLine>();
                AIBakedRacingLine afterGate = next.AddComponent<AIBakedRacingLine>();
                line.Configure(new[] { Vector3.zero, Vector3.forward * 29f, Vector3.forward * 30f });
                afterGate.Configure(new[] { Vector3.forward * 30f, Vector3.forward * 30f + Vector3.right });
                line.SampleDrivingGuide(Vector3.zero, 45f, afterGate, 0f, out float far, out _);
                line.SampleDrivingGuide(Vector3.forward * 27f, 45f, afterGate, 0f, out float near, out _);
                Assert.That(far, Is.EqualTo(float.PositiveInfinity));
                Assert.That(near, Is.LessThan(26f));
            }
            finally
            {
                Object.DestroyImmediate(checkpoint);
                Object.DestroyImmediate(next);
            }
        }

        [Test]
        public void BakedGuideBrakesBeforeEnteringAnAuthoredSlowSection()
        {
            GameObject checkpoint = new("FastApproachCheckpoint");
            GameObject next = new("SlowSectionCheckpoint");
            try
            {
                AIBakedRacingLine line = checkpoint.AddComponent<AIBakedRacingLine>();
                AIBakedRacingLine slowSection = next.AddComponent<AIBakedRacingLine>();
                line.Configure(new[] { Vector3.zero, Vector3.forward * 40f });
                slowSection.Configure(new[] { Vector3.forward * 40f, Vector3.forward * 60f });
                var settings = new SerializedObject(slowSection);
                settings.FindProperty("maximumSpeedKph").floatValue = 23f;
                settings.ApplyModifiedPropertiesWithoutUndo();

                line.SampleDrivingGuide(Vector3.zero, 50f, slowSection, 0f, out float far, out _);
                line.SampleDrivingGuide(Vector3.forward * 37f, 50f, slowSection, 0f, out float near, out _);
                line.SampleDrivingGuide(Vector3.forward * 40f, 50f, slowSection, 0f, out float gate, out _);

                Assert.That(far, Is.EqualTo(float.PositiveInfinity));
                Assert.That(near, Is.InRange(23f, 35f));
                Assert.That(gate, Is.EqualTo(23f).Within(.001f));
            }
            finally
            {
                Object.DestroyImmediate(checkpoint);
                Object.DestroyImmediate(next);
            }
        }

        [Test]
        public void BakedGuideSteersThroughGateAndReturnsToGateIfOvershot()
        {
            GameObject checkpoint = new("BakedLineTestCheckpoint");
            try
            {
                AIBakedRacingLine line = checkpoint.AddComponent<AIBakedRacingLine>();
                var points = new Vector3[11];
                for (int i = 0; i < points.Length; i++) points[i] = Vector3.forward * i;
                line.Configure(points);
                Vector3 approach = line.SampleDrivingGuide(Vector3.forward * 9f, 40f, null, 0f, out _, out float progress);
                Vector3 missed = line.SampleDrivingGuide(Vector3.forward * 12f, 40f, null, 0f, out _, out _);
                Assert.That(progress, Is.EqualTo(.9f).Within(.001f));
                Assert.That(approach.z, Is.GreaterThan(10f));
                Assert.That(missed.z, Is.EqualTo(10f));
            }
            finally
            {
                Object.DestroyImmediate(checkpoint);
            }
        }
    }
}
