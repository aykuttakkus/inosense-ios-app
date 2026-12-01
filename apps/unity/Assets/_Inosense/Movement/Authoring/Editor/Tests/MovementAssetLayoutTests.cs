using NUnit.Framework;
using UnityEditor;

namespace Inosense.Movement.Editor.Tests
{
    public class MovementAssetLayoutTests
    {
        [Test]
        public void NoHandMovementSet_InProject()
        {
            var paths = AssetDatabase.FindAssets("t:HandMovementSet");
            Assert.That(paths.Length, Is.EqualTo(0),
                "HandMovementSet ScriptableObject assets must not exist in the project.");
        }

        [Test]
        public void DataGameSets_FolderDoesNotExist()
        {
            Assert.That(
                AssetDatabase.IsValidFolder("Assets/_Inosense/Movement/Data/GameSets"),
                Is.False,
                "Data/GameSets folder must have been removed.");
        }

        [Test]
        public void DefinitionAssets_LoadWithValidRules()
        {
            var defGuids = AssetDatabase.FindAssets("t:MovementDefinition");
            foreach (var guid in defGuids)
            {
                var path  = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<MovementDefinition>(path);
                Assert.That(asset, Is.Not.Null, $"Asset at {path} must load");

                bool hasRules = (asset.jointAngleRules          != null && asset.jointAngleRules.Length          > 0) ||
                                (asset.distanceRules            != null && asset.distanceRules.Length            > 0) ||
                                (asset.fingerFlexionLimitRules  != null && asset.fingerFlexionLimitRules.Length  > 0);
                Assert.That(hasRules, Is.True,
                    $"{path} must have at least one rule in one of the three permanent lists");
            }
        }
    }
}
