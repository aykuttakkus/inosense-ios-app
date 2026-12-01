using System;
using UnityEngine;

namespace Inosense.Movement
{
    [CreateAssetMenu(menuName = "Inosense/Movement/Movement Definition")]
    public sealed class MovementDefinition : ScriptableObject
    {
        public HandSide handSide;

        [Serializable]
        public struct JointAngleRule
        {
            public JointAngleId jointId;
            public float targetAngle;
            public float minusTolerance;
            public float plusTolerance;
        }

        [Serializable]
        public struct DistanceRule
        {
            public int pointA;
            public int pointB;
            public float minRatio;
            public float maxRatio;
        }

        public JointAngleRule[] jointAngleRules;
        public DistanceRule[] distanceRules;
        public FingerFlexionLimitRule[] fingerFlexionLimitRules;
    }
}
