import assert from 'node:assert/strict';
import { test } from 'node:test';
import { apiUrl, createSession, getSession, pollUntilReady, activateSession, deleteSession } from '../src/api.js';
import { buildPairingUrl } from '../src/qr.js';

const VALID_SESSION = {
  sessionId:       'session-id-1',
  pairingToken:    'pt1_token',
  webAccessToken:  'wa1_token',
  connectionToken: 'ct1_token',
  pairingExpiresAt: '2026-10-17T10:00:00.000Z'
};

test('web-00: API origin ayrı deploy için güvenli biçimde birleştirilir', () => {
  assert.equal(apiUrl('/v1/sessions', 'https://api.example.com/'), 'https://api.example.com/v1/sessions');
  assert.equal(apiUrl('/v1/sessions', ''), '/v1/sessions');
});

// web-01: Doğru endpoint'e body olmadan POST gönderilmesi
test('web-01: POST /v1/sessions — doğru endpoint, method POST, body yok', async () => {
  let capturedRequest;
  globalThis.fetch = async (url, options) => {
    capturedRequest = { url, options };
    return { ok: true, json: async () => ({ ...VALID_SESSION }) };
  };

  await createSession();

  assert.equal(capturedRequest.url, '/v1/sessions');
  assert.equal(capturedRequest.options.method, 'POST');
  assert.equal(capturedRequest.options.body, undefined);
});

// web-02: Geçerli backend yanıtı okunuyor
test('web-02: Geçerli backend yanıtı tüm 5 alanıyla okunuyor', async () => {
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => ({ ...VALID_SESSION })
  });

  const session = await createSession();

  assert.equal(session.sessionId, VALID_SESSION.sessionId);
  assert.equal(session.pairingToken, VALID_SESSION.pairingToken);
  assert.equal(session.webAccessToken, VALID_SESSION.webAccessToken);
  assert.equal(session.connectionToken, VALID_SESSION.connectionToken);
  assert.equal(session.pairingExpiresAt, VALID_SESSION.pairingExpiresAt);
});

// web-03: Eksik veya tip yanlış alan hata fırlatıyor
test('web-03: Eksik alan hata fırlatıyor', async () => {
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => ({ sessionId: 'id', pairingToken: 'pt' })
  });

  await assert.rejects(createSession, /Geçersiz yanıt/);
});

// web-04: Başarısız HTTP yanıtı kontrollü hata üretiyor
test('web-04: HTTP 400 yanıtı hata fırlatıyor', async () => {
  globalThis.fetch = async () => ({ ok: false, status: 400 });

  await assert.rejects(createSession, /400/);
});

// web-05: Pairing URL doğru biçimde oluşturuluyor
test('web-05: Pairing URL doğru biçimde oluşturuluyor', () => {
  const url = buildPairingUrl('ses-1', 'pt1_abc', 'https://example.com');
  assert.equal(url, 'https://example.com/join/ses-1#pt=pt1_abc');
});

// web-06: Pairing URL yalnız sessionId ve pairingToken içeriyor
test('web-06: Pairing URL webAccessToken ve connectionToken içermiyor', () => {
  const url = buildPairingUrl('ses-1', 'pt1_abc', 'https://example.com');
  assert.ok(!url.includes('wa1_'), 'webAccessToken URL içinde olmamalı');
  assert.ok(!url.includes('ct1_'), 'connectionToken URL içinde olmamalı');
  assert.match(url, /\/join\/ses-1#pt=pt1_abc$/);
});

// web-07: getSession doğru URL ve Authorization başlığıyla GET gönderir
test('web-07: getSession — doğru URL ve Authorization başlığıyla GET gönderir', async () => {
  let capturedRequest;
  globalThis.fetch = async (url, options) => {
    capturedRequest = { url, options };
    return { ok: true, json: async () => ({ status: 'waiting' }) };
  };

  await getSession('ses-abc', 'wa1_token');

  assert.equal(capturedRequest.url, '/v1/sessions/ses-abc');
  assert.equal(capturedRequest.options.headers.Authorization, 'Bearer wa1_token');
});

// web-08: getSession non-2xx yanıtta hata fırlatır
test('web-08: getSession — HTTP 404 yanıtı hata fırlatır', async () => {
  globalThis.fetch = async () => ({ ok: false, status: 404 });

  await assert.rejects(() => getSession('ses-abc', 'wa1_token'), /404/);
});

// web-09: pollUntilReady ready ve active durumlarını kabul eder
test('web-09: pollUntilReady — ready ve active durumunda endpoint döner', async () => {
  const endpoint = { host: '192.168.1.10', port: 8080, scheme: 'ws', protocolVersion: 2 };

  // ready durumu
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => ({ status: 'ready', endpoint }),
  });
  const ep1 = await pollUntilReady('s1', 'wa1_x', { maxAttempts: 2, intervalMs: 0 });
  assert.deepEqual(ep1, endpoint);

  // active durumu
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => ({ status: 'active', endpoint }),
  });
  const ep2 = await pollUntilReady('s1', 'wa1_x', { maxAttempts: 2, intervalMs: 0 });
  assert.deepEqual(ep2, endpoint);
});

// web-10: pollUntilReady signal abort gelince aborted hatası fırlatır
test('web-10: pollUntilReady — signal abort gelince aborted hatası fırlatır', async () => {
  const ctrl = new AbortController();
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => ({ status: 'waiting' }),
  });

  // İlk yanıt bekleme sırasında değil, döngü başında kontrol edilir; hemen abort edelim.
  ctrl.abort();
  await assert.rejects(
    () => pollUntilReady('s1', 'wa1_x', { signal: ctrl.signal, maxAttempts: 5, intervalMs: 0 }),
    /aborted/
  );
});

// web-11: pollUntilReady max deneme sonunda timeout hatası fırlatır
test('web-11: pollUntilReady — maxAttempts sonunda timeout hatası fırlatır', async () => {
  globalThis.fetch = async () => ({
    ok: true,
    json: async () => ({ status: 'waiting' }),
  });

  await assert.rejects(
    () => pollUntilReady('s1', 'wa1_x', { maxAttempts: 2, intervalMs: 0 }),
    /timeout/
  );
});


// web-12: activateSession 200 → resolve
test('web-12: activateSession — 200 yanıtı resolve eder', async () => {
  globalThis.fetch = async (url, opts) => {
    assert.ok(url.includes('/activate'), 'activate endpointine istek gitmeli');
    assert.equal(opts.method, 'POST');
    assert.ok(opts.headers.Authorization.startsWith('Bearer '), 'Bearer token gitmeli');
    return {
      ok: true,
      json: async () => ({ status: 'active', activeStartedAt: 'T', activeExpiresAt: 'T' }),
    };
  };
  const result = await activateSession('session-1', 'wa1_token');
  assert.equal(result.status, 'active');
});

// web-13: activateSession 409 → throw
test('web-13: activateSession — non-200 hata fırlatır', async () => {
  globalThis.fetch = async () => ({ ok: false, status: 409 });
  await assert.rejects(() => activateSession('session-1', 'wa1_token'), /409/);
});

// web-14: deleteSession doğru URL ve Authorization başlığıyla DELETE gönderir
test('web-14: deleteSession — doğru URL ve Authorization başlığıyla DELETE gönderir', async () => {
  let capturedRequest;
  globalThis.fetch = async (url, options) => {
    capturedRequest = { url, options };
    return { ok: true };
  };

  await deleteSession('ses-del', 'wa1_token');

  assert.equal(capturedRequest.url, '/v1/sessions/ses-del');
  assert.equal(capturedRequest.options.method, 'DELETE');
  assert.equal(capturedRequest.options.headers.Authorization, 'Bearer wa1_token');
});

// web-15: deleteSession ağ hatası yutulur, çağırana hata yayılmaz
test('web-15: deleteSession — ağ hatası yutulur, çağırana yayılmaz', async () => {
  globalThis.fetch = async () => { throw new Error('network failure'); };

  await assert.doesNotReject(() => deleteSession('ses-del', 'wa1_token'));
});
