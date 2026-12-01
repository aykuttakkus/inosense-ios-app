namespace Inosense.Movement
{
    public enum FailureReason
    {
        None,
        FrameStale,
        SelectedHandMissing,
        InvalidAngle,
        InvalidDefinition,
        InvalidNormalizedLandmarks,
        OutOfRange,
    }

    public readonly struct MovementMatch
    {
        public readonly bool IsCorrect;
        public readonly FailureReason FailureReason;

        public MovementMatch(bool isCorrect, FailureReason reason)
        {
            IsCorrect = isCorrect;
            FailureReason = reason;
        }
    }

    // D9.2 — Per-rule pass/fail detail for diagnostic purposes.
    // HasMatch is true only when every rule passes. Rule arrays parallel the
    // definition's active rule lists; a null array means no rules of that kind.
    public readonly struct EvaluationReport
    {
        public readonly bool HasMatch;
        public readonly FailureReason FailureReason;
        public readonly bool[] AngleRulePassed;
        public readonly bool[] DistanceRulePassed;
        public readonly bool[] FlexionLimitPassed;

        public EvaluationReport(bool hasMatch, FailureReason reason,
            bool[] angleRulePassed, bool[] distanceRulePassed, bool[] flexionLimitPassed)
        {
            HasMatch = hasMatch;
            FailureReason = reason;
            AngleRulePassed = angleRulePassed;
            DistanceRulePassed = distanceRulePassed;
            FlexionLimitPassed = flexionLimitPassed;
        }
    }

    public static class MovementEvaluator
    {
        public static MovementMatch Evaluate(TrackingFrame frame, MovementDefinition definition)
        {
            try { return EvaluateInternal(frame, definition); }
            catch { return new MovementMatch(false, FailureReason.InvalidDefinition); }
        }

        // D9.2 — Evaluates every active rule without short-circuiting; returns per-rule results.
        public static EvaluationReport EvaluateDetailed(TrackingFrame frame, MovementDefinition definition)
        {
            try { return EvaluateDetailedInternal(frame, definition); }
            catch { return new EvaluationReport(false, FailureReason.InvalidDefinition, null, null, null); }
        }

        private static MovementMatch EvaluateInternal(TrackingFrame frame, MovementDefinition definition)
        {
            if (definition == null)
                return new MovementMatch(false, FailureReason.InvalidDefinition);

            int angleCount    = definition.jointAngleRules         != null ? definition.jointAngleRules.Length         : 0;
            int distanceCount = definition.distanceRules           != null ? definition.distanceRules.Length           : 0;
            int fingerCount   = definition.fingerFlexionLimitRules != null ? definition.fingerFlexionLimitRules.Length  : 0;

            if (angleCount + distanceCount + fingerCount == 0)
                return new MovementMatch(false, FailureReason.InvalidDefinition);

            var hand = definition.handSide == HandSide.Right ? frame.RightHand : frame.LeftHand;

            if (!frame.IsValid)
                return new MovementMatch(false, FailureReason.FrameStale);

            if (!hand.IsTracked)
                return new MovementMatch(false, FailureReason.SelectedHandMissing);

            // Validate angle rule tolerances.
            for (int i = 0; i < angleCount; i++)
            {
                var r = definition.jointAngleRules[i];
                if (r.minusTolerance <= 0f || r.plusTolerance <= 0f)
                    return new MovementMatch(false, FailureReason.InvalidDefinition);
            }

            // Validate distance rules.
            if (definition.distanceRules != null)
                for (int i = 0; i < definition.distanceRules.Length; i++)
                    if (!NormalizedLandmarkDistance.IsValidRule(definition.distanceRules[i]))
                        return new MovementMatch(false, FailureReason.InvalidDefinition);

            // Validate finger flexion limit rules.
            if (definition.fingerFlexionLimitRules != null)
                for (int i = 0; i < definition.fingerFlexionLimitRules.Length; i++)
                    if (!FingerFlexionLimitCalculator.IsValid(definition.fingerFlexionLimitRules[i]))
                        return new MovementMatch(false, FailureReason.InvalidDefinition);

            // Evaluate joint angle rules.
            for (int i = 0; i < angleCount; i++)
            {
                var r = definition.jointAngleRules[i];
                var measured = JointAngleCalculator.Compute(r.jointId, hand.WorldLandmarks);
                if (measured == null)
                    return new MovementMatch(false, FailureReason.InvalidAngle);
                if (measured.Value < r.targetAngle - r.minusTolerance ||
                    measured.Value > r.targetAngle + r.plusTolerance)
                    return new MovementMatch(false, FailureReason.OutOfRange);
            }

            // Evaluate distance rules.
            if (definition.distanceRules != null)
                for (int i = 0; i < definition.distanceRules.Length; i++)
                {
                    var rule = definition.distanceRules[i];
                    if (!NormalizedLandmarkDistance.TryGetRatio(
                            hand.NormalizedLandmarks, rule.pointA, rule.pointB, out float ratio))
                        return new MovementMatch(false, FailureReason.InvalidNormalizedLandmarks);
                    if (ratio < rule.minRatio || ratio > rule.maxRatio)
                        return new MovementMatch(false, FailureReason.OutOfRange);
                }

            // Evaluate finger flexion limit rules.
            if (definition.fingerFlexionLimitRules != null)
                for (int i = 0; i < definition.fingerFlexionLimitRules.Length; i++)
                    if (!FingerFlexionLimitCalculator.Evaluate(definition.fingerFlexionLimitRules[i], hand.WorldLandmarks))
                        return new MovementMatch(false, FailureReason.OutOfRange);

            return new MovementMatch(true, FailureReason.None);
        }

        private static EvaluationReport EvaluateDetailedInternal(TrackingFrame frame, MovementDefinition definition)
        {
            if (definition == null)
                return new EvaluationReport(false, FailureReason.InvalidDefinition, null, null, null);

            int angleCount    = definition.jointAngleRules         != null ? definition.jointAngleRules.Length         : 0;
            int distanceCount = definition.distanceRules           != null ? definition.distanceRules.Length           : 0;
            int fingerCount   = definition.fingerFlexionLimitRules != null ? definition.fingerFlexionLimitRules.Length  : 0;

            if (angleCount + distanceCount + fingerCount == 0)
                return new EvaluationReport(false, FailureReason.InvalidDefinition, null, null, null);

            var hand = definition.handSide == HandSide.Right ? frame.RightHand : frame.LeftHand;

            if (!frame.IsValid)
                return new EvaluationReport(false, FailureReason.FrameStale, null, null, null);

            if (!hand.IsTracked)
                return new EvaluationReport(false, FailureReason.SelectedHandMissing, null, null, null);

            // Validate tolerances and rules up-front.
            for (int i = 0; i < angleCount; i++)
            {
                var r = definition.jointAngleRules[i];
                if (r.minusTolerance <= 0f || r.plusTolerance <= 0f)
                    return new EvaluationReport(false, FailureReason.InvalidDefinition, null, null, null);
            }

            if (definition.distanceRules != null)
                for (int i = 0; i < definition.distanceRules.Length; i++)
                    if (!NormalizedLandmarkDistance.IsValidRule(definition.distanceRules[i]))
                        return new EvaluationReport(false, FailureReason.InvalidDefinition, null, null, null);

            if (definition.fingerFlexionLimitRules != null)
                for (int i = 0; i < definition.fingerFlexionLimitRules.Length; i++)
                    if (!FingerFlexionLimitCalculator.IsValid(definition.fingerFlexionLimitRules[i]))
                        return new EvaluationReport(false, FailureReason.InvalidDefinition, null, null, null);

            bool allPassed = true;
            FailureReason firstReason = FailureReason.None;

            // Angle rules.
            bool[] anglePassed = angleCount > 0 ? new bool[angleCount] : null;
            for (int i = 0; i < angleCount; i++)
            {
                var r = definition.jointAngleRules[i];
                var measured = JointAngleCalculator.Compute(r.jointId, hand.WorldLandmarks);
                bool ok = measured.HasValue &&
                          measured.Value >= r.targetAngle - r.minusTolerance &&
                          measured.Value <= r.targetAngle + r.plusTolerance;
                anglePassed[i] = ok;
                if (!ok && allPassed)
                {
                    allPassed = false;
                    firstReason = measured.HasValue ? FailureReason.OutOfRange : FailureReason.InvalidAngle;
                }
            }

            // Distance rules.
            bool[] distancePassed = distanceCount > 0 ? new bool[distanceCount] : null;
            if (definition.distanceRules != null)
                for (int i = 0; i < definition.distanceRules.Length; i++)
                {
                    var rule = definition.distanceRules[i];
                    bool ok = NormalizedLandmarkDistance.TryGetRatio(
                                  hand.NormalizedLandmarks, rule.pointA, rule.pointB, out float ratio)
                              && ratio >= rule.minRatio && ratio <= rule.maxRatio;
                    distancePassed[i] = ok;
                    if (!ok && allPassed)
                    {
                        allPassed = false;
                        firstReason = FailureReason.OutOfRange;
                    }
                }

            // Finger flexion limit rules.
            bool[] flexionPassed = fingerCount > 0 ? new bool[fingerCount] : null;
            if (definition.fingerFlexionLimitRules != null)
                for (int i = 0; i < definition.fingerFlexionLimitRules.Length; i++)
                {
                    bool ok = FingerFlexionLimitCalculator.Evaluate(definition.fingerFlexionLimitRules[i], hand.WorldLandmarks);
                    flexionPassed[i] = ok;
                    if (!ok && allPassed)
                    {
                        allPassed = false;
                        firstReason = FailureReason.OutOfRange;
                    }
                }

            return new EvaluationReport(allPassed, firstReason, anglePassed, distancePassed, flexionPassed);
        }
    }
}
