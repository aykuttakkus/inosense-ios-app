using UnityEngine;

/// <summary>
/// Reads final rig bone transforms (written by WorldHandPoseDriver) and draws
/// 21 markers + 23 connections per side. No TrackingController access, no raw
/// landmark reading, no independent smoothing.
/// Runs after WorldHandPoseDriver (execution order 20).
/// </summary>
[DefaultExecutionOrder(20)]
public class RigBoneVisualizer : MonoBehaviour
{
    [Header("Visual roots — toggled by WorldHandPoseDriver for visibility")]
    [SerializeField] internal Transform leftVisualRoot;
    [SerializeField] internal Transform rightVisualRoot;

    [Header("Rig bones — 21 per side, MediaPipe order")]
    [SerializeField] internal Transform[] leftBones  = new Transform[HandLandmarkId.Count];
    [SerializeField] internal Transform[] rightBones = new Transform[HandLandmarkId.Count];

    [Header("Style — matches WorldHandVisualizer defaults")]
    [SerializeField] internal float lineWidth = 0.08f;

    // 23 connections: same topology as WorldHandVisualizer and HandVisualizer.
    private static readonly (int a, int b)[] Connections = {
        (0,1),(1,2),(2,3),(3,4),
        (0,5),(5,6),(6,7),(7,8),
        (0,9),(9,10),(10,11),(11,12),
        (0,13),(13,14),(14,15),(15,16),
        (0,17),(17,18),(18,19),(19,20),
        (5,9),(9,13),(13,17)
    };

    private Transform[]    _leftMarkers;
    private Transform[]    _rightMarkers;
    private LineRenderer[] _leftLines;
    private LineRenderer[] _rightLines;
    private Material       _lineMaterial;
    private Material       _markerMaterial;

    private void Start()
    {
        _lineMaterial   = new Material(Shader.Find("Sprites/Default"));
        Shader markerShader = Shader.Find("Universal Render Pipeline/Unlit")
                           ?? Shader.Find("Sprites/Default");
        _markerMaterial = new Material(markerShader) { color = Color.cyan };

        _leftMarkers  = CreateMarkers("L");
        _rightMarkers = CreateMarkers("R");
        _leftLines    = CreateLines("L");
        _rightLines   = CreateLines("R");
    }

    private void OnDestroy()
    {
        if (_lineMaterial   != null) Destroy(_lineMaterial);
        if (_markerMaterial != null) Destroy(_markerMaterial);
    }

    private void LateUpdate()
    {
        bool leftActive  = leftVisualRoot  != null && leftVisualRoot.gameObject.activeInHierarchy;
        bool rightActive = rightVisualRoot != null && rightVisualRoot.gameObject.activeInHierarchy;

        UpdateSide(leftBones,  _leftMarkers,  _leftLines,  leftActive);
        UpdateSide(rightBones, _rightMarkers, _rightLines, rightActive);
    }

    private void UpdateSide(
        Transform[]    bones,
        Transform[]    markers,
        LineRenderer[] lines,
        bool           visible)
    {
        if (!visible || bones == null || markers == null || lines == null)
        {
            SetSideVisible(markers, lines, false);
            return;
        }

        SetSideVisible(markers, lines, true);

        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            if (markers[i] == null) continue;
            markers[i].position = i < bones.Length && bones[i] != null
                ? bones[i].position
                : Vector3.zero;
        }

        for (int i = 0; i < Connections.Length; i++)
        {
            if (lines[i] == null) continue;
            int ai = Connections[i].a;
            int bi = Connections[i].b;
            bool aOk = ai < bones.Length && bones[ai] != null;
            bool bOk = bi < bones.Length && bones[bi] != null;
            if (!aOk || !bOk) { lines[i].enabled = false; continue; }
            lines[i].enabled = true;
            lines[i].SetPosition(0, bones[ai].position);
            lines[i].SetPosition(1, bones[bi].position);
        }
    }

    private void SetSideVisible(Transform[] markers, LineRenderer[] lines, bool visible)
    {
        if (markers != null)
            foreach (var m in markers)
                if (m != null && m.gameObject.activeSelf != visible)
                    m.gameObject.SetActive(visible);
        if (lines != null)
            foreach (var l in lines)
                if (l != null && l.enabled != visible)
                    l.enabled = visible;
    }

    private Transform[] CreateMarkers(string side)
    {
        var markers = new Transform[HandLandmarkId.Count];
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"RigMarker_{side}_{i:00}";
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * 0.10f;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = _markerMaterial;
            markers[i] = go.transform;
        }
        return markers;
    }

    private LineRenderer[] CreateLines(string side)
    {
        var lines = new LineRenderer[Connections.Length];
        for (int i = 0; i < Connections.Length; i++)
        {
            var go = new GameObject($"RigLine_{side}_{i:00}");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;  // positions set in world space (bones[i].position)
            lr.startWidth    = lineWidth;
            lr.endWidth      = lineWidth;
            lr.sharedMaterial = _lineMaterial;
            lr.startColor    = Color.cyan;
            lr.endColor      = Color.white;
            lines[i] = lr;
        }
        return lines;
    }
}
