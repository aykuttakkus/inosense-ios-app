using UnityEngine;

// NormalizedLandmarks ve WorldLandmarks TrackingController'ın sabit array'lerine pointer'dır.
// Salt okunur; yalnız o frame için geçerli. Referansı saklamayın, diziyi değiştirmeyin.
public readonly struct HandData
{
    public readonly bool      IsTracked;
    public readonly Vector3[] NormalizedLandmarks; // 21 eleman; null when !IsTracked
    public readonly Vector3[] WorldLandmarks;      // 21 eleman, metre; elin geometrik merkezine göre

    public HandData(bool isTracked, Vector3[] normalized, Vector3[] world)
    {
        IsTracked            = isTracked;
        NormalizedLandmarks  = normalized;
        WorldLandmarks       = world;
    }

    public static readonly HandData Absent = new HandData(false, null, null);
}
