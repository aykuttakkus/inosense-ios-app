using UnityEngine;

// TrackingSandbox için yalnız gözlem yapan debug HUD.
// Landmark FPS, Unity'nin bir saniyede işlediği benzersiz raw frame sayısıdır.
// Unity FPS ise aynı zaman aralığındaki render/update hızıdır.
public sealed class TrackingStatsHud : MonoBehaviour
{
    [SerializeField] private bool showHud = true;
    [SerializeField, Min(0.25f)] private float sampleWindowSeconds = 1f;

    public int LandmarkFps { get; private set; }
    public float UnityFps { get; private set; }

    private int _lastRevision;
    private int _landmarkFrames;
    private int _unityFrames;
    private float _elapsed;
    private string _label = "Landmark FPS: --\nUnity FPS: --";
    private GUIStyle _style;

    private void Update()
    {
        _unityFrames++;

        var controller = TrackingController.Instance;
        if (controller != null && controller.FrameRevision != _lastRevision)
        {
            _lastRevision = controller.FrameRevision;
            if (_lastRevision > 0) _landmarkFrames++;
        }

        _elapsed += Time.unscaledDeltaTime;
        if (_elapsed < sampleWindowSeconds) return;

        LandmarkFps = Mathf.RoundToInt(_landmarkFrames / _elapsed);
        UnityFps = _unityFrames / _elapsed;
        _label = $"Landmark FPS: {LandmarkFps}\nUnity FPS: {UnityFps:F0}";

        _elapsed = 0f;
        _landmarkFrames = 0;
        _unityFrames = 0;
    }

    private void OnGUI()
    {
        if (!showHud) return;

        _style ??= new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.UpperRight,
            fontSize = 18,
            fontStyle = FontStyle.Bold,
            normal = { textColor = Color.white },
        };

        GUI.Label(new Rect(Screen.width - 240f, 18f, 220f, 52f), _label, _style);
    }
}
