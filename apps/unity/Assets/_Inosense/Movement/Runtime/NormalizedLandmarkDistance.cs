using UnityEngine;

namespace Inosense.Movement
{
    // Shared by Runtime and the authoring Editor. All distance-rule validation and
    // normalized-landmark ratio math stays behind this single seam.
    public static class NormalizedLandmarkDistance
    {
        private const float MinimumReferenceLength = 0.00001f;

        public static bool IsValidRule(MovementDefinition.DistanceRule rule)
        {
            return IsLandmarkId(rule.pointA) &&
                   IsLandmarkId(rule.pointB) &&
                   rule.pointA != rule.pointB &&
                   float.IsFinite(rule.minRatio) &&
                   float.IsFinite(rule.maxRatio) &&
                   rule.minRatio >= 0f &&
                   rule.maxRatio >= rule.minRatio;
        }

        public static bool TryGetRatio(Vector3[] normalizedLandmarks, int pointA, int pointB,
            out float ratio)
        {
            ratio = 0f;
            if (!IsLandmarkId(pointA) || !IsLandmarkId(pointB) || pointA == pointB ||
                !HasFiniteLandmarks(normalizedLandmarks))
                return false;

            float reference = Vector3.Distance(
                normalizedLandmarks[HandLandmarkId.IndexMcp],
                normalizedLandmarks[HandLandmarkId.PinkyMcp]);
            if (!float.IsFinite(reference) || reference <= MinimumReferenceLength)
                return false;

            float distance = Vector3.Distance(normalizedLandmarks[pointA], normalizedLandmarks[pointB]);
            if (!float.IsFinite(distance)) return false;

            ratio = distance / reference;
            return float.IsFinite(ratio);
        }

        public static bool HasFiniteLandmarks(Vector3[] landmarks)
        {
            if (landmarks == null || landmarks.Length < HandLandmarkId.Count) return false;
            for (int i = 0; i < HandLandmarkId.Count; i++)
            {
                var landmark = landmarks[i];
                if (!float.IsFinite(landmark.x) || !float.IsFinite(landmark.y) ||
                    !float.IsFinite(landmark.z))
                    return false;
            }
            return true;
        }

        public static bool IsLandmarkId(int landmarkId) =>
            landmarkId >= 0 && landmarkId < HandLandmarkId.Count;
    }
}
