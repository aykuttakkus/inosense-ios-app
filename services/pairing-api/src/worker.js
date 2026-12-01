// Cloudflare Worker giriş noktası: route dispatch, error helpers ve body reader.

import * as sessions from './sessions.js';

// UUID v4 biçimi — path parametresi doğrulaması için
const UUID_RE = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i;

export default {
  async fetch(request, env) {
    const origin = request.headers.get('Origin');
    const requestOrigin = new URL(request.url).origin;
    const originAllowed = !origin || origin === requestOrigin || origin === env?.WEB_ORIGIN;

    if (!originAllowed) return errorResponse(403, 'origin_not_allowed');

    if (request.method === 'OPTIONS') {
      if (!origin) return errorResponse(400, 'invalid_request');
      return withCors(new Response(null, { status: 204 }), origin);
    }

    const response = await route(request, env);
    return origin ? withCors(response, origin) : response;
  },
};

async function route(request, env) {
  const url = new URL(request.url);
  const method = request.method;
  const path = url.pathname;

  if (method === 'GET' && path === '/health') {
    return jsonResponse({ status: 'ok', version: '0.1.0' });
  }

  // Tam eşleşme: oturum oluşturma
  if (method === 'POST' && path === '/v1/sessions') {
    return sessions.createSession(request, env);
  }

    // /v1/sessions/{sessionId} ve alt yolları
  const sessionMatch = path.match(/^\/v1\/sessions\/([^/]+)(\/[^/]*)?$/);
  if (sessionMatch) {
    const sessionId = sessionMatch[1];
    const sub = sessionMatch[2] ?? '';

    if (!UUID_RE.test(sessionId)) return errorResponse(400, 'invalid_request');

    if (method === 'POST'   && sub === '/join')     return sessions.joinSession(request, env, sessionId);
    if (method === 'PUT'    && sub === '/endpoint') return sessions.registerEndpoint(request, env, sessionId);
    if (method === 'GET'    && sub === '')          return sessions.getSession(request, env, sessionId);
    if (method === 'POST'   && sub === '/activate') return sessions.activateSession(request, env, sessionId);
    if (method === 'DELETE' && sub === '')          return sessions.deleteSession(request, env, sessionId);
  }

  // Swagger rotaları: assets binding üzerinden dosya döner
  if (method === 'GET' && path === '/docs') {
    return serveAsset(env, '/swagger.html', 'text/html');
  }
  if (method === 'GET' && path === '/openapi.yaml') {
    return serveAsset(env, '/openapi.yaml', 'text/yaml; charset=utf-8');
  }

  return errorResponse(404, 'not_found');
}

// --- Yardımcı fonksiyonlar (sessions.js ve testler tarafından da kullanılır) ---

export function errorResponse(status, code) {
  return Response.json({ error: { code } }, { status, headers: { 'Cache-Control': 'no-store' } });
}

export function jsonResponse(body, status = 200) {
  return Response.json(body, { status, headers: { 'Cache-Control': 'no-store' } });
}

function withCors(response, origin) {
  const headers = new Headers(response.headers);
  headers.set('Access-Control-Allow-Origin', origin);
  headers.set('Access-Control-Allow-Headers', 'Authorization, Content-Type');
  headers.set('Access-Control-Allow-Methods', 'GET, POST, PUT, DELETE, OPTIONS');
  headers.set('Vary', 'Origin');
  return new Response(response.body, {
    status: response.status,
    statusText: response.statusText,
    headers,
  });
}

// İstek gövdesini okur; boşsa null döner
export async function readBody(request) {
  const bytes = await request.arrayBuffer();
  if (bytes.byteLength === 0) return null;
  return new TextDecoder().decode(bytes);
}

async function serveAsset(env, filePath, contentType) {
  // Assets binding üzerinden statik dosya; içerik worker.js'e gömülmez
  const assetRequest = new Request(`http://assets${filePath}`);
  const response = await env.ASSETS.fetch(assetRequest);
  if (!response.ok) return errorResponse(404, 'not_found');
  return new Response(response.body, {
    headers: { 'Content-Type': contentType },
  });
}
