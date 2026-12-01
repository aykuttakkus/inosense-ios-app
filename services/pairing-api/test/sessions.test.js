// Pairing API endpoint testleri.
// Her aşamayla birlikte büyür; tüm testler worker.fetch() üzerinden çalışır.

import { test, describe } from 'node:test';
import assert from 'node:assert/strict';
import { DatabaseSync } from 'node:sqlite';
import { readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

import worker from '../src/worker.js';
import { generateToken, hmacSha256, connectionVerifier } from '../src/crypto.js';
import { createEnv, createEnvNoSecret, createEnvNoDb, loadMigrations } from './harness.js';

const dir = dirname(fileURLToPath(import.meta.url));
const migrationSql = readFileSync(join(dir, '../migrations/0001_sessions.sql'), 'utf8');

// ─── Aşama 0: Migration ve Crypto ────────────────────────────────────────────

describe('Aşama 0: Migration ve Crypto', () => {

  test('Migration in-memory SQLite\'a hatasız uygulanır; sessions tablosu oluşur', () => {
    const db = new DatabaseSync(':memory:');
    // Hata fırlatmamalı
    assert.doesNotThrow(() => db.exec(migrationSql));

    const row = db.prepare("SELECT name FROM sqlite_master WHERE type='table' AND name='sessions'").get();
    assert.ok(row, 'sessions tablosu oluşmalıydı');
    assert.equal(row.name, 'sessions');
  });

  test('sessions tablosunun gerekli tüm kolonları mevcut', () => {
    const db = new DatabaseSync(':memory:');
    db.exec(migrationSql);

    const columns = db.prepare('PRAGMA table_info(sessions)').all().map(c => c.name);
    const required = [
      'session_id', 'status', 'pairing_token_hmac', 'web_token_hmac',
      'phone_token_hmac', 'connection_verifier', 'pairing_expires_at',
      'active_started_at', 'active_expires_at', 'endpoint_host',
      'endpoint_port', 'endpoint_scheme', 'endpoint_protocol_version', 'created_at',
    ];
    for (const col of required) {
      assert.ok(columns.includes(col), `Eksik kolon: ${col}`);
    }
  });

  test('generateToken doğru prefix ve format üretir', async () => {
    for (const prefix of ['pt1_', 'wa1_', 'pa1_', 'ct1_']) {
      const token = await generateToken(prefix);
      const re = new RegExp(`^${prefix}[A-Za-z0-9_-]{43}$`);
      assert.match(token, re, `${prefix} format hatası`);
    }
  });

  test('hmacSha256 tutarlı: aynı girdi → aynı sonuç; farklı mesaj → farklı sonuç', async () => {
    const secret = 'test-secret-that-is-at-least-32-bytes-long!!';
    const token  = 'pt1_example';

    const h1 = await hmacSha256(secret, token);
    const h2 = await hmacSha256(secret, token);
    assert.equal(h1, h2, 'Aynı girdide aynı sonuç bekleniyor');

    const h3 = await hmacSha256(secret, 'pt1_different');
    assert.notEqual(h1, h3, 'Farklı mesajda farklı sonuç bekleniyor');
  });

  test('connectionVerifier SHA-256("inosense:ws:v1:<token>") ile eşleşir', async () => {
    const token = 'ct1_testtoken';
    const result = await connectionVerifier(token);

    // Manuel hesaplama: SHA-256 sonucunu Base64Url'ye çevirip karşılaştır
    const data   = new TextEncoder().encode(`inosense:ws:v1:${token}`);
    const digest = await crypto.subtle.digest('SHA-256', data);
    const bytes  = new Uint8Array(digest);
    let binary = '';
    for (const b of bytes) binary += String.fromCharCode(b);
    const expected = btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=/g, '');

    assert.equal(result, expected);
  });

});

// ─── Aşama 1: POST /v1/sessions ──────────────────────────────────────────────

describe('Aşama 1: POST /v1/sessions', () => {

  test('201 döner; 5 alan eksiksiz ve token prefix\'leri doğru', async () => {
    const env = createEnv();
    const res = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);

    assert.equal(res.status, 201);
    const body = await res.json();

    assert.ok(body.sessionId,        'sessionId eksik');
    assert.ok(body.pairingToken,     'pairingToken eksik');
    assert.ok(body.webAccessToken,   'webAccessToken eksik');
    assert.ok(body.connectionToken,  'connectionToken eksik');
    assert.ok(body.pairingExpiresAt, 'pairingExpiresAt eksik');

    assert.match(body.pairingToken,    /^pt1_[A-Za-z0-9_-]{43}$/, 'pairingToken format');
    assert.match(body.webAccessToken,  /^wa1_[A-Za-z0-9_-]{43}$/, 'webAccessToken format');
    assert.match(body.connectionToken, /^ct1_[A-Za-z0-9_-]{43}$/, 'connectionToken format');
  });

  test('D1\'e status=waiting ve pairing_expires_at ~+5dk kaydı yazılır', async () => {
    const env = createEnv();
    const before = Date.now();
    const res  = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const body = await res.json();

    const row = env._db.prepare('SELECT * FROM sessions WHERE session_id = ?').get(body.sessionId);
    assert.ok(row, 'Kayıt D1\'de bulunamadı');
    assert.equal(row.status, 'waiting');

    const expiresMs = new Date(row.pairing_expires_at).getTime();
    const expectedMs = before + 5 * 60 * 1000;
    // ±2 saniye tolerans
    assert.ok(Math.abs(expiresMs - expectedMs) < 2000, 'pairing_expires_at ~+5dk olmalı');
  });

  test('D1\'de ham token yok; yalnızca HMAC değerleri saklanır', async () => {
    const env = createEnv();
    const res  = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const body = await res.json();

    const row = env._db.prepare('SELECT * FROM sessions WHERE session_id = ?').get(body.sessionId);

    // Ham tokenlar D1'de olmamalı
    assert.notEqual(row.pairing_token_hmac, body.pairingToken,    'Ham pairingToken saklanmış!');
    assert.notEqual(row.web_token_hmac,     body.webAccessToken,  'Ham webAccessToken saklanmış!');
    assert.notEqual(row.connection_verifier, body.connectionToken, 'Ham connectionToken saklanmış!');

    // HMAC ve verifier değerleri dolu
    assert.ok(row.pairing_token_hmac,  'pairing_token_hmac boş');
    assert.ok(row.web_token_hmac,      'web_token_hmac boş');
    assert.ok(row.connection_verifier, 'connection_verifier boş');
  });

  test('HMAC_SECRET eksik veya kısa ise 503 döner', async () => {
    const env = createEnvNoSecret();
    const res = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    assert.equal(res.status, 503);
  });

  test('DB bağlantısı yoksa 503 döner', async () => {
    const env = createEnvNoDb();
    const res = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    assert.equal(res.status, 503);
  });

});

// ─── Aşama 2: POST /v1/sessions/{sessionId}/join ─────────────────────────────

describe('Aşama 2: POST /v1/sessions/{sessionId}/join', () => {

  async function createSession(env) {
    const res  = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    return res.json();
  }

  function joinRequest(sessionId, body) {
    return new Request(`http://localhost/v1/sessions/${sessionId}/join`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    });
  }

  test('Doğru pairingToken ile join başarılı; phoneAccessToken ve verifier döner', async () => {
    const env     = createEnv();
    const session = await createSession(env);

    const res  = await worker.fetch(joinRequest(session.sessionId, {
      pairingToken: session.pairingToken,
      platform: 'ios',
      protocolVersion: 2,
    }), env);

    assert.equal(res.status, 200);
    const body = await res.json();
    assert.match(body.phoneAccessToken, /^pa1_[A-Za-z0-9_-]{43}$/, 'phoneAccessToken format');
    assert.ok(body.connectionTokenVerifier, 'connectionTokenVerifier eksik');
    assert.ok(body.pairingExpiresAt,        'pairingExpiresAt eksik');
  });

  test('Join sonrası status=joined ve phone_token_hmac dolu olur', async () => {
    const env     = createEnv();
    const session = await createSession(env);

    await worker.fetch(joinRequest(session.sessionId, {
      pairingToken: session.pairingToken,
      platform: 'ios',
      protocolVersion: 2,
    }), env);

    const row = env._db.prepare('SELECT status, phone_token_hmac FROM sessions WHERE session_id = ?').get(session.sessionId);
    assert.equal(row.status, 'joined');
    assert.ok(row.phone_token_hmac, 'phone_token_hmac boş');
  });

  test('Aynı pairingToken ikinci kez kullanılamaz; 409 session_already_joined döner', async () => {
    const env     = createEnv();
    const session = await createSession(env);
    const body    = { pairingToken: session.pairingToken, platform: 'ios', protocolVersion: 2 };

    await worker.fetch(joinRequest(session.sessionId, body), env);
    const res2 = await worker.fetch(joinRequest(session.sessionId, body), env);

    assert.equal(res2.status, 409);
    const err = await res2.json();
    assert.equal(err.error.code, 'session_already_joined');
  });

  test('Yanlış pairingToken 401 invalid_token döner', async () => {
    const env     = createEnv();
    const session = await createSession(env);
    const fakeToken = await generateToken('pt1_');

    const res = await worker.fetch(joinRequest(session.sessionId, {
      pairingToken: fakeToken,
      platform: 'ios',
      protocolVersion: 2,
    }), env);

    assert.equal(res.status, 401);
    const err = await res.json();
    assert.equal(err.error.code, 'invalid_token');
  });

  test('Süresi dolmuş oturum 410 session_expired döner', async () => {
    const env     = createEnv();
    const session = await createSession(env);

    // pairing_expires_at'ı geçmişe çek
    env._db.prepare("UPDATE sessions SET pairing_expires_at = '2020-01-01T00:00:00.000Z' WHERE session_id = ?").run(session.sessionId);

    const res = await worker.fetch(joinRequest(session.sessionId, {
      pairingToken: session.pairingToken,
      platform: 'ios',
      protocolVersion: 2,
    }), env);

    assert.equal(res.status, 410);
    const err = await res.json();
    assert.equal(err.error.code, 'session_expired');
  });

});

// ─── Aşama 3: PUT /v1/sessions/{sessionId}/endpoint ─────────────────────────

describe('Aşama 3: PUT /v1/sessions/{sessionId}/endpoint', () => {

  async function createJoinedSession(env) {
    const sRes    = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const session = await sRes.json();

    const jRes = await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/join`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pairingToken: session.pairingToken, platform: 'ios', protocolVersion: 2 }),
    }), env);
    const joined = await jRes.json();

    return { sessionId: session.sessionId, phoneAccessToken: joined.phoneAccessToken };
  }

  function endpointRequest(sessionId, token, body) {
    return new Request(`http://localhost/v1/sessions/${sessionId}/endpoint`, {
      method: 'PUT',
      headers: {
        'Content-Type': 'application/json',
        'Authorization': `Bearer ${token}`,
      },
      body: JSON.stringify(body),
    });
  }

  const validEndpoint = { host: '192.168.1.5', port: 9000, scheme: 'ws', protocolVersion: 2 };

  test('Geçerli phone token + özel IP + geçerli port → 204; status=ready olur', async () => {
    const env = createEnv();
    const { sessionId, phoneAccessToken } = await createJoinedSession(env);

    const res = await worker.fetch(endpointRequest(sessionId, phoneAccessToken, validEndpoint), env);
    assert.equal(res.status, 204);

    const row = env._db.prepare('SELECT status, endpoint_host, endpoint_port FROM sessions WHERE session_id = ?').get(sessionId);
    assert.equal(row.status, 'ready');
    assert.equal(row.endpoint_host, '192.168.1.5');
    assert.equal(row.endpoint_port, 9000);
  });

  test('ready durumunda tekrar çağırma idempotent; 204 döner, endpoint güncellenir', async () => {
    const env = createEnv();
    const { sessionId, phoneAccessToken } = await createJoinedSession(env);

    await worker.fetch(endpointRequest(sessionId, phoneAccessToken, validEndpoint), env);
    const res2 = await worker.fetch(endpointRequest(sessionId, phoneAccessToken,
      { ...validEndpoint, port: 9001 }), env);

    assert.equal(res2.status, 204);
    const row = env._db.prepare('SELECT endpoint_port FROM sessions WHERE session_id = ?').get(sessionId);
    assert.equal(row.endpoint_port, 9001);
  });

  test('active durumunda çağırma 409 invalid_session_state döner', async () => {
    const env = createEnv();
    const { sessionId, phoneAccessToken } = await createJoinedSession(env);

    // Endpoint kaydet → ready yap
    await worker.fetch(endpointRequest(sessionId, phoneAccessToken, validEndpoint), env);
    // Aktif et
    const sRes = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    // sessionId'yi aktif etmek için webAccessToken lazım; session'ı oluşturma sırasında attık
    // Direkt DB ile active yap
    env._db.prepare("UPDATE sessions SET status = 'active', active_started_at = ?, active_expires_at = ? WHERE session_id = ?")
      .run(new Date().toISOString(), new Date(Date.now() + 30 * 60 * 1000).toISOString(), sessionId);

    const res = await worker.fetch(endpointRequest(sessionId, phoneAccessToken, validEndpoint), env);
    assert.equal(res.status, 409);
    const err = await res.json();
    assert.equal(err.error.code, 'invalid_session_state');
  });

  test('Genel IP (8.8.8.8) 400 invalid_request döner', async () => {
    const env = createEnv();
    const { sessionId, phoneAccessToken } = await createJoinedSession(env);

    const res = await worker.fetch(endpointRequest(sessionId, phoneAccessToken,
      { ...validEndpoint, host: '8.8.8.8' }), env);
    assert.equal(res.status, 400);
  });

  test('Geçersiz port (80) veya scheme (wss) 400 döner', async () => {
    const env = createEnv();
    const { sessionId, phoneAccessToken } = await createJoinedSession(env);

    const res1 = await worker.fetch(endpointRequest(sessionId, phoneAccessToken,
      { ...validEndpoint, port: 80 }), env);
    assert.equal(res1.status, 400, 'port 80 400 döndürmeli');

    const res2 = await worker.fetch(endpointRequest(sessionId, phoneAccessToken,
      { ...validEndpoint, scheme: 'wss' }), env);
    assert.equal(res2.status, 400, 'scheme wss 400 döndürmeli');
  });

  test('Octet aralığı dışı IP (192.168.999.1) 400 döner', async () => {
    const env = createEnv();
    const { sessionId, phoneAccessToken } = await createJoinedSession(env);

    const res = await worker.fetch(endpointRequest(sessionId, phoneAccessToken,
      { ...validEndpoint, host: '192.168.999.1' }), env);
    assert.equal(res.status, 400);
    const err = await res.json();
    assert.equal(err.error.code, 'invalid_request');
  });

  test('Yanlış phone token 401 invalid_token döner', async () => {
    const env = createEnv();
    const { sessionId } = await createJoinedSession(env);
    const fakeToken = await generateToken('pa1_');

    const res = await worker.fetch(endpointRequest(sessionId, fakeToken, validEndpoint), env);
    assert.equal(res.status, 401);
    const err = await res.json();
    assert.equal(err.error.code, 'invalid_token');
  });

});

// ─── Aşama 4: GET /v1/sessions/{sessionId} ───────────────────────────────────

describe('Aşama 4: GET /v1/sessions/{sessionId}', () => {

  async function setup(env) {
    const sRes    = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const session = await sRes.json();

    const jRes = await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/join`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pairingToken: session.pairingToken, platform: 'ios', protocolVersion: 2 }),
    }), env);
    const joined = await jRes.json();

    return {
      sessionId: session.sessionId,
      webAccessToken: session.webAccessToken,
      phoneAccessToken: joined.phoneAccessToken,
    };
  }

  function getRequest(sessionId, token) {
    return new Request(`http://localhost/v1/sessions/${sessionId}`, {
      headers: { 'Authorization': `Bearer ${token}` },
    });
  }

  test('waiting durumunda {status, pairingExpiresAt} döner; endpoint yok', async () => {
    const env     = createEnv();
    const sRes    = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const session = await sRes.json();

    const res  = await worker.fetch(getRequest(session.sessionId, session.webAccessToken), env);
    assert.equal(res.status, 200);
    const body = await res.json();
    assert.equal(body.status, 'waiting');
    assert.ok(body.pairingExpiresAt, 'pairingExpiresAt eksik');
    assert.equal(body.endpoint, undefined, 'waiting\'de endpoint olmamalı');
  });

  test('joined durumunda {status, pairingExpiresAt} döner; endpoint yok', async () => {
    const env  = createEnv();
    const data = await setup(env);

    const res  = await worker.fetch(getRequest(data.sessionId, data.webAccessToken), env);
    assert.equal(res.status, 200);
    const body = await res.json();
    assert.equal(body.status, 'joined');
    assert.ok(body.pairingExpiresAt);
    assert.equal(body.endpoint, undefined);
  });

  test('ready durumunda {status, pairingExpiresAt, endpoint} döner', async () => {
    const env  = createEnv();
    const data = await setup(env);

    // Endpoint kaydet
    await worker.fetch(new Request(`http://localhost/v1/sessions/${data.sessionId}/endpoint`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', 'Authorization': `Bearer ${data.phoneAccessToken}` },
      body: JSON.stringify({ host: '192.168.1.5', port: 9000, scheme: 'ws', protocolVersion: 2 }),
    }), env);

    const res  = await worker.fetch(getRequest(data.sessionId, data.webAccessToken), env);
    assert.equal(res.status, 200);
    const body = await res.json();
    assert.equal(body.status, 'ready');
    assert.ok(body.pairingExpiresAt);
    assert.ok(body.endpoint, 'endpoint eksik');
    assert.equal(body.endpoint.host, '192.168.1.5');
    assert.equal(body.endpoint.port, 9000);
  });

  test('Yanlış webAccessToken 401 döner', async () => {
    const env     = createEnv();
    const session = (await (await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env)).json());
    const fakeToken = await generateToken('wa1_');

    const res = await worker.fetch(getRequest(session.sessionId, fakeToken), env);
    assert.equal(res.status, 401);
  });

  test('Var olmayan sessionId 404 döner', async () => {
    const env       = createEnv();
    const fakeId    = crypto.randomUUID();
    const fakeToken = await generateToken('wa1_');

    const res = await worker.fetch(getRequest(fakeId, fakeToken), env);
    assert.equal(res.status, 404);
    const err = await res.json();
    assert.equal(err.error.code, 'session_not_found');
  });

});

// ─── Aşama 5: POST /v1/sessions/{sessionId}/activate ─────────────────────────

describe('Aşama 5: POST /v1/sessions/{sessionId}/activate', () => {

  async function setupReady(env) {
    const sRes = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const session = await sRes.json();

    const jRes = await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/join`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pairingToken: session.pairingToken, platform: 'ios', protocolVersion: 2 }),
    }), env);
    const joined = await jRes.json();

    await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/endpoint`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', 'Authorization': `Bearer ${joined.phoneAccessToken}` },
      body: JSON.stringify({ host: '192.168.1.5', port: 9000, scheme: 'ws', protocolVersion: 2 }),
    }), env);

    return { sessionId: session.sessionId, webAccessToken: session.webAccessToken };
  }

  function activateRequest(sessionId, token) {
    return new Request(`http://localhost/v1/sessions/${sessionId}/activate`, {
      method: 'POST',
      headers: { 'Authorization': `Bearer ${token}` },
    });
  }

  test('ready → active geçişi; activeStartedAt ve activeExpiresAt farkı tam 30dk', async () => {
    const env  = createEnv();
    const data = await setupReady(env);

    const res  = await worker.fetch(activateRequest(data.sessionId, data.webAccessToken), env);
    assert.equal(res.status, 200);
    const body = await res.json();

    assert.equal(body.status, 'active');
    assert.ok(body.activeStartedAt, 'activeStartedAt eksik');
    assert.ok(body.activeExpiresAt, 'activeExpiresAt eksik');

    const diff = new Date(body.activeExpiresAt).getTime() - new Date(body.activeStartedAt).getTime();
    assert.equal(diff, 30 * 60 * 1000, 'Aktif pencere tam 30 dakika olmalı');
  });

  test('GET artık active durumunda endpoint ile birlikte döner', async () => {
    const env  = createEnv();
    const data = await setupReady(env);

    await worker.fetch(activateRequest(data.sessionId, data.webAccessToken), env);

    const res  = await worker.fetch(new Request(`http://localhost/v1/sessions/${data.sessionId}`, {
      headers: { 'Authorization': `Bearer ${data.webAccessToken}` },
    }), env);
    const body = await res.json();

    assert.equal(body.status, 'active');
    assert.ok(body.endpoint, 'active durumunda endpoint eksik');
    assert.ok(body.activeStartedAt);
    assert.ok(body.activeExpiresAt);
  });

  test('İkinci activate çağrısı idempotent; aynı zamanları döndürür', async () => {
    const env  = createEnv();
    const data = await setupReady(env);

    const res1 = await worker.fetch(activateRequest(data.sessionId, data.webAccessToken), env);
    const b1   = await res1.json();

    const res2 = await worker.fetch(activateRequest(data.sessionId, data.webAccessToken), env);
    const b2   = await res2.json();

    assert.equal(res2.status, 200);
    assert.equal(b1.activeStartedAt, b2.activeStartedAt);
    assert.equal(b1.activeExpiresAt, b2.activeExpiresAt);
  });

  test('joined durumunda activate 409 invalid_session_state döner', async () => {
    const env  = createEnv();
    const sRes = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const session = await sRes.json();

    await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/join`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pairingToken: session.pairingToken, platform: 'ios', protocolVersion: 2 }),
    }), env);

    const res = await worker.fetch(activateRequest(session.sessionId, session.webAccessToken), env);
    assert.equal(res.status, 409);
    const err = await res.json();
    assert.equal(err.error.code, 'invalid_session_state');
  });

  test('Yanlış webAccessToken 401 döner', async () => {
    const env  = createEnv();
    const data = await setupReady(env);
    const fakeToken = await generateToken('wa1_');

    const res = await worker.fetch(activateRequest(data.sessionId, fakeToken), env);
    assert.equal(res.status, 401);
  });

});

// ─── Aşama 6: DELETE /v1/sessions/{sessionId} ────────────────────────────────

describe('Aşama 6: DELETE /v1/sessions/{sessionId}', () => {

  async function createActiveSession(env) {
    const sRes = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const session = await sRes.json();

    const jRes = await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/join`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pairingToken: session.pairingToken, platform: 'ios', protocolVersion: 2 }),
    }), env);
    const joined = await jRes.json();

    await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/endpoint`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', 'Authorization': `Bearer ${joined.phoneAccessToken}` },
      body: JSON.stringify({ host: '192.168.1.5', port: 9000, scheme: 'ws', protocolVersion: 2 }),
    }), env);

    await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/activate`, {
      method: 'POST',
      headers: { 'Authorization': `Bearer ${session.webAccessToken}` },
    }), env);

    return {
      sessionId: session.sessionId,
      webAccessToken: session.webAccessToken,
      phoneAccessToken: joined.phoneAccessToken,
    };
  }

  function deleteRequest(sessionId, token) {
    return new Request(`http://localhost/v1/sessions/${sessionId}`, {
      method: 'DELETE',
      headers: { 'Authorization': `Bearer ${token}` },
    });
  }

  test('Geçerli webAccessToken ile DELETE → 204; ardından GET → 404', async () => {
    const env  = createEnv();
    const data = await createActiveSession(env);

    const del = await worker.fetch(deleteRequest(data.sessionId, data.webAccessToken), env);
    assert.equal(del.status, 204);

    const get = await worker.fetch(new Request(`http://localhost/v1/sessions/${data.sessionId}`, {
      headers: { 'Authorization': `Bearer ${data.webAccessToken}` },
    }), env);
    assert.equal(get.status, 404);
  });

  test('Geçerli phoneAccessToken ile DELETE → 204', async () => {
    const env  = createEnv();
    const data = await createActiveSession(env);

    const del = await worker.fetch(deleteRequest(data.sessionId, data.phoneAccessToken), env);
    assert.equal(del.status, 204);
  });

  test('Var olmayan sessionId → 404 session_not_found', async () => {
    const env       = createEnv();
    const fakeId    = crypto.randomUUID();
    const fakeToken = await generateToken('wa1_');

    const res = await worker.fetch(deleteRequest(fakeId, fakeToken), env);
    assert.equal(res.status, 404);
    const err = await res.json();
    assert.equal(err.error.code, 'session_not_found');
  });

  test('Session var fakat yanlış token → 401 invalid_token', async () => {
    const env  = createEnv();
    const data = await createActiveSession(env);
    const fakeToken = await generateToken('wa1_');

    const res = await worker.fetch(deleteRequest(data.sessionId, fakeToken), env);
    assert.equal(res.status, 401);
    const err = await res.json();
    assert.equal(err.error.code, 'invalid_token');
  });

  test('Silinmiş session üzerinde ikinci DELETE → 404 (tombstone yok)', async () => {
    const env  = createEnv();
    const data = await createActiveSession(env);

    await worker.fetch(deleteRequest(data.sessionId, data.webAccessToken), env);
    const res2 = await worker.fetch(deleteRequest(data.sessionId, data.webAccessToken), env);
    assert.equal(res2.status, 404);
  });

});

// ─── Aşama 8: Sağlık ve Swagger Rotaları ──────────────────────────────────────

describe('Aşama 8: Sağlık ve Swagger rotaları', () => {

  test('izin verilen web origin için preflight yanıtı CORS başlıklarını döner', async () => {
    const origin = 'https://example.github.io';
    const env = createEnv({ webOrigin: origin });
    const res = await worker.fetch(new Request('https://api.example.workers.dev/v1/sessions', {
      method: 'OPTIONS',
      headers: { Origin: origin },
    }), env);
    assert.equal(res.status, 204);
    assert.equal(res.headers.get('access-control-allow-origin'), origin);
    assert.equal(res.headers.get('vary'), 'Origin');
  });

  test('izin verilmeyen web origin reddedilir', async () => {
    const env = createEnv({ webOrigin: 'https://example.github.io' });
    const res = await worker.fetch(new Request('https://api.example.workers.dev/v1/sessions', {
      method: 'POST',
      headers: { Origin: 'https://evil.example' },
    }), env);
    assert.equal(res.status, 403);
    assert.deepEqual(await res.json(), { error: { code: 'origin_not_allowed' } });
  });

  test('GET /health → sürümlü sağlık yanıtı döner', async () => {
    const env = createEnv();
    const res = await worker.fetch(new Request('http://localhost/health'), env);
    assert.equal(res.status, 200);
    assert.deepEqual(await res.json(), { status: 'ok', version: '0.1.0' });
  });

  test('GET /docs → 200 ve text/html içerik döner', async () => {
    const env = createEnv();
    const res = await worker.fetch(new Request('http://localhost/docs'), env);
    assert.equal(res.status, 200);
    const ct = res.headers.get('content-type') ?? '';
    assert.ok(ct.includes('text/html'), `Content-Type text/html olmalı, alınan: ${ct}`);
    const text = await res.text();
    assert.ok(text.includes('<html'), 'HTML içeriği bekleniyor');
  });

  test('GET /openapi.yaml → 200 ve yaml içerik döner', async () => {
    const env = createEnv();
    const res = await worker.fetch(new Request('http://localhost/openapi.yaml'), env);
    assert.equal(res.status, 200);
    const text = await res.text();
    assert.ok(text.includes('openapi'), 'OpenAPI içeriği bekleniyor');
  });

});

// ─── Başlangıç şeması: endpoint_protocol_version pozitif integer ─────

describe('Başlangıç şeması (endpoint_protocol_version pozitif integer)', () => {

  // Tüm alanları dolu, geçerli bir "ready" kaydı ekler.
  function insertReadyRow(db, { sessionId, protocolVersion }) {
    db.prepare(`INSERT INTO sessions (
      session_id, status, pairing_token_hmac, web_token_hmac, phone_token_hmac,
      connection_verifier, pairing_expires_at, active_started_at, active_expires_at,
      endpoint_host, endpoint_port, endpoint_scheme, endpoint_protocol_version, created_at
    ) VALUES (?, 'ready', ?, ?, ?, ?, ?, NULL, NULL, ?, ?, 'ws', ?, ?)`).run(
      sessionId, 'pth-value', 'wth-value', 'phh-value', 'cv-value',
      '2026-02-01T00:00:00.000Z', '192.168.1.5', 9000, protocolVersion,
      '2026-01-01T00:00:00.000Z',
    );
  }

  test('Tek 0001 migration dosyası temiz DB şemasını kurar', () => {
    assert.deepEqual(loadMigrations().map((migration) => migration.name), ['0001_sessions.sql']);
  });

  test('Temiz DB: endpoint_protocol_version = 2 DB kısıtından geçer', () => {
    const env = createEnv();
    assert.doesNotThrow(() => insertReadyRow(env._db, { sessionId: 'clean-2', protocolVersion: 2 }));
    const row = env._db.prepare('SELECT endpoint_protocol_version FROM sessions WHERE session_id = ?').get('clean-2');
    assert.equal(row.endpoint_protocol_version, 2);
  });

  test('0 ve negatif endpoint_protocol_version DB tarafından reddedilir', () => {
    const env = createEnv();
    assert.throws(() => insertReadyRow(env._db, { sessionId: 'zero', protocolVersion: 0 }));
    assert.throws(() => insertReadyRow(env._db, { sessionId: 'neg', protocolVersion: -1 }));
  });

  test('Metin ve ondalık endpoint_protocol_version reddedilir (SQLite tip davranışı)', () => {
    const env = createEnv();
    // 'abc' INTEGER affinity ile sayıya çevrilemez → typeof = 'text' → reddedilir.
    assert.throws(() => insertReadyRow(env._db, { sessionId: 'txt', protocolVersion: 'abc' }));
    // 2.5 kayıpsız integer'a çevrilemez → typeof = 'real' → reddedilir.
    assert.throws(() => insertReadyRow(env._db, { sessionId: 'real', protocolVersion: 2.5 }));
  });

  test('Worker, DB\'nin kabul edeceği protocolVersion=3\'u hâlâ 400 ile reddeder (yalnız üretilmiş sürüm geçerli)', async () => {
    const env = createEnv();

    const sRes = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    const session = await sRes.json();
    const jRes = await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/join`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ pairingToken: session.pairingToken, platform: 'ios', protocolVersion: 2 }),
    }), env);
    const joined = await jRes.json();

    const res = await worker.fetch(new Request(`http://localhost/v1/sessions/${session.sessionId}/endpoint`, {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json', 'Authorization': `Bearer ${joined.phoneAccessToken}` },
      body: JSON.stringify({ host: '192.168.1.5', port: 9000, scheme: 'ws', protocolVersion: 3 }),
    }), env);

    assert.equal(res.status, 400, 'Worker protocolVersion=3 için 400 döndürmeli');
    const err = await res.json();
    assert.equal(err.error.code, 'invalid_request');
  });

});

// ─── Cache-Control başlıkları ─────────────────────────────────────────────────

describe('Cache-Control: no-store başlıkları', () => {

  test('POST /v1/sessions (başarı) yanıtında Cache-Control: no-store var', async () => {
    const env = createEnv();
    const res = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    assert.equal(res.status, 201);
    assert.equal(res.headers.get('Cache-Control'), 'no-store');
  });

  test('Hata yanıtında Cache-Control: no-store var (503 örneği)', async () => {
    const env = createEnvNoSecret();
    const res = await worker.fetch(new Request('http://localhost/v1/sessions', { method: 'POST' }), env);
    assert.equal(res.status, 503);
    assert.equal(res.headers.get('Cache-Control'), 'no-store');
  });

  test('Origin başlığıyla CORS sarmalandıktan sonra Cache-Control: no-store korunur', async () => {
    const env = createEnv({ webOrigin: 'https://aykuttakkus.github.io' });
    const res = await worker.fetch(
      new Request('http://localhost/v1/sessions', {
        method: 'POST',
        headers: { Origin: 'https://aykuttakkus.github.io' },
      }),
      env,
    );
    assert.equal(res.status, 201);
    assert.equal(res.headers.get('Cache-Control'), 'no-store');
  });

});
