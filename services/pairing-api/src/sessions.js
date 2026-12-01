// Altı pairing endpoint'inin implementasyonu ve D1 sorguları.

import { generateToken, hmacSha256, connectionVerifier, timingSafeEqual } from './crypto.js';
import { errorResponse, jsonResponse, readBody } from './worker.js';
import { PROTOCOL_VERSION } from './tracking-protocol.generated.js';

// Pairing token: "pt1_" + 43 karakter URL-safe Base64
const PAIRING_TOKEN_RE = /^pt1_[A-Za-z0-9_-]{43}$/;
// Web access token
const WEB_TOKEN_RE = /^wa1_[A-Za-z0-9_-]{43}$/;
// Phone access token
const PHONE_TOKEN_RE = /^pa1_[A-Za-z0-9_-]{43}$/;

// Yalnızca RFC 1918 özel IPv4 aralıklarını kabul eder; octet değerleri 0–255 arasında olmalı
function isPrivateIPv4(host) {
  const parts = host.split('.');
  if (parts.length !== 4) return false;
  for (const part of parts) {
    if (!/^\d+$/.test(part)) return false;   // yalnızca rakam
    const n = parseInt(part, 10);
    if (n < 0 || n > 255) return false;      // octet aralığı
    if (String(n) !== part) return false;    // "01" gibi önde sıfır engeli
  }
  const [a, b] = parts.map(Number);
  if (a === 10) return true;                          // 10.0.0.0/8
  if (a === 172 && b >= 16 && b <= 31) return true;  // 172.16.0.0/12
  if (a === 192 && b === 168) return true;            // 192.168.0.0/16
  return false;
}

const PAIRING_DURATION_MS = 5 * 60 * 1000;   // 5 dakika
const ACTIVE_DURATION_MS  = 30 * 60 * 1000;  // 30 dakika

// Authorization başlığından Bearer token çıkarır
function bearerToken(request) {
  const header = request.headers.get('Authorization') ?? '';
  const match = header.match(/^Bearer (.+)$/);
  return match ? match[1] : null;
}

// HMAC_SECRET kontrolü: eksik veya 32 bayttan kısa ise 503 döndürür
function checkSecret(env) {
  const secret = env?.HMAC_SECRET;
  if (!secret || new TextEncoder().encode(secret).length < 32) return null;
  return secret;
}

// --- POST /v1/sessions ---
// Yeni oturum oluşturur; pairing, web ve bağlantı token'larını üretir.
export async function createSession(request, env) {
  if (!env?.DB) return errorResponse(503, 'service_unavailable');
  const secret = checkSecret(env);
  if (!secret) return errorResponse(503, 'service_unavailable');

  const now = Date.now();
  const sessionId = crypto.randomUUID();
  const pairingExpiresAt = new Date(now + PAIRING_DURATION_MS).toISOString();
  const createdAt = new Date(now).toISOString();

  const pairingToken   = await generateToken('pt1_');
  const webAccessToken = await generateToken('wa1_');
  const connToken      = await generateToken('ct1_');

  const pairingHmac  = await hmacSha256(secret, pairingToken);
  const webHmac      = await hmacSha256(secret, webAccessToken);
  const connVerifier = await connectionVerifier(connToken);

  try {
    const result = await env.DB
      .prepare(
        'INSERT INTO sessions (session_id, status, pairing_token_hmac, web_token_hmac, connection_verifier, pairing_expires_at, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)'
      )
      .bind(sessionId, 'waiting', pairingHmac, webHmac, connVerifier, pairingExpiresAt, createdAt)
      .run();
    if (!result.success) throw new Error('insert failed');
  } catch {
    return errorResponse(503, 'service_unavailable');
  }

  return jsonResponse(
    { sessionId, pairingToken, webAccessToken, connectionToken: connToken, pairingExpiresAt },
    201
  );
}

// --- POST /v1/sessions/{sessionId}/join ---
// Telefon, pairing token sunarak oturuma katılır ve phone access token alır.
export async function joinSession(request, env, sessionId) {
  if (!env?.DB) return errorResponse(503, 'service_unavailable');
  const secret = checkSecret(env);
  if (!secret) return errorResponse(503, 'service_unavailable');

  const ct = (request.headers.get('content-type') ?? '').split(';')[0].trim().toLowerCase();
  if (ct !== 'application/json') return errorResponse(415, 'unsupported_media_type');

  const bodyText = await readBody(request);
  if (!bodyText) return errorResponse(400, 'invalid_request');

  let body;
  try { body = JSON.parse(bodyText); } catch { return errorResponse(400, 'invalid_request'); }

  if (typeof body !== 'object' || body === null || Array.isArray(body)) {
    return errorResponse(400, 'invalid_request');
  }

  const { pairingToken, platform, protocolVersion } = body;
  if (Object.keys(body).length !== 3) return errorResponse(400, 'invalid_request');
  if (typeof pairingToken !== 'string') return errorResponse(400, 'invalid_request');
  if (platform !== 'ios') return errorResponse(400, 'invalid_request');
  if (protocolVersion !== PROTOCOL_VERSION) return errorResponse(400, 'invalid_request');
  if (!PAIRING_TOKEN_RE.test(pairingToken)) return errorResponse(401, 'invalid_token');

  let row;
  try {
    row = await env.DB
      .prepare('SELECT status, pairing_token_hmac, connection_verifier, pairing_expires_at FROM sessions WHERE session_id = ?')
      .bind(sessionId)
      .first();
  } catch { return errorResponse(503, 'service_unavailable'); }

  if (!row) return errorResponse(404, 'session_not_found');

  const incomingHmac = await hmacSha256(secret, pairingToken);
  if (!timingSafeEqual(row.pairing_token_hmac, incomingHmac)) {
    return errorResponse(401, 'invalid_token');
  }

  const nowIso = new Date().toISOString();
  if (row.pairing_expires_at <= nowIso) return errorResponse(410, 'session_expired');

  if (['joined', 'ready', 'active'].includes(row.status)) {
    return errorResponse(409, 'session_already_joined');
  }
  if (row.status !== 'waiting') return errorResponse(409, 'invalid_session_state');

  const phoneAccessToken = await generateToken('pa1_');
  const phoneHmac        = await hmacSha256(secret, phoneAccessToken);

  let result;
  try {
    result = await env.DB
      .prepare(
        "UPDATE sessions SET status = 'joined', phone_token_hmac = ? WHERE session_id = ? AND status = 'waiting' AND pairing_token_hmac = ? AND pairing_expires_at > ?"
      )
      .bind(phoneHmac, sessionId, incomingHmac, nowIso)
      .run();
    if (!result.success) throw new Error('update failed');
  } catch { return errorResponse(503, 'service_unavailable'); }

  if (result.meta.changes === 0) {
    // Yarış koşulu: başka bir istek aynı anda join yaptı
    return errorResponse(409, 'session_already_joined');
  }

  return jsonResponse({
    phoneAccessToken,
    connectionTokenVerifier: row.connection_verifier,
    pairingExpiresAt: row.pairing_expires_at,
  });
}

// --- PUT /v1/sessions/{sessionId}/endpoint ---
// Telefon WebSocket sunucu adresini kaydeder; joined → ready geçişini tetikler.
export async function registerEndpoint(request, env, sessionId) {
  if (!env?.DB) return errorResponse(503, 'service_unavailable');
  const secret = checkSecret(env);
  if (!secret) return errorResponse(503, 'service_unavailable');

  const ct = (request.headers.get('content-type') ?? '').split(';')[0].trim().toLowerCase();
  if (ct !== 'application/json') return errorResponse(415, 'unsupported_media_type');

  const rawToken = bearerToken(request);
  if (!rawToken || !PHONE_TOKEN_RE.test(rawToken)) return errorResponse(401, 'invalid_token');

  const bodyText = await readBody(request);
  if (!bodyText) return errorResponse(400, 'invalid_request');

  let body;
  try { body = JSON.parse(bodyText); } catch { return errorResponse(400, 'invalid_request'); }

  if (typeof body !== 'object' || body === null || Array.isArray(body)) {
    return errorResponse(400, 'invalid_request');
  }

  const { host, port, scheme, protocolVersion } = body;
  if (Object.keys(body).length !== 4) return errorResponse(400, 'invalid_request');

  if (typeof host !== 'string' || !isPrivateIPv4(host)) {
    return errorResponse(400, 'invalid_request');
  }
  if (typeof port !== 'number' || !Number.isInteger(port) || port < 1024 || port > 65535) {
    return errorResponse(400, 'invalid_request');
  }
  if (scheme !== 'ws') return errorResponse(400, 'invalid_request');
  if (protocolVersion !== PROTOCOL_VERSION) return errorResponse(400, 'invalid_request');

  let row;
  try {
    row = await env.DB
      .prepare('SELECT status, phone_token_hmac, pairing_expires_at, active_expires_at FROM sessions WHERE session_id = ?')
      .bind(sessionId)
      .first();
  } catch { return errorResponse(503, 'service_unavailable'); }

  if (!row) return errorResponse(404, 'session_not_found');
  if (!row.phone_token_hmac) return errorResponse(401, 'invalid_token');

  const incomingHmac = await hmacSha256(secret, rawToken);
  if (!timingSafeEqual(row.phone_token_hmac, incomingHmac)) {
    return errorResponse(401, 'invalid_token');
  }

  const nowIso = new Date().toISOString();

  if (row.status === 'waiting') return errorResponse(409, 'invalid_session_state');
  // Aktif session'da endpoint değiştirilmez
  if (row.status === 'active') return errorResponse(409, 'invalid_session_state');
  if (!['joined', 'ready'].includes(row.status)) {
    return errorResponse(409, 'invalid_session_state');
  }
  if (row.pairing_expires_at <= nowIso) return errorResponse(410, 'session_expired');

  const sql = row.status === 'joined'
    ? "UPDATE sessions SET status = 'ready', endpoint_host = ?, endpoint_port = ?, endpoint_scheme = ?, endpoint_protocol_version = ? WHERE session_id = ? AND status = 'joined' AND phone_token_hmac = ? AND pairing_expires_at > ?"
    : "UPDATE sessions SET endpoint_host = ?, endpoint_port = ?, endpoint_scheme = ?, endpoint_protocol_version = ? WHERE session_id = ? AND status = 'ready' AND phone_token_hmac = ? AND pairing_expires_at > ?";

  try {
    const result = await env.DB
      .prepare(sql)
      .bind(host, port, scheme, protocolVersion, sessionId, incomingHmac, nowIso)
      .run();
    if (!result.success) throw new Error('update failed');
  } catch { return errorResponse(503, 'service_unavailable'); }

  return new Response(null, { status: 204 });
}

// --- GET /v1/sessions/{sessionId} ---
// Web istemcisi oturum durumunu sorgular; duruma göre farklı alan seti döner.
export async function getSession(request, env, sessionId) {
  if (!env?.DB) return errorResponse(503, 'service_unavailable');
  const secret = checkSecret(env);
  if (!secret) return errorResponse(503, 'service_unavailable');

  const rawToken = bearerToken(request);
  if (!rawToken || !WEB_TOKEN_RE.test(rawToken)) return errorResponse(401, 'invalid_token');

  let row;
  try {
    row = await env.DB
      .prepare('SELECT status, web_token_hmac, pairing_expires_at, active_started_at, active_expires_at, endpoint_host, endpoint_port, endpoint_scheme, endpoint_protocol_version FROM sessions WHERE session_id = ?')
      .bind(sessionId)
      .first();
  } catch { return errorResponse(503, 'service_unavailable'); }

  if (!row) return errorResponse(404, 'session_not_found');

  const incomingHmac = await hmacSha256(secret, rawToken);
  if (!timingSafeEqual(row.web_token_hmac, incomingHmac)) {
    return errorResponse(401, 'invalid_token');
  }

  const nowIso = new Date().toISOString();

  if (row.status === 'active') {
    if (!row.active_expires_at || row.active_expires_at <= nowIso) {
      return errorResponse(410, 'session_expired');
    }
    return jsonResponse({
      status: 'active',
      activeStartedAt: row.active_started_at,
      activeExpiresAt: row.active_expires_at,
      endpoint: buildEndpoint(row),
    });
  }

  if (row.pairing_expires_at <= nowIso) return errorResponse(410, 'session_expired');

  if (row.status === 'ready') {
    return jsonResponse({
      status: 'ready',
      pairingExpiresAt: row.pairing_expires_at,
      endpoint: buildEndpoint(row),
    });
  }

  return jsonResponse({ status: row.status, pairingExpiresAt: row.pairing_expires_at });
}

// --- POST /v1/sessions/{sessionId}/activate ---
// Web istemcisi oturumu aktif eder; 30 dakikalık aktif pencereyi başlatır.
export async function activateSession(request, env, sessionId) {
  if (!env?.DB) return errorResponse(503, 'service_unavailable');
  const secret = checkSecret(env);
  if (!secret) return errorResponse(503, 'service_unavailable');

  const rawToken = bearerToken(request);
  if (!rawToken || !WEB_TOKEN_RE.test(rawToken)) return errorResponse(401, 'invalid_token');

  let row;
  try {
    row = await env.DB
      .prepare('SELECT status, web_token_hmac, pairing_expires_at, active_started_at, active_expires_at, endpoint_host FROM sessions WHERE session_id = ?')
      .bind(sessionId)
      .first();
  } catch { return errorResponse(503, 'service_unavailable'); }

  if (!row) return errorResponse(404, 'session_not_found');

  const incomingHmac = await hmacSha256(secret, rawToken);
  if (!timingSafeEqual(row.web_token_hmac, incomingHmac)) {
    return errorResponse(401, 'invalid_token');
  }

  const nowIso = new Date().toISOString();

  if (['waiting', 'joined'].includes(row.status)) {
    return errorResponse(409, 'invalid_session_state');
  }

  // İdempotent: zaten aktifse mevcut zamanları döndür
  if (row.status === 'active') {
    if (row.active_expires_at <= nowIso) return errorResponse(410, 'session_expired');
    return jsonResponse({
      status: 'active',
      activeStartedAt: row.active_started_at,
      activeExpiresAt: row.active_expires_at,
    });
  }

  if (row.status !== 'ready') return errorResponse(409, 'invalid_session_state');
  if (row.pairing_expires_at <= nowIso) return errorResponse(410, 'session_expired');
  if (!row.endpoint_host) return errorResponse(409, 'invalid_session_state');

  const now = Date.now();
  const activeStartedAt = new Date(now).toISOString();
  const activeExpiresAt = new Date(now + ACTIVE_DURATION_MS).toISOString();

  try {
    const result = await env.DB
      .prepare(
        "UPDATE sessions SET status = 'active', active_started_at = ?, active_expires_at = ? WHERE session_id = ? AND status = 'ready' AND web_token_hmac = ? AND pairing_expires_at > ?"
      )
      .bind(activeStartedAt, activeExpiresAt, sessionId, incomingHmac, nowIso)
      .run();
    if (!result.success) throw new Error('update failed');
    if (result.meta.changes === 0) return errorResponse(409, 'invalid_session_state');
  } catch { return errorResponse(503, 'service_unavailable'); }

  return jsonResponse({ status: 'active', activeStartedAt, activeExpiresAt });
}

// --- DELETE /v1/sessions/{sessionId} ---
// Web veya telefon token'ıyla oturumu fiziksel olarak siler.
export async function deleteSession(request, env, sessionId) {
  if (!env?.DB) return errorResponse(503, 'service_unavailable');
  const secret = checkSecret(env);
  if (!secret) return errorResponse(503, 'service_unavailable');

  const rawToken = bearerToken(request);
  if (!rawToken) return errorResponse(401, 'invalid_token');

  const isWeb   = WEB_TOKEN_RE.test(rawToken);
  const isPhone = PHONE_TOKEN_RE.test(rawToken);
  if (!isWeb && !isPhone) return errorResponse(401, 'invalid_token');

  let row;
  try {
    row = await env.DB
      .prepare('SELECT web_token_hmac, phone_token_hmac FROM sessions WHERE session_id = ?')
      .bind(sessionId)
      .first();
  } catch { return errorResponse(503, 'service_unavailable'); }

  if (!row) return errorResponse(404, 'session_not_found');

  // Token doğrulama: gelen HMAC'ı saklanan HMAC ile karşılaştır
  const storedHmac = isWeb ? row.web_token_hmac : row.phone_token_hmac;
  if (!storedHmac) return errorResponse(401, 'invalid_token');

  const incomingHmac = await hmacSha256(secret, rawToken);
  if (!timingSafeEqual(storedHmac, incomingHmac)) {
    return errorResponse(401, 'invalid_token');
  }

  try {
    await env.DB
      .prepare('DELETE FROM sessions WHERE session_id = ?')
      .bind(sessionId)
      .run();
  } catch { return errorResponse(503, 'service_unavailable'); }

  return new Response(null, { status: 204 });
}

// Endpoint alanlarını yanıt nesnesine toplar
function buildEndpoint(row) {
  return {
    host: row.endpoint_host,
    port: row.endpoint_port,
    scheme: row.endpoint_scheme,
    protocolVersion: row.endpoint_protocol_version,
  };
}
