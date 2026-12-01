using Inosense.Movement;
using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Tests.EditMode
{
    public class JointAngleCalculatorTests
    {
        // Collinear triplet → 0 degrees (straight finger)
        [Test]
        public void Straight_Finger_Returns_Zero()
        {
            var lms = Collinear21();
            var angles = JointAngleCalculator.Compute(lms);
            foreach (var a in angles)
                Assert.That(a!.Value, Is.EqualTo(0f).Within(0.5f));
        }

        // 90-degree bend on IndexPIP
        [Test]
        public void Bent90_IndexPIP_ReturnsNear90()
        {
            var lms = Collinear21();
            // IndexPIP = id 2: triplet (5,6,7)
            lms[7] = lms[6] + new Vector3(0f, -0.03f, 0f); // bend finger 90 degrees at LM6
            lms[7] = lms[6] + new Vector3(0f, -0.03f, 0f);

            // Build a 90-degree bend: A is at +x from B, C is at +y from B
            lms[5] = new Vector3(0f,     0f, 0f);
            lms[6] = new Vector3(0.04f,  0f, 0f);
            lms[7] = new Vector3(0.04f, -0.03f, 0f); // 90 deg at lm6

            var angle = JointAngleCalculator.Compute(JointAngleId.IndexPIP, lms);
            Assert.That(angle, Is.Not.Null);
            Assert.That(angle!.Value, Is.EqualTo(90f).Within(1f));
        }

        // All 10 triplets are tested with straight landmarks → 0
        [Test]
        public void AllTenAngles_Straight_ReturnZero()
        {
            var lms = Collinear21();
            var angles = JointAngleCalculator.Compute(lms);
            Assert.That(angles.Length, Is.EqualTo(10));
            for (int i = 0; i < 10; i++)
            {
                Assert.That(angles[i], Is.Not.Null, $"JointAngleId {i} returned null for straight landmarks");
                Assert.That(angles[i]!.Value, Is.EqualTo(0f).Within(0.5f), $"JointAngleId {i}");
            }
        }

        // JointAngleId enum order: Thumb first (0,1) then fingers
        [Test]
        public void EnumOrder_IsThumbFirst()
        {
            Assert.That((int)JointAngleId.ThumbMCP,  Is.EqualTo(0));
            Assert.That((int)JointAngleId.ThumbIP,   Is.EqualTo(1));
            Assert.That((int)JointAngleId.IndexPIP,  Is.EqualTo(2));
            Assert.That((int)JointAngleId.IndexDIP,  Is.EqualTo(3));
            Assert.That((int)JointAngleId.MiddlePIP, Is.EqualTo(4));
            Assert.That((int)JointAngleId.MiddleDIP, Is.EqualTo(5));
            Assert.That((int)JointAngleId.RingPIP,   Is.EqualTo(6));
            Assert.That((int)JointAngleId.RingDIP,   Is.EqualTo(7));
            Assert.That((int)JointAngleId.PinkyPIP,  Is.EqualTo(8));
            Assert.That((int)JointAngleId.PinkyDIP,  Is.EqualTo(9));
        }

        // NaN landmarks → null
        [Test]
        public void NaN_Landmark_ReturnsNull()
        {
            var lms = Collinear21();
            lms[6] = new Vector3(float.NaN, 0f, 0f);
            var angle = JointAngleCalculator.Compute(JointAngleId.IndexPIP, lms);
            Assert.That(angle, Is.Null);
        }

        // Degenerate segment (zero length) → null
        [Test]
        public void DegenerateSegment_ReturnsNull()
        {
            var lms = Collinear21();
            lms[6] = lms[5]; // |A-B| = 0 for IndexPIP
            var angle = JointAngleCalculator.Compute(JointAngleId.IndexPIP, lms);
            Assert.That(angle, Is.Null);
        }

        // null array → all null
        [Test]
        public void NullArray_ReturnsAllNull()
        {
            var angles = JointAngleCalculator.Compute((Vector3[])null);
            Assert.That(angles.Length, Is.EqualTo(10));
            foreach (var a in angles)
                Assert.That(a, Is.Null);
        }

        // Single-id Compute and batch Compute must agree for the same landmark array
        [Test]
        public void Compute_SingleId_AgreesWithBatch()
        {
            var lms = Collinear21();
            lms[5] = new Vector3(0f, 0f, 0f);
            lms[6] = new Vector3(0.04f, 0f, 0f);
            lms[7] = new Vector3(0.04f, -0.03f, 0f); // 90 deg at lm6

            var single = JointAngleCalculator.Compute(JointAngleId.IndexPIP, lms);
            var batch  = JointAngleCalculator.Compute(lms);
            Assert.That(single, Is.Not.Null);
            Assert.That(batch[(int)JointAngleId.IndexPIP], Is.Not.Null);
            Assert.That(single!.Value, Is.EqualTo(batch[(int)JointAngleId.IndexPIP]!.Value).Within(0.001f));
        }

        // ---- helpers ----

        // 21 landmarks all in a straight line so all 10 angles are 0 degrees.
        private static Vector3[] Collinear21()
        {
            var lms = new Vector3[21];
            // Distribute along +X so every triplet is collinear
            for (int i = 0; i < 21; i++)
                lms[i] = new Vector3(i * 0.02f, 0f, 0f);
            return lms;
        }
    }
}
