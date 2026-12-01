import assert from 'node:assert/strict';
import { test } from 'node:test';
import { readFileSync, readdirSync } from 'node:fs';
import {
  handleMessage, getBuffer, isStale, getRevision,
  connect, disconnect, sendControl,
  enableBuffer, setPanel, setOnStartGameAccepted,
} from '../src/ws.js';

// ws-21..29 için sahte WebSocket; gerçek bağlantı açmaz
let mockWsInstance = null;
class MockWebSocket {
  constructor() {
    this._handlers = {};
    this.lastSent = null;
    mockWsInstance = this;
  }
  addEventListener(event, fn, opts = {}) {
    this._handlers[event] = { fn, once: !!opts.once };
  }
  send(data) { this.lastSent = data; }
  close() {}
  fire(event, ...args) {
    const h = this._handlers[event];
    if (!h) return;
    if (h.once) delete this._handlers[event];
    h.fn(...args);
  }
}

// Buffer düzeni sabitleri (BufferLayout.cs ve ws.js ile aynı — hand-only 254)
const L_TRACKED = 0,   L_NORM = 1,   L_WORLD = 64;
const R_TRACKED = 127, R_NORM = 128, R_WORLD = 191;

// 21 {x,y,z} landmark objesi üretir (hand normalized/world formatı)
function makeLandmarkArray(count = 21, x = 0.1, y = 0.2, z = 0.3) {
  return Array.from({ length: count }, () => ({ x, y, z }));
}

// Hand-only mediapipe mesajı şablonu (protocolVersion: 2)
function mediapipeMsg(streamId, {
  leftHandDetected  = false,
  leftNorm          = makeLandmarkArray(21, 0.1, 0.2, 0.3),
  leftWorld         = makeLandmarkArray(21, 0.01, 0.02, 0.03),
  rightHandDetected = false,
  rightNorm         = makeLandmarkArray(21, 0.1, 0.2, 0.3),
  rightWorld        = makeLandmarkArray(21, 0.01, 0.02, 0.03),
} = {}) {
  return {
    type: 'mediapipe',
    protocolVersion: 2,
    streamId,
    leftHand:  { detected: leftHandDetected,  normalized: leftNorm,  world: leftWorld  },
    rightHand: { detected: rightHandDetected, normalized: rightNorm, world: rightWorld },
  };
}

// ws-01
test('ws-01: stream_start tamponu ve son frame zamanını sıfırlar', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  const buf = getBuffer();
  assert.equal(buf[L_TRACKED], 0);
  assert.equal(buf[R_TRACKED], 0);
  assert.equal(isStale(Date.now()), true);
});

// ws-02
test('ws-02: mediapipe sol el — detected bayrağı ve norm[0] indeks değerleri doğru', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.05, 0.06, 0.07),
  }));
  const buf = getBuffer();
  assert.equal(buf[L_TRACKED], 1.0, 'sol el tracked=1');
  assert.equal(buf[R_TRACKED], 0.0, 'sağ el tracked=0');
  assert.ok(Math.abs(buf[L_NORM + 0] - 0.1) < 1e-5, 'norm[0].x');
  assert.ok(Math.abs(buf[L_NORM + 1] - 0.2) < 1e-5, 'norm[0].y');
  assert.ok(Math.abs(buf[L_NORM + 2] - 0.3) < 1e-5, 'norm[0].z');
});

// ws-03
test('ws-03: mediapipe iki el — sol ve sağ bağımsız biçimde yazılır', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected:  true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
    rightHandDetected: true,
    rightNorm:  makeLandmarkArray(21, 0.4, 0.5, 0.6),
    rightWorld: makeLandmarkArray(21, 0.04, 0.05, 0.06),
  }));
  const buf = getBuffer();
  assert.equal(buf[L_TRACKED], 1.0, 'sol el tracked=1');
  assert.equal(buf[R_TRACKED], 1.0, 'sağ el tracked=1');
  assert.ok(Math.abs(buf[L_NORM] - 0.1) < 1e-5, 'sol el norm[0].x');
  assert.ok(Math.abs(buf[R_NORM] - 0.4) < 1e-5, 'sağ el norm[0].x');
});

// ws-04
test('ws-04: mediapipe yanlış streamId buffer\'ı değiştirmez', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  handleMessage(mediapipeMsg('wrong-id', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.9, 0.9, 0.9),
    leftWorld: makeLandmarkArray(21, 0.9, 0.9, 0.9),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0, 'wrong-id mesajı sonrası değer değişmemeli');
  assert.ok(Math.abs(getBuffer()[L_NORM] - 0.1) < 1e-5, 'landmark değeri değişmemeli');
});

// ws-05
test('ws-05: tracking_lost 254-float tamponu sıfırlar ve isStale true döner', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  handleMessage({ type: 'tracking_lost', streamId: 's1', sequence: 0, timestamp: 0 });
  const buf = getBuffer();
  assert.equal(buf[L_TRACKED], 0, 'L_TRACKED sıfırlandı');
  assert.equal(buf[R_TRACKED], 0, 'R_TRACKED sıfırlandı');
  assert.equal(buf[L_WORLD],   0, 'L_WORLD sıfırlandı');
  assert.equal(isStale(Date.now()), true);
});

// ws-06
test('ws-06: tracking_lost sonrası gelen mediapipe isStale\'i kaldırır', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage({ type: 'tracking_lost', streamId: 's1', sequence: 0, timestamp: 0 });
  assert.equal(isStale(Date.now()), true);
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(isStale(Date.now()), false);
});

// ws-07
test('ws-07: 300ms eşiği — sonra stale, önce değil', (t) => {
  const t0 = 1_000_000;
  t.mock.method(Date, 'now', () => t0);
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(isStale(t0),       false, 't0\'da stale olmamalı');
  assert.equal(isStale(t0 + 300), false, 't0+300ms\'de stale olmamalı');
  assert.equal(isStale(t0 + 301), true,  't0+301ms\'de stale olmalı');
});

// ws-08
test('ws-08: getBuffer her çağrıda aynı Float32Array referansını döner; uzunluk 254', () => {
  const b1 = getBuffer();
  const b2 = getBuffer();
  assert.equal(b1, b2, 'aynı referans olmalı');
  assert.equal(b1.length, 254);
  assert.ok(b1 instanceof Float32Array);
});

// ws-09
test('ws-09: NaN içeren normalized dizi buffer\'ı ve son frame zamanını değiştirmez', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  const badNorm = makeLandmarkArray(21, 0.1, 0.2, 0.3);
  badNorm[0] = { x: NaN, y: 0.2, z: 0.3 };
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  badNorm,
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0, 'NaN içeren frame buffer\'ı değiştirmemeli');
});

// ws-10
test('ws-10: 20 noktalı normalized dizi buffer\'ı değiştirmez', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(20),
    leftWorld: makeLandmarkArray(21),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0, '20 noktalı frame buffer\'ı değiştirmemeli');
});

// ws-12
test('ws-12: null veya dizi mesajı buffer\'ı değiştirmez ve hata fırlatmaz', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  assert.doesNotThrow(() => handleMessage(null));
  assert.doesNotThrow(() => handleMessage([{ type: 'stream_start', streamId: 's2' }]));
  assert.equal(getBuffer()[L_TRACKED], 1.0, 'null/dizi sonrası buffer değişmemeli');
});

// ws-13: hand.detected alanı boolean değil (undefined) → buffer değişmez
test('ws-13: hand.detected alanı undefined → buffer değişmez', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  handleMessage({
    type: 'mediapipe', protocolVersion: 2, streamId: 's1',
    leftHand:  { normalized: makeLandmarkArray(21, 0.9, 0.9, 0.9), world: makeLandmarkArray(21) },
    rightHand: { detected: false, normalized: [], world: [] },
  });
  assert.equal(getBuffer()[L_TRACKED], 1.0, 'detected undefined → buffer değişmemeli');
});

// ws-14: protocolVersion !== 2 → reddedilir (eski sürüm fail-closed)
test('ws-14: eski protocolVersion (1) payload reddedilir; buffer ve revision değişmez', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  const before = getRevision();
  const oldMsg = mediapipeMsg('s1', { leftHandDetected: false });
  oldMsg.protocolVersion = 1;
  handleMessage(oldMsg);
  assert.equal(getBuffer()[L_TRACKED], 1.0, 'eski sürüm buffer\'ı değiştirmemeli');
  assert.equal(getRevision(), before,        'eski sürüm revision artırmamalı');
});

// ws-15: Hand world dizisi 20 elemanlı → buffer değişmez
test('ws-15: Hand world dizisi 20 elemanlı → buffer değişmez', () => {
  handleMessage({ type: 'stream_start', streamId: 's1' });
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0);
  handleMessage(mediapipeMsg('s1', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.9, 0.9, 0.9),
    leftWorld: makeLandmarkArray(20, 0.09, 0.09, 0.09),
  }));
  assert.equal(getBuffer()[L_TRACKED], 1.0, 'World dizisi 20 elemanlı → buffer değişmemeli');
});

// ws-17
test('ws-17: getRevision() — stream_start revision değiştirmez', () => {
  const before = getRevision();
  handleMessage({ type: 'stream_start', streamId: 's-rev-17' });
  assert.equal(getRevision(), before, 'stream_start revision artırmamalı');
});

// ws-18
test('ws-18: getRevision() — geçerli mediapipe revision\'ı 1 artırır', () => {
  handleMessage({ type: 'stream_start', streamId: 's-rev-18' });
  const before = getRevision();
  handleMessage(mediapipeMsg('s-rev-18', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  assert.equal(getRevision(), before + 1);
});

// ws-19
test('ws-19: getRevision() — geçersiz mediapipe (20 landmark) revision değiştirmez', () => {
  handleMessage({ type: 'stream_start', streamId: 's-rev-19' });
  handleMessage(mediapipeMsg('s-rev-19', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
  }));
  const before = getRevision();
  handleMessage(mediapipeMsg('s-rev-19', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(20),
    leftWorld: makeLandmarkArray(21),
  }));
  assert.equal(getRevision(), before, 'geçersiz mediapipe revision artırmamalı');
});

// ws-20
test('ws-20: getRevision() — tracking_lost revision\'ı 1 artırır', () => {
  handleMessage({ type: 'stream_start', streamId: 's-rev-20' });
  const before = getRevision();
  handleMessage({ type: 'tracking_lost', streamId: 's-rev-20' });
  assert.equal(getRevision(), before + 1);
});

// ws-21
test('ws-21: connect() — open öncesi error → onError çağrılır; close → onClose(false)', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  try {
    let openCalled = false, errorCalled = false, closedWith;
    connect('ws://test-21', {
      onOpen:  ()          => { openCalled  = true; },
      onError: ()          => { errorCalled = true; },
      onClose: (wasOpened) => { closedWith  = wasOpened; },
    });
    const mock = mockWsInstance;
    mock.fire('error');
    assert.equal(errorCalled, true,  'onError çağrılmalı');
    assert.equal(openCalled,  false, 'onOpen çağrılmamalı');
    mock.fire('close');
    assert.equal(closedWith, false, 'onClose(false) çağrılmalı');
  } finally {
    globalThis.WebSocket = origWS;
  }
});

// ws-22
test('ws-22: connect() — open gelmeden close → onClose(false); onError çağrılmaz', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  try {
    let errorCalled = false, closedWith;
    connect('ws://test-22', {
      onError: ()          => { errorCalled = true; },
      onClose: (wasOpened) => { closedWith  = wasOpened; },
    });
    mockWsInstance.fire('close');
    assert.equal(closedWith,  false, 'onClose(false) çağrılmalı');
    assert.equal(errorCalled, false, 'onError çağrılmamalı');
  } finally {
    globalThis.WebSocket = origWS;
  }
});

// ws-23
test('ws-23: connect() — open + hello_ack → onOpen; close → onClose(true)', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  try {
    const sessionId = '550e8400-e29b-41d4-a716-446655440000';
    let openCalled = false, closedWith;
    connect('ws://test-23', {
      sessionId,
      connectionToken: 'ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',
      onOpen:  ()          => { openCalled = true; },
      onClose: (wasOpened) => { closedWith = wasOpened; },
    });
    const mock = mockWsInstance;
    mock.fire('open');
    assert.equal(openCalled, false, 'hello_ack öncesi onOpen çağrılmamalı');
    const hello = JSON.parse(mock.lastSent);
    assert.equal(hello.type, 'hello');
    assert.equal(hello.sessionId, sessionId);
    mock.fire('message', { data: JSON.stringify({ type: 'hello_ack', protocolVersion: 2, sessionId }) });
    assert.equal(openCalled, true, 'hello_ack sonrası onOpen çağrılmalı');
    mock.fire('close');
    assert.equal(closedWith, true, 'onClose(true) çağrılmalı');
  } finally {
    globalThis.WebSocket = origWS;
  }
});

// ws-24
test('ws-24: connect() — hello_ack öncesi yanlış tip → onError; onClose(false)', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  try {
    const sessionId = '550e8400-e29b-41d4-a716-446655440001';
    let errorCalled = false, closedWith;
    connect('ws://test-24', {
      sessionId,
      connectionToken: 'ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',
      onError: () => { errorCalled = true; },
      onClose: (w) => { closedWith = w; },
    });
    const mock = mockWsInstance;
    mock.fire('open');
    mock.fire('message', { data: JSON.stringify({ type: 'stream_start', streamId: 'x' }) });
    assert.equal(errorCalled, true, 'onError çağrılmalı');
    mock.fire('close');
    assert.equal(closedWith, false, 'onClose(false) çağrılmalı');
  } finally {
    globalThis.WebSocket = origWS;
  }
});

// ws-25
test('ws-25: connect() — hello_ack yanlış sessionId → onError', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  try {
    const sessionId = '550e8400-e29b-41d4-a716-446655440002';
    let errorCalled = false;
    connect('ws://test-25', {
      sessionId,
      connectionToken: 'ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',
      onError: () => { errorCalled = true; },
      onClose: () => {},
    });
    const mock = mockWsInstance;
    mock.fire('open');
    mock.fire('message', { data: JSON.stringify({ type: 'hello_ack', protocolVersion: 2, sessionId: 'YANLIS-ID' }) });
    assert.equal(errorCalled, true, 'yanlış sessionId → onError çağrılmalı');
  } finally {
    globalThis.WebSocket = origWS;
  }
});

// ws-26
test('ws-26: bufferEnabled — stream_start enableBuffer öncesi geçer; mediapipe enableBuffer sonrası işlenir', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  try {
    const sessionId = '550e8400-e29b-41d4-a716-446655440003';
    connect('ws://test-26', {
      sessionId,
      connectionToken: 'ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',
      onOpen: () => {}, onClose: () => {},
    });
    const mock = mockWsInstance;
    mock.fire('open');
    mock.fire('message', { data: JSON.stringify({ type: 'hello_ack', protocolVersion: 2, sessionId }) });
    const streamId = 's-buf-26';
    mock.fire('message', { data: JSON.stringify({ type: 'stream_start', streamId }) });

    mock.fire('message', { data: JSON.stringify(mediapipeMsg(streamId, {
      leftHandDetected: true,
      leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
      leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
    })) });
    assert.equal(getBuffer()[L_TRACKED], 0, 'enableBuffer öncesi mediapipe işlenmemeli');

    enableBuffer();
    mock.fire('message', { data: JSON.stringify(mediapipeMsg(streamId, {
      leftHandDetected: true,
      leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
      leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
    })) });
    assert.equal(getBuffer()[L_TRACKED], 1, 'enableBuffer sonrası sol el detected=1 yazılmalı');
  } finally {
    globalThis.WebSocket = origWS;
  }
});

// ws-27: Hand world landmark indeks doğrulaması
test('ws-27: Hand world landmark indeksleri doğru yazılır (buf[64] = leftWorld[0].x)', () => {
  handleMessage({ type: 'stream_start', streamId: 's-world-27' });
  const worldLm = makeLandmarkArray(21, 0.55, 0.66, 0.77);
  worldLm[0] = { x: 0.12, y: 0.34, z: 0.56 };
  worldLm[1] = { x: 0.13, y: 0.35, z: 0.57 };
  handleMessage(mediapipeMsg('s-world-27', {
    leftHandDetected: true,
    leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
    leftWorld: worldLm,
  }));
  const buf = getBuffer();
  assert.ok(Math.abs(buf[L_WORLD + 0] - 0.12) < 1e-5, 'leftWorld[0].x = buf[64]');
  assert.ok(Math.abs(buf[L_WORLD + 1] - 0.34) < 1e-5, 'leftWorld[0].y = buf[65]');
  assert.ok(Math.abs(buf[L_WORLD + 2] - 0.56) < 1e-5, 'leftWorld[0].z = buf[66]');
  assert.ok(Math.abs(buf[L_WORLD + 3] - 0.13) < 1e-5, 'leftWorld[1].x = buf[67]');
  assert.equal(buf[R_WORLD], 0, 'sağ el world[0].x = 0 (el yok)');
});

// ws-28
test('ws-28: bufferEnabled=false — stream_start ve control_ack geçer; mediapipe yoksayılır', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  let panelStartCalled = 0;
  let panelAckCalled = 0;
  const mockPanel = {
    onStreamStart: ()   => { panelStartCalled++; },
    onControlAck: ()   => { panelAckCalled++; },
  };
  setPanel(mockPanel);
  try {
    const sessionId = '550e8400-e29b-41d4-a716-446655440028';
    connect('ws://test-28', {
      sessionId,
      connectionToken: 'ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',
      onOpen: () => {}, onClose: () => {},
    });
    const mock = mockWsInstance;
    mock.fire('open');
    mock.fire('message', { data: JSON.stringify({ type: 'hello_ack', protocolVersion: 2, sessionId }) });
    const streamId = 's-buf-28';
    mock.fire('message', { data: JSON.stringify({ type: 'stream_start', streamId }) });

    assert.equal(panelStartCalled, 1, 'buffer kapalıyken stream_start paneli açmalı');

    mock.fire('message', { data: JSON.stringify({
      type: 'control_ack', streamId, command: 'startGame', accepted: false, reason: 'invalidPhase',
    }) });
    assert.equal(panelAckCalled, 1, 'buffer kapalıyken reddedilen control_ack onControlAck çağırmalı');

    mock.fire('message', { data: JSON.stringify(mediapipeMsg(streamId, {
      leftHandDetected: true,
      leftNorm:  makeLandmarkArray(21, 0.1, 0.2, 0.3),
      leftWorld: makeLandmarkArray(21, 0.01, 0.02, 0.03),
    })) });
    assert.equal(getBuffer()[L_TRACKED], 0, 'buffer kapalıyken mediapipe buffer yazılmamalı');
  } finally {
    setPanel(null);
    globalThis.WebSocket = origWS;
  }
});

// ws-29
test('ws-29: setOnStartGameAccepted — startGame accepted tek çalışır; rejected ve başka komutlar çağırmaz', () => {
  const origWS = globalThis.WebSocket;
  globalThis.WebSocket = MockWebSocket;
  let panelAckCalled = 0;
  const mockPanel = {
    onStreamStart: () => {},
    onControlAck: () => { panelAckCalled++; },
  };
  setPanel(mockPanel);
  try {
    const sessionId = '550e8400-e29b-41d4-a716-446655440029';
    connect('ws://test-29', {
      sessionId,
      connectionToken: 'ct1_AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA',
      onOpen: () => {}, onClose: () => {},
    });
    const mock = mockWsInstance;
    mock.fire('open');
    mock.fire('message', { data: JSON.stringify({ type: 'hello_ack', protocolVersion: 2, sessionId }) });
    const streamId = 's-buf-29';
    mock.fire('message', { data: JSON.stringify({ type: 'stream_start', streamId }) });

    let cbCallCount = 0;
    setOnStartGameAccepted(() => { cbCallCount++; });

    mock.fire('message', { data: JSON.stringify({
      type: 'control_ack', command: 'startGame', accepted: true, reason: 'accepted',
    }) });
    assert.equal(cbCallCount,    1, 'startGame accepted → callback 1 kez çağrılmalı');
    assert.equal(panelAckCalled, 0, 'accepted startGame onControlAck\'e gitmemeli');

    mock.fire('message', { data: JSON.stringify({
      type: 'control_ack', command: 'startGame', accepted: true, reason: 'accepted',
    }) });
    assert.equal(cbCallCount, 1, 'ikinci startGame accepted callback\'i tekrar çağırmamalı (fire-once)');

    setOnStartGameAccepted(() => { cbCallCount += 10; });
    mock.fire('message', { data: JSON.stringify({
      type: 'control_ack', command: 'startGame', accepted: false, reason: 'invalidPhase',
    }) });
    assert.equal(cbCallCount,    1, 'startGame rejected callback çağırmamalı');
    assert.equal(panelAckCalled, 1, 'startGame rejected onControlAck\'e gitmeli');
  } finally {
    setPanel(null);
    globalThis.WebSocket = origWS;
  }
});

// ── vektör testleri ─────────────────────────────────────────────────────────
const _vectorDir = new URL('../../../contracts/tracking/vectors/', import.meta.url);
for (const _file of readdirSync(_vectorDir).filter(f => f.endsWith('.json'))) {
  const _v = JSON.parse(readFileSync(new URL(_file, _vectorDir), 'utf8'));
  test(`vektör: ${_v.description}`, () => {
    for (const m of (_v.setup ?? [])) handleMessage(m);
    handleMessage(_v.message);
    const buf = getBuffer();
    for (const { offset, expected, description } of (_v.assertions ?? [])) {
      assert.ok(
        Math.abs(buf[offset] - expected) < 1e-5,
        `${description} → ofset=${offset}, beklenen=${expected}, gerçek=${buf[offset]}`,
      );
    }
    if ('expectStale' in _v) {
      assert.equal(isStale(Date.now()), _v.expectStale, `expectStale=${_v.expectStale}`);
    }
  });
}
