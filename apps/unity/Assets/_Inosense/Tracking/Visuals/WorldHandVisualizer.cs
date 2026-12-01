using UnityEngine;

/// <summary>
/// Experimental hand skeleton renderer.
///
/// The transform itself follows the wrist in normalized screen/display space,
/// while every joint is positioned relative to that wrist from MediaPipe world
/// landmarks. This keeps the hand at the right screen address without flattening
/// its relative 3D geometry into the legacy normalized coordinate space.
/// </summary>
public class WorldHandVisualizer : MonoBehaviour
{
    [Header("Hand Side")]
    [SerializeField] private bool isLeftHand;

    [Header("World Shape")]
    [Tooltip("Converts MediaPipe world-landmark metres to the TrackingSandbox display space.")]
    [SerializeField] private float worldToDisplayScale = 25f;
    [SerializeField] private float lerpSpeed = 15f;
    [SerializeField] private float maxMoveSpeed = 25f;
    [SerializeField] private float lineWidth = 0.08f;

    private static readonly (int a, int b)[] Connections = {
        (0,1),(1,2),(2,3),(3,4),
        (0,5),(5,6),(6,7),(7,8),
        (0,9),(9,10),(10,11),(11,12),
        (0,13),(13,14),(14,15),(15,16),
        (0,17),(17,18),(18,19),(19,20),
        (5,9),(9,13),(13,17)
    };

    private readonly Vector3[] _targets = new Vector3[HandLandmarkId.Count];
    private Transform[] _markers;
    private LineRenderer[] _lines;
    private Material _lineMaterial;
    private Material _markerMaterial;

    private const float MaxDeltaTime = 0.05f;
    // Keep only the last rendered skeleton through a brief tracking gap.
    // TrackingController still marks the frame stale for movement evaluation.
    private const float VisualHoldSeconds = 0.7f;
    private float _lastValidVisualTime = float.NegativeInfinity;

    private void Start()
    {
        CreateVisuals();
    }

    private void OnDestroy()
    {
        if (_lineMaterial != null) Destroy(_lineMaterial);
        if (_markerMaterial != null) Destroy(_markerMaterial);
    }

    private void Update()
    {
        if (TrackingController.Instance == null || _markers == null) return;

        TrackingFrame frame = TrackingController.Instance.LastFrame;
        HandData hand = isLeftHand ? frame.LeftHand : frame.RightHand;
        if (!frame.IsValid || !hand.IsTracked || hand.WorldLandmarks == null || hand.NormalizedLandmarks == null)
        {
            if (Time.unscaledTime - _lastValidVisualTime > VisualHoldSeconds)
                SetVisible(false);
            return;
        }

        Vector3[] world = hand.WorldLandmarks;
        Vector3[] norm = hand.NormalizedLandmarks;
        if (world.Length < HandLandmarkId.Count || norm.Length < HandLandmarkId.Count ||
            !IsFinite(world[0]) || !IsFinite(norm[0]))
        {
            SetVisible(false);
            return;
        }

        // The world result is hand-relative; normalized wrist supplies only the
        // display address. All finger geometry comes from world-space deltas.
        Vector3 wristDisplayTarget = WorldHandDisplaySpace.ApplyLegacyTransform(norm[HandLandmarkId.Wrist]);
        Vector3 wristWorld = world[HandLandmarkId.Wrist];

        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            if (!IsFinite(world[i]))
            {
                SetVisible(false);
                return;
            }
            _targets[i] = WorldDeltaToDisplay(world[i] - wristWorld, worldToDisplayScale);
        }

        float dt = Mathf.Min(Time.deltaTime, MaxDeltaTime);
        Vector3 smoothedRoot = Vector3.Lerp(transform.localPosition, wristDisplayTarget, dt * lerpSpeed);
        transform.localPosition = Vector3.MoveTowards(transform.localPosition, smoothedRoot, maxMoveSpeed * dt);

        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            Vector3 smoothed = Vector3.Lerp(_markers[i].localPosition, _targets[i], dt * lerpSpeed);
            _markers[i].localPosition = Vector3.MoveTowards(_markers[i].localPosition, smoothed, maxMoveSpeed * dt);
        }

        _lastValidVisualTime = Time.unscaledTime;
        SetVisible(true);
        for (int i = 0; i < Connections.Length; i++)
        {
            _lines[i].SetPosition(0, _markers[Connections[i].a].localPosition);
            _lines[i].SetPosition(1, _markers[Connections[i].b].localPosition);
        }
    }

    /// <summary>MediaPipe camera-style world axes to TrackingSandbox display axes.</summary>
    public static Vector3 WorldDeltaToDisplay(Vector3 delta, float scale) =>
        WorldHandDisplaySpace.WorldDeltaToDisplay(delta, scale);

    private void CreateVisuals()
    {
        _lineMaterial = new Material(Shader.Find("Sprites/Default"));
        Shader markerShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        _markerMaterial = new Material(markerShader) { color = Color.cyan };

        _markers = new Transform[HandLandmarkId.Count];
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = $"WorldLandmark_{i:00}";
            marker.transform.SetParent(transform, false);
            marker.transform.localScale = Vector3.one * 0.10f;
            var collider = marker.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            marker.GetComponent<Renderer>().sharedMaterial = _markerMaterial;
            _markers[i] = marker.transform;
        }

        _lines = new LineRenderer[Connections.Length];
        for (int i = 0; i < Connections.Length; i++)
        {
            var line = new GameObject($"WorldLine_{i:00}");
            line.transform.SetParent(transform, false);
            var renderer = line.AddComponent<LineRenderer>();
            renderer.positionCount = 2;
            renderer.useWorldSpace = false;
            renderer.startWidth = lineWidth;
            renderer.endWidth = lineWidth;
            renderer.sharedMaterial = _lineMaterial;
            renderer.startColor = Color.cyan;
            renderer.endColor = Color.white;
            _lines[i] = renderer;
        }

        SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        if (_lines == null || _markers == null) return;
        foreach (var line in _lines) if (line != null) line.enabled = visible;
        foreach (var marker in _markers) if (marker != null && marker.gameObject.activeSelf != visible) marker.gameObject.SetActive(visible);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
}
