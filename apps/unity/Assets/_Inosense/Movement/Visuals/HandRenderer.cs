using UnityEngine;

namespace Inosense.Movement
{
    public class HandRenderer : MonoBehaviour
    {
        [SerializeField] Transform[] _landmarks = new Transform[21];
        [SerializeField] LineRenderer[] _lines = new LineRenderer[23];

        private MeshRenderer[] _markerRenderers;
        private readonly Vector3[] _smoothTargets = new Vector3[21];
        private bool _smoothing;

        private const float LerpSpeed    = 15f;
        private const float MaxMoveSpeed = 25f;
        private const float LineWidth    = 0.08f;
        private const float MaxDeltaTime = 0.05f;

        private static readonly (int a, int b)[] _connections = {
            (0,1),(1,2),(2,3),(3,4),
            (0,5),(5,6),(6,7),(7,8),
            (0,9),(9,10),(10,11),(11,12),
            (0,13),(13,14),(14,15),(15,16),
            (0,17),(17,18),(18,19),(19,20),
            (5,9),(9,13),(13,17)
        };

        private void Awake()
        {
            _markerRenderers = new MeshRenderer[_landmarks.Length];
            for (int i = 0; i < _landmarks.Length; i++)
                if (_landmarks[i] != null)
                    _markerRenderers[i] = _landmarks[i].GetComponent<MeshRenderer>();

            ConfigureLines();
        }

        public void ApplyPose(Vector3[] worldPositions, bool smooth)
        {
            if (worldPositions == null || worldPositions.Length < 21) return;

            if (smooth)
            {
                _smoothing = true;
                for (int i = 0; i < 21; i++)
                    _smoothTargets[i] = worldPositions[i];
            }
            else
            {
                _smoothing = false;
                for (int i = 0; i < 21; i++)
                {
                    if (_landmarks[i] == null) continue;
                    _landmarks[i].localPosition = worldPositions[i];
                    if (_markerRenderers[i] != null) _markerRenderers[i].enabled = true;
                }
                UpdateLines();
            }
        }

        public void Clear()
        {
            _smoothing = false;
            for (int i = 0; i < _landmarks.Length; i++)
                if (_markerRenderers[i] != null) _markerRenderers[i].enabled = false;
            for (int i = 0; i < _lines.Length; i++)
                if (_lines[i] != null) _lines[i].enabled = false;
        }

        private void Update()
        {
            if (!_smoothing) return;

            float dt   = Mathf.Min(Time.deltaTime, MaxDeltaTime);
            float step = MaxMoveSpeed * dt;
            for (int i = 0; i < 21; i++)
            {
                if (_landmarks[i] == null) continue;

                Vector3 lerped = Vector3.Lerp(
                    _landmarks[i].localPosition,
                    _smoothTargets[i],
                    dt * LerpSpeed);
                _landmarks[i].localPosition = Vector3.MoveTowards(
                    _landmarks[i].localPosition, lerped, step);
                if (_markerRenderers[i] != null) _markerRenderers[i].enabled = true;
            }
            UpdateLines();
        }

        private void UpdateLines()
        {
            for (int i = 0; i < _connections.Length; i++)
            {
                if (_lines[i] == null) continue;
                int ai = _connections[i].a;
                int bi = _connections[i].b;
                if (_landmarks[ai] == null || _landmarks[bi] == null)
                {
                    _lines[i].enabled = false;
                    continue;
                }
                _lines[i].enabled = true;
                _lines[i].positionCount = 2;
                _lines[i].SetPosition(0, _landmarks[ai].localPosition);
                _lines[i].SetPosition(1, _landmarks[bi].localPosition);
            }
        }

        private void ConfigureLines()
        {
            var shader = Shader.Find("Sprites/Default");
            Material mat = null;
            if (shader != null) mat = new Material(shader);

            for (int i = 0; i < _lines.Length; i++)
            {
                var line = _lines[i];
                if (line == null) continue;
                line.startWidth    = LineWidth;
                line.endWidth      = LineWidth;
                line.positionCount = 2;
                line.useWorldSpace = false;
                line.alignment     = LineAlignment.View;
                if (mat != null) line.sharedMaterial = mat;
                line.startColor = Color.cyan;
                line.endColor   = Color.white;
            }
        }

        private void OnDestroy()
        {
            if (_lines.Length > 0 && _lines[0] != null && _lines[0].sharedMaterial != null)
                Destroy(_lines[0].sharedMaterial);
        }
    }
}
