const REQUIRED_FIELDS = ['sessionId', 'pairingToken', 'webAccessToken', 'connectionToken', 'pairingExpiresAt'];
const API_BASE_URL = (import.meta.env?.VITE_API_BASE_URL ?? '').replace(/\/+$/, '');

export function apiUrl(path, baseUrl = API_BASE_URL) {
  return `${baseUrl.replace(/\/+$/, '')}${path}`;
}

export async function createSession() {
  const res = await fetch(apiUrl('/v1/sessions'), { method: 'POST' });
  if (!res.ok) throw new Error(`${res.status}`);
  const data = await res.json();
  for (const key of REQUIRED_FIELDS) {
    if (typeof data[key] !== 'string') throw new Error('Geçersiz yanıt');
  }
  return data;
}

export async function getSession(sessionId, webAccessToken) {
  const res = await fetch(apiUrl(`/v1/sessions/${encodeURIComponent(sessionId)}`), {
    headers: { Authorization: `Bearer ${webAccessToken}` },
  });
  if (!res.ok) throw new Error(`${res.status}`);
  return res.json();
}

export async function pollUntilReady(sessionId, webAccessToken, {
  signal,
  maxAttempts = 60,
  intervalMs  = 2000,
} = {}) {
  for (let i = 0; i < maxAttempts; i++) {
    if (signal?.aborted) throw new Error('aborted');
    const data = await getSession(sessionId, webAccessToken);
    const hasEndpoint = (data.status === 'ready' || data.status === 'active')
                        && data.endpoint;
    if (hasEndpoint) return data.endpoint;
    await delay(intervalMs, signal);
  }
  throw new Error('timeout');
}

export async function activateSession(sessionId, webAccessToken) {
  const res = await fetch(apiUrl(`/v1/sessions/${encodeURIComponent(sessionId)}/activate`), {
    method: 'POST',
    headers: { Authorization: `Bearer ${webAccessToken}` },
  });
  if (!res.ok) throw new Error(`${res.status}`);
  return res.json();
}

export async function deleteSession(sessionId, webAccessToken) {
  try {
    await fetch(apiUrl(`/v1/sessions/${encodeURIComponent(sessionId)}`), {
      method: 'DELETE',
      headers: { Authorization: `Bearer ${webAccessToken}` },
    });
  } catch { /* en iyi çaba */ }
}

function delay(ms, signal) {
  return new Promise((resolve, reject) => {
    const id = setTimeout(resolve, ms);
    signal?.addEventListener('abort', () => {
      clearTimeout(id);
      reject(new Error('aborted'));
    }, { once: true });
  });
}
