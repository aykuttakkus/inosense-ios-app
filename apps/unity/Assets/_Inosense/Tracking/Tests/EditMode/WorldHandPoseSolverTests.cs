// T003 — WorldHandPoseSolver: math contract, last-safe behavior, side independence.
using NUnit.Framework;
using UnityEngine;

public class WorldHandPoseSolverTests
{
    // ── Helpers ───────────────────────────────────────────────────────────────

    // Solver with rest-forward = +z, rest palm = identity (LookRotation(+z, +y) = identity).
    private static WorldHandPoseSolver MakeSolver_RestForwardZ()
    {
        var solver    = new WorldHandPoseSolver();
        var restRots  = new Quaternion[HandLandmarkId.Count];
        var restFwds  = new Vector3[HandLandmarkId.Count];
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            restRots[i] = Quaternion.identity;
            restFwds[i] = Vector3.forward;
        }
        solver.InitializeWithValues(restRots, restFwds, Quaternion.identity, Quaternion.identity, palmBasisValid: true);
        return solver;
    }

    // Open hand: palm roughly faces -z (toward camera), fingers extend forward (+z).
    // Provides non-degenerate palm orientation for the wrist solver.
    private static Vector3[] MakeOpenHandPts()
    {
        var pts = new Vector3[HandLandmarkId.Count];
        pts[0]  = Vector3.zero;                       // Wrist (reference = zero)
        pts[1]  = new Vector3(-0.5f, 0.3f, 0.5f);    // ThumbCMC
        pts[2]  = new Vector3(-0.6f, 0.3f, 1.0f);
        pts[3]  = new Vector3(-0.65f, 0.3f, 1.5f);
        pts[4]  = new Vector3(-0.7f, 0.3f, 2.0f);    // ThumbTip
        pts[5]  = new Vector3(-0.4f, 0,    0.5f);    // IndexMCP
        pts[6]  = new Vector3(-0.4f, 0,    1.2f);
        pts[7]  = new Vector3(-0.4f, 0,    1.8f);
        pts[8]  = new Vector3(-0.4f, 0,    2.3f);    // IndexTip
        pts[9]  = new Vector3(0,     0,    0.6f);    // MiddleMCP
        pts[10] = new Vector3(0,     0,    1.4f);
        pts[11] = new Vector3(0,     0,    2.0f);
        pts[12] = new Vector3(0,     0,    2.5f);    // MiddleTip
        pts[13] = new Vector3(0.4f,  0,    0.5f);    // RingMCP
        pts[14] = new Vector3(0.4f,  0,    1.2f);
        pts[15] = new Vector3(0.4f,  0,    1.8f);
        pts[16] = new Vector3(0.4f,  0,    2.3f);    // RingTip
        pts[17] = new Vector3(0.6f,  0,    0.4f);    // PinkyMCP
        pts[18] = new Vector3(0.6f,  0,    1.0f);
        pts[19] = new Vector3(0.6f,  0,    1.5f);
        pts[20] = new Vector3(0.6f,  0,    1.9f);    // PinkyTip
        return pts;
    }

    private static bool IsFiniteQ(Quaternion q) =>
        float.IsFinite(q.x) && float.IsFinite(q.y) &&
        float.IsFinite(q.z) && float.IsFinite(q.w);

    // ── Tests ─────────────────────────────────────────────────────────────────

    [Test]
    public void OpenHand_AllOutputRotationsAreFinite()
    {
        var result = MakeSolver_RestForwardZ().Solve(MakeOpenHandPts(), Quaternion.identity);
        for (int i = 0; i < HandLandmarkId.Count; i++)
            Assert.IsTrue(IsFiniteQ(result[i]), $"Bone {i} has non-finite components: {result[i]}");
    }

    [Test]
    public void KnownSegmentDirection_RotatesRestForwardToTarget()
    {
        // Bone 5 (IndexMCP): restFwd = +y, segment points in +z direction.
        var restRots = new Quaternion[HandLandmarkId.Count];
        var restFwds = new Vector3[HandLandmarkId.Count];
        for (int i = 0; i < HandLandmarkId.Count; i++)
        {
            restRots[i] = Quaternion.identity;
            restFwds[i] = Vector3.up;   // rest forward = +y for all bones
        }
        var solver = new WorldHandPoseSolver();
        solver.InitializeWithValues(restRots, restFwds, Quaternion.identity, Quaternion.identity, true);

        var pts = MakeOpenHandPts();
        pts[5] = Vector3.zero;
        pts[6] = Vector3.forward;      // segment = +z

        var result = solver.Solve(pts, Quaternion.identity);

        // Expected: Quaternion that maps +y → +z. Verify via rotation of rest axis.
        Vector3 rotated = result[5] * Vector3.up;
        Assert.That(Vector3.Angle(rotated, Vector3.forward), Is.LessThan(2f),
            $"Expected rotated +y to point toward +z, got {rotated}");
    }

    [Test]
    public void SolveTwiceSameInput_SameOutputs()
    {
        // Two independent solver instances with identical init must give the same result
        // for the same input (determinism contract).
        var pts = MakeOpenHandPts();
        var r1  = MakeSolver_RestForwardZ().Solve(pts, Quaternion.identity);
        var r2  = MakeSolver_RestForwardZ().Solve(pts, Quaternion.identity);
        for (int i = 0; i < HandLandmarkId.Count; i++)
            Assert.That(Quaternion.Angle(r1[i], r2[i]), Is.LessThan(0.01f),
                $"Bone {i} not deterministic: {r1[i]} vs {r2[i]}");
    }

    [Test]
    public void ZeroLengthSegment_KeepsLastSafeBoneRotation()
    {
        var solver = MakeSolver_RestForwardZ();
        var pts    = MakeOpenHandPts();

        // First valid solve → bone 5 acquires a non-identity rotation.
        var first     = solver.Solve(pts, Quaternion.identity);
        Quaternion lastSafe = first[5];

        // Zero-length segment for bone 5.
        var pts2  = (Vector3[])pts.Clone();
        pts2[6]   = pts2[5];
        var second = solver.Solve(pts2, Quaternion.identity);

        Assert.That(Quaternion.Angle(second[5], lastSafe), Is.LessThan(0.001f),
            "Zero-length segment should return last-safe rotation");
    }

    [Test]
    public void NaNDisplayPoints_KeepsLastSafeBoneRotation()
    {
        var solver = MakeSolver_RestForwardZ();
        var pts    = MakeOpenHandPts();

        var first  = solver.Solve(pts, Quaternion.identity);
        Quaternion lastSafe = first[5];

        var pts2  = (Vector3[])pts.Clone();
        pts2[6]   = new Vector3(float.NaN, float.NaN, float.NaN);
        var second = solver.Solve(pts2, Quaternion.identity);

        Assert.That(Quaternion.Angle(second[5], lastSafe), Is.LessThan(0.001f),
            "NaN input should return last-safe rotation");
    }

    [Test]
    public void InfinityDisplayPoints_KeepsLastSafeBoneRotation()
    {
        var solver = MakeSolver_RestForwardZ();
        var pts    = MakeOpenHandPts();

        var first  = solver.Solve(pts, Quaternion.identity);
        Quaternion lastSafe = first[5];

        var pts2  = (Vector3[])pts.Clone();
        pts2[6]   = new Vector3(float.PositiveInfinity, 0, 0);
        var second = solver.Solve(pts2, Quaternion.identity);

        Assert.That(Quaternion.Angle(second[5], lastSafe), Is.LessThan(0.001f),
            "+Infinity input should return last-safe rotation");
    }

    [Test]
    public void SolvingLeftSide_DoesNotAffectRightSolverLastSafe()
    {
        // Left solver gets a valid solve → bone 5 non-identity.
        var leftSolver  = MakeSolver_RestForwardZ();
        var rightSolver = MakeSolver_RestForwardZ();
        var pts = MakeOpenHandPts();
        pts[5] = Vector3.zero;
        pts[6] = Vector3.up;   // segment = +y ≠ restFwd (+z) → non-identity rotation

        var leftResult = leftSolver.Solve(pts, Quaternion.identity);
        // Bone 5 must be non-identity so we can verify independence.
        Assert.That(Quaternion.Angle(leftResult[5], Quaternion.identity), Is.GreaterThan(0.1f),
            "Pre-condition: left solver bone 5 must be non-identity after valid solve");

        // Right solver: zero-length segment at bone 5, never solved before → last-safe = identity.
        var pts2  = (Vector3[])pts.Clone();
        pts2[6]   = pts2[5];
        var rightResult = rightSolver.Solve(pts2, Quaternion.identity);

        // Right bone 5 must still be identity (not polluted by left solver's state).
        Assert.That(Quaternion.Angle(rightResult[5], Quaternion.identity), Is.LessThan(0.001f),
            "Right solver's last-safe must not be affected by left solver");
    }
}
