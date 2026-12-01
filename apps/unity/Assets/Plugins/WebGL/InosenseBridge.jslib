var InosenseBridge = {
  InosenseBridge_ReadBuffer: function(ptr, len, lastRevision) {
    var ws = window._inosenseWs;
    if (!ws) return -1;
    if (ws.isStale()) return -1;
    var rev = ws.getRevision();
    if (rev === lastRevision) return lastRevision;
    var buf = ws.getBuffer();
    if (!buf || buf.length < 254) return -1;
    var offset = ptr >> 2;
    for (var i = 0; i < len; i++) HEAPF32[offset + i] = buf[i];
    return rev;
  },
  InosenseBridge_DownloadText: function(fileNamePtr, contentPtr) {
    var fileName = UTF8ToString(fileNamePtr);
    var content = UTF8ToString(contentPtr);
    var blob = new Blob([content], { type: 'text/csv;charset=utf-8' });
    var url = URL.createObjectURL(blob);
    var anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = fileName;
    anchor.style.display = 'none';
    document.body.appendChild(anchor);
    anchor.click();
    document.body.removeChild(anchor);
    URL.revokeObjectURL(url);
  },
  InosenseBridge_PublishMovementRules: function(payloadPtr) {
    var receiver = window._inosenseMovementRules;
    if (!receiver || typeof receiver.receive !== 'function') return;
    receiver.receive(UTF8ToString(payloadPtr));
  }
};
mergeInto(LibraryManager.library, InosenseBridge);
