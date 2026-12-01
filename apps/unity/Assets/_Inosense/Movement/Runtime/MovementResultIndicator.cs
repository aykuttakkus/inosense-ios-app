using UnityEngine;
using UnityEngine.UI;

namespace Inosense.Movement
{
    // Relays the orchestrator match result to hierarchy-authored UI: toggles the
    // ready correct/incorrect state objects and writes the matched movement name.
    // It never creates sprites, colors, materials or RectTransform values.
    public sealed class MovementResultIndicator : MonoBehaviour
    {
        [SerializeField] MovementOrchestrator _orchestrator;
        [SerializeField] GameObject _correctState;
        [SerializeField] GameObject _incorrectState;
        [SerializeField] Text _movementNameLabel;

        private void LateUpdate()
        {
            bool hasMatch = _orchestrator != null && _orchestrator.HasMatch;

            if (_correctState != null)   _correctState.SetActive(hasMatch);
            if (_incorrectState != null) _incorrectState.SetActive(!hasMatch);

            if (_movementNameLabel != null)
                _movementNameLabel.text = hasMatch && _orchestrator.MatchedDefinition != null
                    ? _orchestrator.MatchedDefinition.name
                    : "";
        }
    }
}
