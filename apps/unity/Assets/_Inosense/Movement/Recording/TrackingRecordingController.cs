using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace Inosense.Movement.Recording
{
    // Owner of the AngleRecording UI lifecycle and CSV export via the browser download bridge.
    // Scene setup is done manually by the developer; no Find* calls are made at runtime.
    public class TrackingRecordingController : MonoBehaviour
    {
        [SerializeField] private GameObject _saveRecordingDialog;
        [SerializeField] private TMP_InputField _fileNameInput;

        private static readonly Regex _invalidChars =
            new Regex(@"[\\/:*?""<>|]", RegexOptions.Compiled);

        private readonly TrackingRecordingSession _session = new TrackingRecordingSession();
        private string _pendingCsv;

        // ── Button OnClick targets ────────────────────────────────────────────

        public void StartRecording()
        {
            _session.Start();
        }

        public void OpenSaveDialog()
        {
            string csv = _session.StopAndBuildCsv();
            if (csv == null) return;

            _pendingCsv = csv;
            if (_fileNameInput != null) _fileNameInput.text = string.Empty;
            if (_saveRecordingDialog != null) _saveRecordingDialog.SetActive(true);
        }

        public void SaveRecording()
        {
            if (_pendingCsv == null) return;

            string raw = _fileNameInput != null ? _fileNameInput.text : string.Empty;
            string clean = _invalidChars.Replace(raw.Trim(), string.Empty);
            if (string.IsNullOrEmpty(clean)) return;

            if (!clean.EndsWith(".csv", System.StringComparison.OrdinalIgnoreCase))
                clean += ".csv";

#if UNITY_WEBGL && !UNITY_EDITOR
            InosenseBridge_DownloadText(clean, _pendingCsv);
#else
            Debug.Log($"[TrackingRecording] WebGL download suppressed in Editor/non-WebGL: {clean}");
#endif
            _pendingCsv = null;
            if (_saveRecordingDialog != null) _saveRecordingDialog.SetActive(false);
        }

        public void CancelSave()
        {
            _pendingCsv = null;
            if (_saveRecordingDialog != null) _saveRecordingDialog.SetActive(false);
        }

        // ── Update ────────────────────────────────────────────────────────────

        private void Update()
        {
            if (!_session.IsRecording) return;
            var controller = TrackingController.Instance;
            if (controller == null || !controller.LastFrame.IsValid) return;

            if (controller.LastFrame.RightHand.IsTracked)
                _session.TryRecord(controller.LastFrame.RightHand, HandSide.Right);
            else if (controller.LastFrame.LeftHand.IsTracked)
                _session.TryRecord(controller.LastFrame.LeftHand, HandSide.Left);
        }

        // ── WebGL bridge ──────────────────────────────────────────────────────

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void InosenseBridge_DownloadText(string fileName, string content);
#endif
    }
}
