using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Tests.EditMode
{
    public class MovementEvaluatorTests
    {
        // ---- helpers ----

        static Vector3[] Collinear21()
        {
            var lms = new Vector3[21];
            for (int i = 0; i < 21; i++)
                lms[i] = new Vector3(i * 0.02f, 0f, 0f);
            return lms; // all canonical angles compute to 0°
        }

        static MovementDefinition MakeDefinition(float targetAngle = 0f, float minus = 5f,
            float plus = 5f, HandSide side = HandSide.Right)
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = side;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[10];
            for (int i = 0; i < 10; i++)
                def.jointAngleRules[i] = new MovementDefinition.JointAngleRule
                    { jointId = (JointAngleId)i, targetAngle = targetAngle, minusTolerance = minus, plusTolerance = plus };
            return def;
        }

        static TrackingFrame MakeFrame(bool frameValid = true, HandSide trackedSide = HandSide.Right)
        {
            var hand = new HandData(true, Collinear21(), Collinear21());
            if (trackedSide == HandSide.Right)
                return new TrackingFrame(frameValid, HandData.Absent, hand);
            return new TrackingFrame(frameValid, hand, HandData.Absent);
        }

        static FailureReason Eval(MovementDefinition def, TrackingFrame frame) =>
            MovementEvaluator.Evaluate(frame, def).FailureReason;

        static MovementDefinition.DistanceRule DistanceRule(float min, float max) =>
            new MovementDefinition.DistanceRule {
                pointA = HandLandmarkId.ThumbTip,
                pointB = HandLandmarkId.IndexTip,
                minRatio = min,
                maxRatio = max,
            };

        // ---- struct shape ----

        [Test]
        public void MovementMatch_CarriesOnlyIsCorrectAndFailureReason()
        {
            var fields = typeof(MovementMatch)
                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
                .Select(f => f.Name).OrderBy(n => n).ToArray();
            Assert.That(fields, Is.EquivalentTo(new[] { "FailureReason", "IsCorrect" }),
                "Score and FailedJointIds must be removed.");
        }

        // ---- failure reasons ----

        [Test]
        public void NullDefinition_ReturnsInvalidDefinition()
        {
            var r = MovementEvaluator.Evaluate(TrackingFrame.Stale, null);
            Assert.That(r.FailureReason, Is.EqualTo(FailureReason.InvalidDefinition));
            Assert.That(r.IsCorrect, Is.False);
        }

        [Test]
        public void ZeroTolerance_ReturnsInvalidDefinition()
        {
            var def = MakeDefinition(minus: 0f);
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.InvalidDefinition));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void StaleFrame_ReturnsFrameStale()
        {
            var def = MakeDefinition();
            Assert.That(Eval(def, MakeFrame(frameValid: false)), Is.EqualTo(FailureReason.FrameStale));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void SelectedHandMissing_ReturnsSelectedHandMissing()
        {
            var def = MakeDefinition(side: HandSide.Right);
            // Only the left hand is tracked.
            Assert.That(Eval(def, MakeFrame(trackedSide: HandSide.Left)),
                Is.EqualTo(FailureReason.SelectedHandMissing));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void AllAnglesInRange_IsCorrect()
        {
            var def = MakeDefinition(targetAngle: 0f, minus: 5f, plus: 5f);
            var r = MovementEvaluator.Evaluate(MakeFrame(), def);
            Assert.That(r.IsCorrect, Is.True);
            Assert.That(r.FailureReason, Is.EqualTo(FailureReason.None));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void OutOfRange_ReturnsOutOfRange()
        {
            var def = MakeDefinition(targetAngle: 30f, minus: 5f, plus: 5f); // range [25,35], measured 0
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void DistanceRule_InRange_AndAnglesInRange_IsCorrect()
        {
            var def = MakeDefinition();
            def.distanceRules = new[] { DistanceRule(0.3f, 0.4f) };

            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void DistanceRule_OutOfRange_PreventsMatch()
        {
            var def = MakeDefinition();
            def.distanceRules = new[] { DistanceRule(0f, 0.2f) };

            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void DistanceRule_InvalidNormalizedLandmarks_PreventsMatch()
        {
            var def = MakeDefinition();
            def.distanceRules = new[] { DistanceRule(0f, 1f) };
            var hand = new HandData(true, null, Collinear21());
            var frame = new TrackingFrame(true, HandData.Absent, hand);

            Assert.That(Eval(def, frame), Is.EqualTo(FailureReason.InvalidNormalizedLandmarks));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void InvalidDistanceRule_ReturnsInvalidDefinition()
        {
            var def = MakeDefinition();
            def.distanceRules = new[] { new MovementDefinition.DistanceRule {
                pointA = HandLandmarkId.ThumbTip,
                pointB = HandLandmarkId.ThumbTip,
                minRatio = 0f,
                maxRatio = 1f,
            } };

            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.InvalidDefinition));
            ScriptableObject.DestroyImmediate(def);
        }

        // ---- inclusive bounds (measured == boundary → correct) ----

        [Test]
        public void LowerBound_Inclusive_IsCorrect()
        {
            // range [0, 10]; measured 0 == lower bound → correct
            var def = MakeDefinition(targetAngle: 5f, minus: 5f, plus: 5f);
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void JustBelowLowerBound_IsOutOfRange()
        {
            // range [0.1, ...]; measured 0 < 0.1 → out of range
            var def = MakeDefinition(targetAngle: 5f, minus: 4.9f, plus: 5f);
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void UpperBound_Inclusive_IsCorrect()
        {
            // range [-10, 0]; measured 0 == upper bound → correct
            var def = MakeDefinition(targetAngle: -5f, minus: 5f, plus: 5f);
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void JustAboveUpperBound_IsOutOfRange()
        {
            // range [-10, -0.1]; measured 0 > -0.1 → out of range
            var def = MakeDefinition(targetAngle: -5f, minus: 5f, plus: 4.9f);
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        // ---- asymmetric tolerance (minus != plus) ----

        [Test]
        public void AsymmetricTolerance_MinusSideDecidesMatch()
        {
            // Same measured (0) and target (3). Wide minus accepts; narrow minus rejects.
            var wide = MakeDefinition(targetAngle: 3f, minus: 5f, plus: 1f);  // range [-2, 4]
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), wide).IsCorrect, Is.True,
                "0 is within [-2, 4] — the larger minus tolerance accepts it.");

            var narrow = MakeDefinition(targetAngle: 3f, minus: 1f, plus: 5f); // range [2, 8]
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), narrow).FailureReason,
                Is.EqualTo(FailureReason.OutOfRange),
                "0 is below [2, 8] — the smaller minus tolerance rejects it.");

            ScriptableObject.DestroyImmediate(wide);
            ScriptableObject.DestroyImmediate(narrow);
        }

        // ---- JointAngleRule (selected rules only) ----

        static MovementDefinition MakeWithSelectedAngleRule(
            JointAngleId joint, float target, float minus, float plus,
            HandSide side = HandSide.Right)
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = side;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[]
            {
                new MovementDefinition.JointAngleRule
                    { jointId = joint, targetAngle = target, minusTolerance = minus, plusTolerance = plus }
            };
            return def;
        }

        [Test]
        public void SelectedAngleRule_InRange_IsCorrect()
        {
            // Collinear landmarks → ThumbIP = 0°; select only ThumbIP in [−5, 5].
            var def = MakeWithSelectedAngleRule(JointAngleId.ThumbIP, 0f, 5f, 5f);
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void SelectedAngleRule_OutOfRange_Fails()
        {
            // ThumbIP = 0°; target = 30°, range [25, 35] → out of range.
            var def = MakeWithSelectedAngleRule(JointAngleId.ThumbIP, 30f, 5f, 5f);
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void EmptyJointAngleRules_WithDistanceRule_IsValid()
        {
            // No angle rules selected; only distance rule → still a valid definition.
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[0]; // explicitly empty
            def.distanceRules   = new[] { DistanceRule(0.3f, 0.4f) };
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void NoRulesAtAll_WithNewFormat_ReturnsInvalidDefinition()
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules         = new MovementDefinition.JointAngleRule[0];
            def.distanceRules           = System.Array.Empty<MovementDefinition.DistanceRule>();
            def.fingerFlexionLimitRules = System.Array.Empty<FingerFlexionLimitRule>();
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.InvalidDefinition));
            ScriptableObject.DestroyImmediate(def);
        }

        // ---- D9.1: FingerFlexionLimitRule helpers ----

        static MovementDefinition MakeWithFlexionLimitRule(
            FingerFlexionFinger finger, float mcpMax, float pipMax, float dipMax,
            HandSide side = HandSide.Right)
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = side;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[0];
            def.fingerFlexionLimitRules = new FingerFlexionLimitRule[]
            {
                new FingerFlexionLimitRule { finger = finger, mcpMax = mcpMax, pipMax = pipMax, dipMax = dipMax }
            };
            return def;
        }

        // ---- D9.1: FingerFlexionLimitRule evaluator tests ----

        [Test]
        public void FingerFlexionLimitRule_StraightFinger_AllBelowMax_Passes()
        {
            // Collinear21 → all 0°; all three max = 10° → passes.
            var def = MakeWithFlexionLimitRule(FingerFlexionFinger.Middle, 10f, 10f, 10f);
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void FingerFlexionLimitRule_ZeroMax_ReturnsInvalidDefinition()
        {
            // All-three-zero is treated as missing/legacy data — rejected as InvalidDefinition.
            var def = MakeWithFlexionLimitRule(FingerFlexionFinger.Index, 0f, 0f, 0f);
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.InvalidDefinition));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void FingerFlexionLimitRule_NegativeMcpMax_ReturnsInvalidDefinition()
        {
            var def = MakeWithFlexionLimitRule(FingerFlexionFinger.Ring, -1f, 10f, 10f);
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.InvalidDefinition));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void MultipleFlexionLimitRules_AllMustPass_TripleAnd()
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[0];
            def.distanceRules   = new[] { DistanceRule(0.3f, 0.4f) };
            def.fingerFlexionLimitRules = new FingerFlexionLimitRule[]
            {
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Middle, mcpMax = 10f, pipMax = 10f, dipMax = 10f },
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Ring,   mcpMax = 10f, pipMax = 10f, dipMax = 10f },
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Pinky,  mcpMax = 10f, pipMax = 10f, dipMax = 10f },
            };
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void AngleAndDistanceAndFlexionLimit_AllMustPass_TripleAnd()
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[]
            {
                new MovementDefinition.JointAngleRule
                    { jointId = JointAngleId.ThumbIP, targetAngle = 0f, minusTolerance = 5f, plusTolerance = 5f }
            };
            def.distanceRules = new[] { DistanceRule(0.3f, 0.4f) };
            def.fingerFlexionLimitRules = new FingerFlexionLimitRule[]
            {
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Middle, mcpMax = 10f, pipMax = 10f, dipMax = 10f }
            };
            Assert.That(MovementEvaluator.Evaluate(MakeFrame(), def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void AngleAndFlexionLimit_AngleFailsPreventsMatch()
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[]
            {
                new MovementDefinition.JointAngleRule
                    { jointId = JointAngleId.ThumbIP, targetAngle = 30f, minusTolerance = 5f, plusTolerance = 5f }
            };
            def.fingerFlexionLimitRules = new FingerFlexionLimitRule[]
            {
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Middle, mcpMax = 10f, pipMax = 10f, dipMax = 10f }
            };
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        // ---- D9.1: bent finger helpers ----

        static Vector3[] BentAtStartMiddleFinger()
        {
            var lms     = Collinear21();
            var newDir  = new Vector3(0.707f, 0.707f, 0f);
            var mcp     = lms[9];
            lms[10] = mcp + newDir * 0.02f;
            lms[11] = lms[10] + newDir * 0.02f;
            lms[12] = lms[11] + newDir * 0.02f;
            return lms;
        }

        static Vector3[] BentAtMiddleMiddleFinger()
        {
            var lms    = Collinear21();
            var newDir = new Vector3(0.707f, 0.707f, 0f);
            var pip    = lms[10];
            lms[11] = pip + newDir * 0.02f;
            lms[12] = lms[11] + newDir * 0.02f;
            return lms;
        }

        static Vector3[] BentAtTipMiddleFinger()
        {
            var lms    = Collinear21();
            var newDir = new Vector3(0.707f, 0.707f, 0f);
            lms[12] = lms[11] + newDir * 0.02f;
            return lms;
        }

        static TrackingFrame MakeFrameWithWorldLandmarks(Vector3[] worldLms,
            HandSide side = HandSide.Right)
        {
            var hand = new HandData(true, Collinear21(), worldLms);
            if (side == HandSide.Right)
                return new TrackingFrame(true, HandData.Absent, hand);
            return new TrackingFrame(true, hand, HandData.Absent);
        }

        // ---- D9.1: MCP / PIP / DIP each reject independently ----

        [Test]
        public void FingerFlexionLimitRule_OnlyMcpExceeded_Rejects()
        {
            // start (mcp) ≈ 45° > mcpMax = 20°.
            var def   = MakeWithFlexionLimitRule(FingerFlexionFinger.Middle, 20f, 60f, 60f);
            var frame = MakeFrameWithWorldLandmarks(BentAtStartMiddleFinger());
            Assert.That(Eval(def, frame), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void FingerFlexionLimitRule_OnlyPipExceeded_Rejects()
        {
            // pip ≈ 45° > pipMax = 20°; mcp and dip are 0°.
            var def   = MakeWithFlexionLimitRule(FingerFlexionFinger.Middle, 60f, 20f, 60f);
            var frame = MakeFrameWithWorldLandmarks(BentAtMiddleMiddleFinger());
            Assert.That(Eval(def, frame), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void FingerFlexionLimitRule_OnlyDipExceeded_Rejects()
        {
            // dip ≈ 45° > dipMax = 20°; mcp and pip are 0°.
            var def   = MakeWithFlexionLimitRule(FingerFlexionFinger.Middle, 60f, 60f, 20f);
            var frame = MakeFrameWithWorldLandmarks(BentAtTipMiddleFinger());
            Assert.That(Eval(def, frame), Is.EqualTo(FailureReason.OutOfRange));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void FingerFlexionLimitRule_SubsetOfFingers_OnlySelectedEvaluated()
        {
            // Only Index selected. Middle bent; Index collinear → passes.
            var def   = MakeWithFlexionLimitRule(FingerFlexionFinger.Index, 10f, 10f, 10f);
            var frame = MakeFrameWithWorldLandmarks(BentAtMiddleMiddleFinger());
            Assert.That(MovementEvaluator.Evaluate(frame, def).IsCorrect, Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        // ---- D9.1: FingerFlexionLimitCalculator unit tests ----

        [Test]
        public void FingerFlexionLimitCalculator_ComputeAllFlexions_CollinearReturnsZero()
        {
            var lms = Collinear21();
            foreach (FingerFlexionFinger f in System.Enum.GetValues(typeof(FingerFlexionFinger)))
            {
                var (mcp, pip, dip) = FingerFlexionLimitCalculator.ComputeAllFlexions(f, lms);
                Assert.That(mcp.HasValue && pip.HasValue && dip.HasValue, Is.True, $"All flexions must have value for {f}");
                Assert.That(mcp.Value, Is.EqualTo(0f).Within(0.01f), $"mcp for {f}");
                Assert.That(pip.Value, Is.EqualTo(0f).Within(0.01f), $"pip for {f}");
                Assert.That(dip.Value, Is.EqualTo(0f).Within(0.01f), $"dip for {f}");
            }
        }

        // ---- D9.2: EvaluateDetailed multi-failure reporting ----

        [Test]
        public void EvaluateDetailed_MultipleRulesFail_ReportsAll()
        {
            // DistanceRule fails (ratio ~0.36 is outside [0,0.1]).
            // FlexionLimitRule for Middle fails (mcp=0 ≤ 60, pip=0 ≤ 60, but DIP: use BentAtTip with dipMax=20).
            // Actually create two flexion rules, both failing.
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.jointAngleRules = new MovementDefinition.JointAngleRule[0];
            def.distanceRules   = new[] { DistanceRule(0.9f, 1f) };   // fails: ratio ~0.36
            def.fingerFlexionLimitRules = new FingerFlexionLimitRule[]
            {
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Middle, mcpMax = 60f, pipMax = 60f, dipMax = 20f },
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Ring,   mcpMax = 10f, pipMax = 10f, dipMax = 10f },
            };

            // Frame: Index bent at DIP (tip) only → Middle DIP ≈ 45° > 20°; Ring straight → passes.
            var frame = MakeFrameWithWorldLandmarks(BentAtTipMiddleFinger());
            var report = MovementEvaluator.EvaluateDetailed(frame, def);

            Assert.That(report.HasMatch, Is.False, "Must not match when any rule fails");
            Assert.That(report.DistanceRulePassed, Is.Not.Null.And.Length.EqualTo(1));
            Assert.That(report.DistanceRulePassed[0], Is.False, "Distance rule must report failure");
            Assert.That(report.FlexionLimitPassed, Is.Not.Null.And.Length.EqualTo(2));
            Assert.That(report.FlexionLimitPassed[0], Is.False, "Middle flexion limit must report failure");
            Assert.That(report.FlexionLimitPassed[1], Is.True,  "Ring flexion limit must pass (straight)");
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void EvaluateDetailed_AllPass_HasMatchTrue()
        {
            var def = MakeWithFlexionLimitRule(FingerFlexionFinger.Middle, 10f, 10f, 10f);
            var report = MovementEvaluator.EvaluateDetailed(MakeFrame(), def);
            Assert.That(report.HasMatch, Is.True);
            Assert.That(report.FlexionLimitPassed, Is.Not.Null.And.Length.EqualTo(1));
            Assert.That(report.FlexionLimitPassed[0], Is.True);
            ScriptableObject.DestroyImmediate(def);
        }

        // ---- D9.4: Triple rule round-trip test ----

        [Test]
        public void FingerFlexionLimitRule_McpPipDip_RoundTripViaJson()
        {
            // Verifies that the three canonical fields persist correctly via JsonUtility.
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.fingerFlexionLimitRules = new FingerFlexionLimitRule[]
            {
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Ring, mcpMax = 30f, pipMax = 25f, dipMax = 20f }
            };
            string json = JsonUtility.ToJson(def);
            var copy = ScriptableObject.CreateInstance<MovementDefinition>();
            JsonUtility.FromJsonOverwrite(json, copy);
            Assert.That(copy.fingerFlexionLimitRules[0].mcpMax, Is.EqualTo(30f).Within(1e-3f), "mcpMax round-trips");
            Assert.That(copy.fingerFlexionLimitRules[0].pipMax, Is.EqualTo(25f).Within(1e-3f), "pipMax round-trips");
            Assert.That(copy.fingerFlexionLimitRules[0].dipMax, Is.EqualTo(20f).Within(1e-3f), "dipMax round-trips");
            ScriptableObject.DestroyImmediate(def);
            ScriptableObject.DestroyImmediate(copy);
        }

        // ---- D9.4: Legacy single-threshold/Closed data safely handled ----

        [Test]
        public void FingerFlexionLimitRule_AllZeroMax_ReturnsInvalidDefinition()
        {
            // Old Closed/single-threshold data deserializes with all three max = 0.
            // All-zero is treated as missing/legacy data and must be rejected.
            var def = MakeWithFlexionLimitRule(FingerFlexionFinger.Index, 0f, 0f, 0f);
            Assert.That(Eval(def, MakeFrame()), Is.EqualTo(FailureReason.InvalidDefinition));
            ScriptableObject.DestroyImmediate(def);
        }

        [Test]
        public void FingerFlexionLimitRule_AllZeroMax_BentFinger_Fails()
        {
            // All max = 0 but pip ≈ 45° → fails.
            var def   = MakeWithFlexionLimitRule(FingerFlexionFinger.Middle, 60f, 0f, 60f);
            var frame = MakeFrameWithWorldLandmarks(BentAtMiddleMiddleFinger());
            Assert.That(Eval(def, frame), Is.EqualTo(FailureReason.OutOfRange),
                "Zero pipMax with pip bent ≈ 45° must reject.");
            ScriptableObject.DestroyImmediate(def);
        }
    }
}
