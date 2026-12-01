using System.Runtime.InteropServices;

public static class WebGLTrackingBridge
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern int InosenseBridge_ReadBuffer(float[] buf, int len, int lastRevision);
#endif

    // Returns new revision on update, same revision if unchanged, -1 if stale.
    // Only called in WebGL runtime; Editor injection is handled by TrackingController.
    public static int ReadBuffer(float[] buf, int lastRevision)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return InosenseBridge_ReadBuffer(buf, BufferLayout.Size, lastRevision);
#else
        return -1;
#endif
    }
}
