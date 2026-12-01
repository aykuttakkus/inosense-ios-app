using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Inosense.Movement.Editor
{
    // Owns the Movement Editor preview: neutral-hand pose generation (formerly
    // EditorHandAdapter), the PreviewRenderUtility render target, and orbit/zoom/pan
    // camera control. The window stays a coordinator and does not touch these details.
    internal sealed class MovementPreview
    {
        // ── Pose prototype ────────────────────────────────────────────────────

        // Neutral right-hand landmark positions (meters). All PIP/DIP triplets are
        // collinear → 0° flexion. Thumb extends along (0.025,0,0.015) normalized.
        private static readonly Vector3[] _neutral =
        {
            new Vector3( 0.000f, 0.000f, 0.000f), // 0  Wrist
            new Vector3( 0.300f, 0.000f, 0.100f), // 1  Thumb CMC
            new Vector3( 0.550f, 0.000f, 0.250f), // 2  Thumb MCP
            new Vector3( 0.7387f, 0.000f, 0.3632f), // 3  Thumb IP
            new Vector3( 0.8930f, 0.000f, 0.4558f), // 4  Thumb tip
            new Vector3( 0.300f, 0.000f, 0.300f), // 5  Index MCP
            new Vector3( 0.300f, 0.000f, 0.600f), // 6  Index PIP
            new Vector3( 0.300f, 0.000f, 0.820f), // 7  Index DIP
            new Vector3( 0.300f, 0.000f, 1.000f), // 8  Index tip
            new Vector3( 0.100f, 0.000f, 0.320f), // 9  Middle MCP
            new Vector3( 0.100f, 0.000f, 0.640f), // 10 Middle PIP
            new Vector3( 0.100f, 0.000f, 0.860f), // 11 Middle DIP
            new Vector3( 0.100f, 0.000f, 1.050f), // 12 Middle tip
            new Vector3(-0.100f, 0.000f, 0.300f), // 13 Ring MCP
            new Vector3(-0.100f, 0.000f, 0.600f), // 14 Ring PIP
            new Vector3(-0.100f, 0.000f, 0.800f), // 15 Ring DIP
            new Vector3(-0.100f, 0.000f, 0.980f), // 16 Ring tip
            new Vector3(-0.300f, 0.000f, 0.250f), // 17 Pinky MCP
            new Vector3(-0.300f, 0.000f, 0.500f), // 18 Pinky PIP
            new Vector3(-0.300f, 0.000f, 0.670f), // 19 Pinky DIP
            new Vector3(-0.300f, 0.000f, 0.820f), // 20 Pinky tip
        };

        // (pivot index, distal indices[]) per JointAngleId (0–9)
        private static readonly (int pivot, int[] distal)[] _joints =
        {
            (2,  new[]{3, 4}),      // 0 ThumbMCP
            (3,  new[]{4}),         // 1 ThumbIP
            (6,  new[]{7, 8}),      // 2 IndexPIP
            (7,  new[]{8}),         // 3 IndexDIP
            (10, new[]{11, 12}),    // 4 MiddlePIP
            (11, new[]{12}),        // 5 MiddleDIP
            (14, new[]{15, 16}),    // 6 RingPIP
            (15, new[]{16}),        // 7 RingDIP
            (18, new[]{19, 20}),    // 8 PinkyPIP
            (19, new[]{20}),        // 9 PinkyDIP
        };

        // Thumb axis = cross(thumb_direction, up); finger axis = Vector3.right.
        private static readonly Vector3 _thumbAxis  = new Vector3( 0.51450f, 0f,-0.85749f);
        private static readonly Vector3 _fingerAxis = Vector3.right;

        private static Vector3 AxisFor(int jointId) => jointId < 2 ? _thumbAxis : _fingerAxis;

        // Applies up to 10 flexion angles (degrees) to the neutral prototype,
        // proximal-to-distal. HandSide.Left mirrors in X.
        public Vector3[] ApplyAngles(float[] degrees10, HandSide side)
        {
            var lm = (Vector3[])_neutral.Clone();

            for (int i = 0; i < 10; i++)
            {
                float theta = (degrees10 != null && i < degrees10.Length) ? degrees10[i] : 0f;
                if (Mathf.Approximately(theta, 0f)) continue;

                var (pivot, distal) = _joints[i];
                Quaternion rot      = Quaternion.AngleAxis(theta, AxisFor(i));
                Vector3 pivotPos    = lm[pivot];

                foreach (int d in distal)
                    lm[d] = pivotPos + rot * (lm[d] - pivotPos);
            }

            if (side == HandSide.Left)
                for (int i = 0; i < 21; i++)
                    lm[i] = new Vector3(-lm[i].x, lm[i].y, lm[i].z);

            return lm;
        }

        // Round-trip validation: applies angles then recomputes via JointAngleCalculator.
        // Returns true when maxError ≤ 0.5°.
        public bool Validate(float[] degrees10, HandSide side, out float maxError)
        {
            var lm       = ApplyAngles(degrees10, side);
            var computed = JointAngleCalculator.Compute(lm);

            maxError = 0f;
            for (int i = 0; i < 10; i++)
            {
                if (computed[i] == null) { maxError = float.MaxValue; return false; }
                float target = (degrees10 != null && i < degrees10.Length) ? degrees10[i] : 0f;
                float err    = Mathf.Abs(computed[i].Value - target);
                if (err > maxError) maxError = err;
            }
            return maxError <= 0.5f;
        }

        // JointAngleId-keyed round-trip validation. Validates only the specified rules
        // at their correct joint slot — avoids the compact-array mis-mapping bug where
        // e.g. only PinkyDIP (slot 9) active would be tested as ThumbMCP (slot 0).
        public bool ValidateByRules(MovementDefinition.JointAngleRule[] rules, HandSide side, out float maxError)
        {
            maxError = 0f;
            if (rules == null || rules.Length == 0) return true;

            var degrees10 = new float[10];
            foreach (var r in rules)
            {
                int idx = (int)r.jointId;
                if (idx >= 0 && idx < 10)
                    degrees10[idx] = r.targetAngle;
            }

            var lm       = ApplyAngles(degrees10, side);
            var computed = JointAngleCalculator.Compute(lm);

            foreach (var r in rules)
            {
                int idx = (int)r.jointId;
                if (idx < 0 || idx >= 10) continue;
                if (computed[idx] == null) { maxError = float.MaxValue; return false; }
                float err = Mathf.Abs(computed[idx].Value - r.targetAngle);
                if (err > maxError) maxError = err;
            }
            return maxError <= 0.5f;
        }

        // ── Camera control (orbit / zoom / pan) ───────────────────────────────

        private float   _orbitYaw    = 30f;
        private float   _orbitPitch  = -15f;
        private float   _orbitDist   = 1.5f;
        private Vector3 _orbitCenter = new Vector3(0.15f, 0f, 0.5f);

        public float   OrbitYaw    => _orbitYaw;
        public float   OrbitPitch  => _orbitPitch;
        public float   OrbitDist   => _orbitDist;
        public Vector3 OrbitCenter => _orbitCenter;

        public void Orbit(float deltaX, float deltaY)
        {
            _orbitYaw   += deltaX * 0.5f;
            _orbitPitch -= deltaY * 0.5f;
            _orbitPitch  = Mathf.Clamp(_orbitPitch, -89f, 89f);
        }

        public void Zoom(float deltaY)
        {
            _orbitDist = Mathf.Clamp(_orbitDist + deltaY * 0.05f, 0.3f, 8f);
        }

        public void Pan(float deltaX, float deltaY)
        {
            // Slide the orbit center within the current view plane.
            var rot = Quaternion.AngleAxis(_orbitYaw, Vector3.up) *
                      Quaternion.AngleAxis(_orbitPitch, Vector3.right);
            _orbitCenter += rot * new Vector3(-deltaX * 0.002f, deltaY * 0.002f, 0f);
        }

        // ── Render target ─────────────────────────────────────────────────────

        private PreviewRenderUtility _preview;
        private GameObject           _previewInstance;
        private HandRenderer         _handRenderer;

        public PreviewRenderUtility Utility => _preview;
        public HandRenderer HandRenderer => _handRenderer;
        public bool IsReady => _preview != null;

        public void Init()
        {
            _preview = new PreviewRenderUtility();
            _preview.camera.backgroundColor = new Color(0.09f, 0.09f, 0.09f, 1f);
            _preview.camera.nearClipPlane   = 0.01f;
            _preview.camera.farClipPlane    = 10f;
            _preview.camera.fieldOfView     = 50f;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/_Inosense/Movement/Authoring/Prefabs/ReferenceHand.prefab");
            if (prefab != null)
            {
                _previewInstance = _preview.InstantiatePrefabInScene(prefab);
                if (_previewInstance != null)
                {
                    _handRenderer = _previewInstance.GetComponent<HandRenderer>();
                    // Preview scene objects don't get Awake called automatically in Editor.
                    if (_handRenderer != null)
                    {
                        var awake = typeof(HandRenderer).GetMethod("Awake",
                            BindingFlags.Instance | BindingFlags.NonPublic);
                        awake?.Invoke(_handRenderer, null);
                        _handRenderer.ApplyPose(ApplyAngles(new float[10], HandSide.Right), smooth: false);
                    }
                }
            }
        }

        public void Dispose()
        {
            _previewInstance = null; // owned by preview scene; Cleanup() destroys it
            _handRenderer    = null;
            _preview?.Cleanup();
            _preview = null;
        }

        public void SetPose(float[] angles, HandSide side)
        {
            if (_handRenderer == null) return;
            _handRenderer.ApplyPose(ApplyAngles(angles, side), smooth: false);
        }

        public Texture Render(Rect rect)
        {
            _preview.BeginPreview(rect, GUIStyle.none);
            SetupCamera();
            if (_preview.lights.Length > 0)
            {
                _preview.lights[0].transform.rotation = Quaternion.Euler(40f, 40f, 0f);
                _preview.lights[0].intensity = 1.4f;
            }
            if (_preview.lights.Length > 1) _preview.lights[1].intensity = 1.4f;
            _preview.camera.Render();
            return _preview.EndPreview();
        }

        private void SetupCamera()
        {
            var yawRot   = Quaternion.AngleAxis(_orbitYaw,   Vector3.up);
            var pitchRot = Quaternion.AngleAxis(_orbitPitch, Vector3.right);
            var rot      = yawRot * pitchRot;
            var cam      = _preview.camera;
            cam.transform.position = _orbitCenter + rot * new Vector3(0, 0, -_orbitDist);
            cam.transform.LookAt(_orbitCenter);
        }
    }
}
