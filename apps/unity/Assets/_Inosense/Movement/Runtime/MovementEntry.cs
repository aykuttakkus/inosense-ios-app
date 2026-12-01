using UnityEngine;

namespace Inosense.Movement
{
    public class MovementEntry : MonoBehaviour
    {
        [SerializeField] MovementDefinition _definition;

        public MovementDefinition Definition => _definition;

#if UNITY_EDITOR
        public void SetDefinitionForTest(MovementDefinition def) => _definition = def;
#endif
    }
}
