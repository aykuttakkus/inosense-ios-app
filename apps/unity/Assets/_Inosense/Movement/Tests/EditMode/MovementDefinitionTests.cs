using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Inosense.Movement.Tests.EditMode
{
    public class MovementDefinitionTests
    {
        // ── Persistent shape ──────────────────────────────────────────────────

        [Test]
        public void Definition_CarriesExpectedFields()
        {
            var fields = typeof(MovementDefinition)
                .GetFields(System.Reflection.BindingFlags.Instance |
                           System.Reflection.BindingFlags.Public)
                .Select(f => f.Name)
                .OrderBy(n => n)
                .ToArray();

            Assert.That(fields, Is.EquivalentTo(new[]
            {
                "distanceRules", "fingerFlexionLimitRules", "handSide", "jointAngleRules"
            }));
        }

        [Test]
        public void NoProvenanceOrSchemaTypesExist()
        {
            var asm = typeof(MovementDefinition).Assembly;
            Assert.That(asm.GetType("Inosense.Movement.SourceType"), Is.Null,
                "SourceType enum must be removed.");
            Assert.That(asm.GetType("Inosense.Movement.MovementDefinition+JointRule"), Is.Null,
                "JointRule must be removed.");
        }

        [Test]
        public void DistanceRule_IsSerializableAndCarriesOnlyEndpointsAndRange()
        {
            Assert.That(
                typeof(MovementDefinition.DistanceRule).IsDefined(typeof(SerializableAttribute), false),
                Is.True);
            var fields = typeof(MovementDefinition.DistanceRule)
                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
                .Select(f => f.Name).OrderBy(n => n).ToArray();
            Assert.That(fields, Is.EquivalentTo(new[] { "maxRatio", "minRatio", "pointA", "pointB" }));
        }

        // ── JointAngleRule ────────────────────────────────────────────────────

        [Test]
        public void JointAngleRule_IsSerializableAndCarriesIdTargetTolerance()
        {
            Assert.That(
                typeof(MovementDefinition.JointAngleRule).IsDefined(typeof(SerializableAttribute), false),
                Is.True);
            var fields = typeof(MovementDefinition.JointAngleRule)
                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
                .Select(f => f.Name).OrderBy(n => n).ToArray();
            Assert.That(fields, Is.EquivalentTo(
                new[] { "jointId", "minusTolerance", "plusTolerance", "targetAngle" }));
        }

        // ── FingerFlexionLimitRule (D9.1) ────────────────────────────────────

        [Test]
        public void FingerFlexionLimitRule_IsSerializableAndCarriesMcpPipDip()
        {
            Assert.That(
                typeof(FingerFlexionLimitRule).IsDefined(typeof(SerializableAttribute), false),
                Is.True);
            var fields = typeof(FingerFlexionLimitRule)
                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public)
                .Select(f => f.Name).OrderBy(n => n).ToArray();
            Assert.That(fields, Is.EquivalentTo(
                new[] { "dipMax", "finger", "mcpMax", "pipMax" }));
        }

        [Test]
        public void FingerFlexionFinger_HasExactlyFourValues()
        {
            var values = System.Enum.GetValues(typeof(FingerFlexionFinger));
            Assert.That(values.Length, Is.EqualTo(4), "Index, Middle, Ring, Pinky only");
        }

        [Test]
        public void FingerFlexionLimitRule_RoundTripViaJsonUtility()
        {
            var def = ScriptableObject.CreateInstance<MovementDefinition>();
            def.handSide = HandSide.Right;
            def.fingerFlexionLimitRules = new FingerFlexionLimitRule[]
            {
                new FingerFlexionLimitRule { finger = FingerFlexionFinger.Middle, mcpMax = 20f, pipMax = 25f, dipMax = 30f }
            };
            string json = JsonUtility.ToJson(def);
            var copy = ScriptableObject.CreateInstance<MovementDefinition>();
            JsonUtility.FromJsonOverwrite(json, copy);
            Assert.That(copy.fingerFlexionLimitRules, Is.Not.Null.And.Length.EqualTo(1));
            Assert.That(copy.fingerFlexionLimitRules[0].finger, Is.EqualTo(FingerFlexionFinger.Middle));
            Assert.That(copy.fingerFlexionLimitRules[0].mcpMax, Is.EqualTo(20f).Within(1e-3f));
            Assert.That(copy.fingerFlexionLimitRules[0].pipMax, Is.EqualTo(25f).Within(1e-3f));
            Assert.That(copy.fingerFlexionLimitRules[0].dipMax, Is.EqualTo(30f).Within(1e-3f));
            ScriptableObject.DestroyImmediate(def);
            ScriptableObject.DestroyImmediate(copy);
        }

        // ── D9.4: FingerFlexionLimitCalculator unit tests ─────────────────────

        [Test]
        public void FingerFlexionLimitCalculator_CollinearReturnsZero()
        {
            var lms = new UnityEngine.Vector3[21];
            for (int i = 0; i < 21; i++) lms[i] = new UnityEngine.Vector3(i * 0.02f, 0f, 0f);
            foreach (FingerFlexionFinger f in System.Enum.GetValues(typeof(FingerFlexionFinger)))
            {
                var (mcp, pip, dip) = FingerFlexionLimitCalculator.ComputeAllFlexions(f, lms);
                Assert.That(mcp.HasValue && pip.HasValue && dip.HasValue, Is.True, $"All flexions must have value for {f}");
                Assert.That(mcp.Value, Is.EqualTo(0f).Within(0.01f), $"mcp for {f}");
                Assert.That(pip.Value, Is.EqualTo(0f).Within(0.01f), $"pip for {f}");
                Assert.That(dip.Value, Is.EqualTo(0f).Within(0.01f), $"dip for {f}");
            }
        }

        [Test]
        public void FingerFlexionLimitCalculator_IsValid_NegativeMcp_ReturnsFalse()
        {
            var rule = new FingerFlexionLimitRule { finger = FingerFlexionFinger.Index, mcpMax = -1f, pipMax = 10f, dipMax = 10f };
            Assert.That(FingerFlexionLimitCalculator.IsValid(rule), Is.False);
        }

        [Test]
        public void FingerFlexionLimitCalculator_IsValid_AllZero_ReturnsFalse()
        {
            var rule = new FingerFlexionLimitRule { finger = FingerFlexionFinger.Ring, mcpMax = 0f, pipMax = 0f, dipMax = 0f };
            Assert.That(FingerFlexionLimitCalculator.IsValid(rule), Is.False,
                "All-zero is treated as missing/legacy data and must be rejected.");
        }

        [Test]
        public void ThumbIndexOpen_HasThreeFingerFlexionLimitRules()
        {
            // Verifies that thumb-index-open.asset carries three fingerFlexionLimitRules
            // with the canonical mcpMax/pipMax/dipMax fields.
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<MovementDefinition>(
                "Assets/_Inosense/Movement/Data/Definitions/thumb-index-open.asset");
            if (asset == null)
            {
                Assert.Inconclusive("thumb-index-open.asset not found; skipping migration check.");
                return;
            }
            Assert.That(asset.fingerFlexionLimitRules, Is.Not.Null.And.Length.EqualTo(3),
                "Three fingerFlexionLimitRules must be present");

            // First rule: finger=Middle(1), mcpMax=27, pipMax=28, dipMax=14
            Assert.That((int)asset.fingerFlexionLimitRules[0].finger, Is.EqualTo(1), "first finger = Middle");
            Assert.That(asset.fingerFlexionLimitRules[0].mcpMax, Is.EqualTo(27f).Within(1e-2f));
            Assert.That(asset.fingerFlexionLimitRules[0].pipMax, Is.EqualTo(28f).Within(1e-2f));
            Assert.That(asset.fingerFlexionLimitRules[0].dipMax, Is.EqualTo(14f).Within(1e-2f));

            // Second rule: finger=Ring(2), mcpMax=20, pipMax=18, dipMax=31
            Assert.That((int)asset.fingerFlexionLimitRules[1].finger, Is.EqualTo(2), "second finger = Ring");
            Assert.That(asset.fingerFlexionLimitRules[1].mcpMax, Is.EqualTo(20f).Within(1e-2f));
            Assert.That(asset.fingerFlexionLimitRules[1].pipMax, Is.EqualTo(18f).Within(1e-2f));
            Assert.That(asset.fingerFlexionLimitRules[1].dipMax, Is.EqualTo(31f).Within(1e-2f));
        }
    }
}
