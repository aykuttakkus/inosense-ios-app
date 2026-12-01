using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementEditorInvalidCsvTests
    {
        private MovementEditorWindow _window;
        private string _badPath;

        [SetUp]
        public void SetUp()
        {
            _window = EditorWindow.GetWindow<MovementEditorWindow>("Movement Editor");
            _badPath = Path.Combine(Path.GetTempPath(), $"inosense_bad_{System.Guid.NewGuid():N}.csv");
            File.WriteAllText(_badPath, "not,a,valid,header\n1,2,3\n");
        }

        [TearDown]
        public void TearDown()
        {
            if (_window != null) { _window.Close(); _window = null; }
            if (File.Exists(_badPath)) File.Delete(_badPath);
        }

        private static readonly FieldInfo WorkingField =
            typeof(MovementEditorWindow).GetField("_working", BindingFlags.Instance | BindingFlags.NonPublic);

        private object GetWorking() => WorkingField.GetValue(_window);
        private void   SetWorking(object w) => WorkingField.SetValue(_window, w);

        private static T F<T>(object w, string name) => (T)w.GetType().GetField(name).GetValue(w);

        [Test]
        public void InvalidCsv_DoesNotChangeOpenWorkingValues()
        {
            _window.OpenNewDefinition();

            // Give the working definition distinctive values.
            var w = GetWorking();
            w.GetType().GetField("Name").SetValue(w, "KeepName");
            w.GetType().GetField("Side").SetValue(w, HandSide.Left);
            SetWorking(w);

            // Arrays are reference types shared with the window's working state.
            var w2 = GetWorking();
            F<float[]>(w2, "TargetAngles")[0]   = 42f;
            F<float[]>(w2, "MinusTolerance")[0] = 11f;
            F<float[]>(w2, "PlusTolerance")[0]  = 13f;

            // Snapshot.
            var wBefore   = GetWorking();
            var name0     = F<string>(wBefore, "Name");
            var side0     = F<HandSide>(wBefore, "Side");
            var targets0  = (float[])F<float[]>(wBefore, "TargetAngles").Clone();
            var minus0    = (float[])F<float[]>(wBefore, "MinusTolerance").Clone();
            var plus0     = (float[])F<float[]>(wBefore, "PlusTolerance").Clone();

            // Load an unreadable CSV.
            _window.LoadCsvDirect(_badPath);

            // The CSV must have been rejected and the open definition untouched.
            var wAfter = GetWorking();
            Assert.That(F<string>(wAfter, "Name"),      Is.EqualTo(name0));
            Assert.That(F<HandSide>(wAfter, "Side"),    Is.EqualTo(side0));
            Assert.That(F<float[]>(wAfter, "TargetAngles"),   Is.EqualTo(targets0));
            Assert.That(F<float[]>(wAfter, "MinusTolerance"), Is.EqualTo(minus0));
            Assert.That(F<float[]>(wAfter, "PlusTolerance"),  Is.EqualTo(plus0));
        }

        [Test]
        public void InvalidCsv_IsNotMarkedSuccessful()
        {
            _window.OpenNewDefinition();
            _window.LoadCsvDirect(_badPath);

            var loaded = typeof(MovementEditorWindow)
                .GetField("_loadedCsv", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(_window);
            var success = (bool)loaded.GetType()
                .GetField("Success").GetValue(loaded);
            Assert.That(success, Is.False, "An unreadable CSV must not be marked successful.");
        }
    }
}
