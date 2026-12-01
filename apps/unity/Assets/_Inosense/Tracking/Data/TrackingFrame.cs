using UnityEngine;

public readonly struct TrackingFrame
{
    public readonly bool     IsValid;
    public readonly HandData LeftHand;
    public readonly HandData RightHand;

    public TrackingFrame(bool isValid, HandData left, HandData right)
    {
        IsValid   = isValid;
        LeftHand  = left;
        RightHand = right;
    }

    public static readonly TrackingFrame Stale = new TrackingFrame(
        false, HandData.Absent, HandData.Absent);
}
