using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementPreviewTests
    {
        private static float[] Angles(params float[] a) => a;

        // ── Pose + canonical round-trip ───────────────────────────────────────

        [Test]
        public void Neutral_RoundTripsCleanly()
        {
            var p = new MovementPreview();
            bool ok = p.Validate(new float[10], HandSide.Right, out float maxError);
            Assert.That(ok, Is.True);
            Assert.That(maxError, Is.LessThan(0.5f));
        }

        [Test]
        public void VariedAngles_RoundTripWithinHalfDegree()
        {
            var p = new MovementPreview();
            var angles = Angles(30, 40, 50, 45, 55, 40, 50, 45, 50, 45);

            bool ok = p.Validate(angles, HandSide.Right, out float maxError);

            Assert.That(ok, Is.True, $"max round-trip error {maxError:F2}° must be ≤ 0.5°");
            Assert.That(maxError, Is.LessThanOrEqualTo(0.5f));
        }

        [Test]
        public void ApplyAngles_LeftSide_MirrorsXAgainstRight()
        {
            var p = new MovementPreview();
            var angles = Angles(20, 30, 40, 35, 45, 30, 40, 35, 40, 35);

            var right = p.ApplyAngles(angles, HandSide.Right);
            var left  = p.ApplyAngles(angles, HandSide.Left);

            Assert.That(right.Length, Is.EqualTo(21));
            for (int i = 0; i < 21; i++)
            {
                Assert.That(left[i].x, Is.EqualTo(-right[i].x).Within(1e-4f), $"x mirror at {i}");
                Assert.That(left[i].y, Is.EqualTo( right[i].y).Within(1e-4f), $"y at {i}");
                Assert.That(left[i].z, Is.EqualTo( right[i].z).Within(1e-4f), $"z at {i}");
            }
        }

        // ── Orbit ─────────────────────────────────────────────────────────────

        [Test]
        public void Orbit_AdjustsYawAndPitch()
        {
            var p = new MovementPreview();
            float yaw0 = p.OrbitYaw, pitch0 = p.OrbitPitch;

            p.Orbit(10f, -20f);

            Assert.That(p.OrbitYaw,   Is.EqualTo(yaw0 + 5f).Within(1e-4f));
            Assert.That(p.OrbitPitch, Is.EqualTo(pitch0 + 10f).Within(1e-4f));
        }

        [Test]
        public void Orbit_ClampsPitchToRange()
        {
            var p = new MovementPreview();
            p.Orbit(0f, 100000f);   // pitch -= huge
            Assert.That(p.OrbitPitch, Is.EqualTo(-89f).Within(1e-3f));

            p.Orbit(0f, -100000f);  // pitch += huge
            Assert.That(p.OrbitPitch, Is.EqualTo(89f).Within(1e-3f));
        }

        // ── Zoom ──────────────────────────────────────────────────────────────

        [Test]
        public void Zoom_ClampsDistanceToRange()
        {
            var p = new MovementPreview();
            p.Zoom(10f);
            Assert.That(p.OrbitDist, Is.EqualTo(2.0f).Within(1e-4f)); // 1.5 + 10*0.05

            p.Zoom(10000f);
            Assert.That(p.OrbitDist, Is.EqualTo(8f).Within(1e-3f));

            p.Zoom(-100000f);
            Assert.That(p.OrbitDist, Is.EqualTo(0.3f).Within(1e-3f));
        }

        // ── Pan ───────────────────────────────────────────────────────────────

        [Test]
        public void Pan_ZeroDelta_IsNoOp()
        {
            var p = new MovementPreview();
            var before = p.OrbitCenter;
            p.Pan(0f, 0f);
            Assert.That(Vector3.Distance(p.OrbitCenter, before), Is.LessThan(1e-6f));
        }

        [Test]
        public void Pan_MovesOrbitCenter()
        {
            var p = new MovementPreview();
            var before = p.OrbitCenter;
            p.Pan(100f, 50f);
            Assert.That(Vector3.Distance(p.OrbitCenter, before), Is.GreaterThan(0f),
                "Pan must move the orbit center.");
        }
    }
}
