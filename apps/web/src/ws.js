import { PROTOCOL_VERSION, BUFFER_FLOAT_COUNT } from './tracking-protocol.generated.js';

const BUFFER_SIZE = BUFFER_FLOAT_COUNT;
const buf = new Float32Array(BUFFER_SIZE);
let currentStreamId = null;
let lastFrameMs = 0;
let ws = null;
let _frameRevision = 0;
let bufferEnabled = false; // activate tamamlanmadan landmark buffer'a yazılmaz
let rawTrackingMessages = 0;
let acceptedTrackingMessages = 0;
let rejectedTrackingMessages = 0;
let trackingLostMessages = 0;
let lastRawTrackingMs = 0;

let _panel = null; // tracking-panel callbacks; main.js tarafından setPanel() ile bağlanır
let _onStartGameAccepted = null; // fire-once; main.js tarafından setOnStartGameAccepted ile bağlanır

export function setPanel(panel) { _panel = panel; }
export function setOnStartGameAccepted(cb) { _onStartGameAccepted = cb; }

export function connect(wsUrl, { onOpen, onError, onClose, sessionId, connectionToken } = {}) {
  ws?.close();
  ws = new WebSocket(wsUrl);
  bufferEnabled = false;
  rawTrackingMessages = 0;
  acceptedTrackingMessages = 0;
  rejectedTrackingMessages = 0;
  trackingLostMessages = 0;
  lastRawTrackingMs = 0;

  let tcpOpened = false;
  let helloAckDone = false;
  let handshakeFailed = false;
  let helloTimeoutId = null;

  function failHandshake() {
    if (handshakeFailed) return;
    handshakeFailed = true;
    clearTimeout(helloTimeoutId);
    ws?.close();
    onError?.();
  }

  ws.addEventListener('open', () => {
    tcpOpened = true;
    ws.send(JSON.stringify({
      type: 'hello', protocolVersion: PROTOCOL_VERSION, sessionId, token: connectionToken,
    }));
    helloTimeoutId = setTimeout(failHandshake, 5000);
  }, { once: true });

  ws.addEventListener('message', (event) => {
    let msg;
    try { msg = JSON.parse(event.data); } catch { return; }

    if (!helloAckDone) {
      if (msg.type === 'hello_ack' && msg.protocolVersion === PROTOCOL_VERSION && msg.sessionId === sessionId) {
        clearTimeout(helloTimeoutId);
        helloAckDone = true;
        onOpen?.();
      } else {
        failHandshake();
      }
      return;
    }

    // activate tamamlanmadan stream_start ve control_ack işlenir
    // mediapipe landmark mesajları işlenmez → Unity buffer kapalı kalır
    if (!bufferEnabled) {
      if (msg.type === 'stream_start'
       || msg.type === 'control_ack') {
        handleMessage(msg);
      }
      return;
    }
    if (msg.type === 'mediapipe') {
      rawTrackingMessages++;
      lastRawTrackingMs = Date.now();
    }
    handleMessage(msg);
  });

  ws.addEventListener('error', () => {
    if (!tcpOpened) onError?.();
  }, { once: true });

  ws.addEventListener('close', () => {
    clearTimeout(helloTimeoutId);
    onClose?.(helloAckDone);
  }, { once: true });
}

// loadUnity() ve canvas görünür olduktan sonra main.js bu fonksiyonu çağırır
export function enableBuffer() {
  bufferEnabled = true;
}

export function disconnect() {
  ws?.close();
  ws = null;
  bufferEnabled = false;
  _onStartGameAccepted = null;
}

export function handleMessage(msg) {
  if (msg === null || typeof msg !== 'object' || Array.isArray(msg)) return;
  if (msg.type === 'stream_start') {
    if (typeof msg.streamId !== 'string' || msg.streamId === '') return;
    currentStreamId = msg.streamId;
    buf.fill(0);
    lastFrameMs = 0;
    _panel?.onStreamStart();
  } else if (msg.type === 'mediapipe' && msg.streamId === currentStreamId) {
    // protocolVersion üretilen sabite eşit değilse → sessizce reddet; buffer değişmez
    if (msg.protocolVersion !== PROTOCOL_VERSION) {
      rejectedTrackingMessages++;
      return;
    }
    if (applyMediapipe(msg)) {
      _frameRevision++;
      acceptedTrackingMessages++;
    } else rejectedTrackingMessages++;
  } else if (msg.type === 'tracking_lost' && msg.streamId === currentStreamId) {
    trackingLostMessages++;
    buf.fill(0);
    lastFrameMs = 0;
    _frameRevision++;
  } else if (msg.type === 'control_ack') {
    if (msg.command === 'startGame' && msg.accepted === true) {
      const cb = _onStartGameAccepted;
      _onStartGameAccepted = null;
      cb?.();
    } else _panel?.onControlAck(msg);
  }
}

export function sendControl(command) {
  if (!ws) return;
  ws.send(JSON.stringify({ type: 'control', command }));
}

export function getBuffer() {
  return buf;
}

export function isStale(nowMs = Date.now()) {
  if (lastFrameMs === 0) return true;
  const stale = nowMs - lastFrameMs > 300;
  return stale;
}

export function getRevision() { return _frameRevision; }

// Yalnız sayısal tanı bilgisi; payload, token ve adres içermez.
export function getDiagnostics() {
  return {
    raw: rawTrackingMessages,
    accepted: acceptedTrackingMessages,
    rejected: rejectedTrackingMessages,
    lost: trackingLostMessages,
    rawAgeMs: lastRawTrackingMs === 0 ? -1 : Date.now() - lastRawTrackingMs,
  };
}

// Tüm mesaj geçerliyse ana tamponu tek seferde günceller; hata varsa tampon bozulmaz.
function applyMediapipe(msg) {
  const tmp = new Float32Array(BUFFER_SIZE);
  if (!parseHand(msg.leftHand,  tmp, 0))   return false;
  if (!parseHand(msg.rightHand, tmp, 127)) return false;
  buf.set(tmp);
  lastFrameMs = Date.now();
  return true;
}

// El verisini geçici tampona yazar.
// Hand V2 payload: { detected: bool, normalized: [{x,y,z}×21], world: [{x,y,z}×21] }
// Buffer layout: [tracked, norm0.x,norm0.y,norm0.z, ..., world0.x,world0.y,world0.z, ...]
// Offset 0: tracked, 1–63: 21 norm landmarks, 64–126: 21 world landmarks
function parseHand(hand, tmp, offset) {
  if (!hand || typeof hand.detected !== 'boolean') return false;
  tmp[offset] = hand.detected ? 1.0 : 0.0;
  if (!hand.detected) return true;
  if (!Array.isArray(hand.normalized) || hand.normalized.length !== 21) return false;
  if (!Array.isArray(hand.world) || hand.world.length !== 21) return false;
  for (let i = 0; i < 21; i++) {
    const n = hand.normalized[i];
    const w = hand.world[i];
    if (!n || !w) return false;
    const nx = Number(n.x), ny = Number(n.y), nz = Number(n.z);
    const wx = Number(w.x), wy = Number(w.y), wz = Number(w.z);
    if (!Number.isFinite(nx) || !Number.isFinite(ny) || !Number.isFinite(nz)) return false;
    if (!Number.isFinite(wx) || !Number.isFinite(wy) || !Number.isFinite(wz)) return false;
    tmp[offset + 1 + i * 3]     = nx;
    tmp[offset + 1 + i * 3 + 1] = ny;
    tmp[offset + 1 + i * 3 + 2] = nz;
    tmp[offset + 64 + i * 3]     = wx;
    tmp[offset + 64 + i * 3 + 1] = wy;
    tmp[offset + 64 + i * 3 + 2] = wz;
  }
  return true;
}
