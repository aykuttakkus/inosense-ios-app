using UnityEngine;

[DefaultExecutionOrder(-10)]
public class TrackingController : MonoBehaviour
{
    public static TrackingController Instance { get; private set; }
    public TrackingFrame LastFrame { get; private set; } = TrackingFrame.Stale;
    // Unity'nin WebGL buffer'ından işlediği son benzersiz raw frame revision'ı.
    // Diagnostics bunu Landmark FPS ölçmek için okur.
    public int FrameRevision => _lastRevision;

    private static readonly float[] _buf = new float[BufferLayout.Size];

    // Pre-allocated arrays. HandData stores references to these.
    // Consumers: salt-okunur, yalnız o frame için geçerli. Referansı saklamayın.
    private readonly Vector3[] _leftNorm   = new Vector3[HandLandmarkId.Count];
    private readonly Vector3[] _leftWorld  = new Vector3[HandLandmarkId.Count];
    private readonly Vector3[] _rightNorm  = new Vector3[HandLandmarkId.Count];
    private readonly Vector3[] _rightWorld = new Vector3[HandLandmarkId.Count];

    private int _lastRevision = 0;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError("[TrackingController] Singleton ihlali: ikinci instance devre dışı bırakıldı.");
            enabled = false;
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update() => PollBuffer();

    private void PollBuffer()
    {
        int result;

#if UNITY_WEBGL && !UNITY_EDITOR
        result = WebGLTrackingBridge.ReadBuffer(_buf, _lastRevision);
#else
        if (_isStaleInjected)
            result = -1;
        else if (_injectedRevision == _lastRevision)
            result = _injectedRevision;
        else
        {
            _injectedBuf.CopyTo(_buf, 0);
            result = _injectedRevision;
        }
#endif

        if (result == -1)
        {
            if (LastFrame.IsValid)
                LastFrame = TrackingFrame.Stale;
            return;
        }

        if (result == _lastRevision) return;

        _lastRevision = result;
        LastFrame     = ParseBuffer(_buf);
    }

    private TrackingFrame ParseBuffer(float[] b)
    {
        bool leftTracked  = b[BufferLayout.LeftHandTracked]  > 0.5f;
        bool rightTracked = b[BufferLayout.RightHandTracked] > 0.5f;

        if (leftTracked)
            ParseHandLandmarks(b, BufferLayout.LeftNormLm, BufferLayout.LeftWorldLm, _leftNorm, _leftWorld);
        if (rightTracked)
            ParseHandLandmarks(b, BufferLayout.RightNormLm, BufferLayout.RightWorldLm, _rightNorm, _rightWorld);

        HandData left  = leftTracked  ? new HandData(true, _leftNorm,  _leftWorld)  : HandData.Absent;
        HandData right = rightTracked ? new HandData(true, _rightNorm, _rightWorld) : HandData.Absent;

        return new TrackingFrame(true, left, right);
    }

    private static void ParseHandLandmarks(float[] b, int normBase, int worldBase, Vector3[] normOut, Vector3[] worldOut)
    {
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            int n = normBase  + i * 3;
            int w = worldBase + i * 3;
            normOut[i]  = new Vector3(b[n],     b[n + 1], b[n + 2]);
            worldOut[i] = new Vector3(b[w],     b[w + 1], b[w + 2]);
        }
    }

#if !UNITY_WEBGL || UNITY_EDITOR
    private float[] _injectedBuf      = null;
    private int     _injectedRevision = -1;
    private bool    _isStaleInjected  = true;

    public void InjectFrame(float[] buf, int revision)
    {
        if (buf == null || buf.Length < BufferLayout.Size) return;
        _injectedBuf      = (float[])buf.Clone();
        _injectedRevision = revision;
        _isStaleInjected  = false;
    }

    public void InjectStale() => _isStaleInjected = true;
#endif
}
