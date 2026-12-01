using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Tests.EditMode
{
    public class HandRendererTests
    {
        static HandRenderer MakeRenderer()
        {
            var go = new GameObject("HandRenderer_Test");
            var r  = go.AddComponent<HandRenderer>();

            var landmarks = new Transform[21];
            for (int i = 0; i < 21; i++)
            {
                var child = new GameObject($"LM_{i}");
                child.transform.SetParent(go.transform, false);
                child.AddComponent<MeshRenderer>();
                landmarks[i] = child.transform;
            }

            var lines = new LineRenderer[23];
            for (int i = 0; i < 23; i++)
            {
                var child = new GameObject($"Line_{i}");
                child.transform.SetParent(go.transform, false);
                lines[i] = child.AddComponent<LineRenderer>();
            }

            SetField(r, "_landmarks", landmarks);
            SetField(r, "_lines",     lines);

            // Trigger Awake manually since we're in EditMode
            var awake = typeof(HandRenderer).GetMethod("Awake",
                BindingFlags.Instance | BindingFlags.NonPublic);
            awake?.Invoke(r, null);

            return r;
        }

        static void SetField(object target, string name, object value)
        {
            typeof(HandRenderer)
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(target, value);
        }

        static T GetField<T>(object target, string name)
        {
            var f = typeof(HandRenderer).GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic);
            return (T)f.GetValue(target);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
                if (go != null && (go.name.StartsWith("HandRenderer_Test") || go.name.StartsWith("LM_") || go.name.StartsWith("Line_")))
                    Object.DestroyImmediate(go);
        }

        // ---- topology ----

        [Test]
        public void Topology_21LandmarksAnd23Lines()
        {
            var r = MakeRenderer();
            var lm = GetField<Transform[]>(r, "_landmarks");
            var ln = GetField<LineRenderer[]>(r, "_lines");
            Assert.That(lm.Length, Is.EqualTo(21));
            Assert.That(ln.Length, Is.EqualTo(23));
        }

        // ---- smooth=false → immediate ----

        [Test]
        public void ApplyPose_SmoothFalse_SetsPositionImmediately()
        {
            var r   = MakeRenderer();
            var pos = new Vector3[21];
            pos[0]  = new Vector3(1f, 2f, 3f);
            r.ApplyPose(pos, smooth: false);

            var lm = GetField<Transform[]>(r, "_landmarks");
            Assert.That(lm[0].localPosition, Is.EqualTo(new Vector3(1f, 2f, 3f)));
        }

        // ---- smooth=true → target stored, Update converges ----

        [Test]
        public void ApplyPose_SmoothTrue_SetsSmoothing()
        {
            var r   = MakeRenderer();
            var pos = new Vector3[21];
            pos[5]  = new Vector3(0f, 5f, 0f);
            r.ApplyPose(pos, smooth: true);

            bool smoothing = GetField<bool>(r, "_smoothing");
            Assert.That(smoothing, Is.True);

            var targets = GetField<Vector3[]>(r, "_smoothTargets");
            Assert.That(targets[5], Is.EqualTo(new Vector3(0f, 5f, 0f)));
        }

        // ---- Clear → all disabled ----

        [Test]
        public void Clear_DisablesAllMarkers()
        {
            var r   = MakeRenderer();
            var pos = new Vector3[21];
            r.ApplyPose(pos, smooth: false);  // enable first

            r.Clear();

            var lm = GetField<Transform[]>(r, "_landmarks");
            for (int i = 0; i < lm.Length; i++)
            {
                var mr = lm[i].GetComponent<MeshRenderer>();
                if (mr != null)
                    Assert.That(mr.enabled, Is.False, $"Landmark {i} renderer should be disabled after Clear.");
            }

            var ln = GetField<LineRenderer[]>(r, "_lines");
            foreach (var line in ln)
                Assert.That(line.enabled, Is.False, "Line should be disabled after Clear.");
        }

        [Test]
        public void Clear_StopsSmoothing()
        {
            var r   = MakeRenderer();
            r.ApplyPose(new Vector3[21], smooth: true);
            r.Clear();
            Assert.That(GetField<bool>(r, "_smoothing"), Is.False);
        }

        // ---- null / short array guard ----

        [Test]
        public void ApplyPose_NullArray_NoException()
        {
            var r = MakeRenderer();
            Assert.DoesNotThrow(() => r.ApplyPose(null, smooth: false));
        }

        [Test]
        public void ApplyPose_ShortArray_NoException()
        {
            var r = MakeRenderer();
            Assert.DoesNotThrow(() => r.ApplyPose(new Vector3[5], smooth: false));
        }
    }
}
