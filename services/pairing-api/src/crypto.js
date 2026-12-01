// Token üretimi, HMAC doğrulama ve WebSocket bağlantı verifier yardımcıları.
// Ham tokenlar hiçbir zaman D1'e yazılmaz; yalnızca HMAC değerleri saklanır.

// Byte dizisini URL-safe Base64'e çevirir (padding olmadan)
function bytesToBase64Url(bytes) {
  let binary = '';
  for (const b of bytes) binary += String.fromCharCode(b);
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=/g, '');
}

// 32 rastgele bayttan prefix'li token üretir; örn. "pt1_<43 karakter>"
export async function generateToken(prefix) {
  const bytes = crypto.getRandomValues(new Uint8Array(32));
  return prefix + bytesToBase64Url(bytes);
}

// HMAC-SHA256 ile token hash'i üretir; D1'e yazılacak değeri döndürür
export async function hmacSha256(secret, message) {
  const enc = new TextEncoder();
  const key = await crypto.subtle.importKey(
    'raw',
    enc.encode(secret),
    { name: 'HMAC', hash: 'SHA-256' },
    false,
    ['sign']
  );
  const sig = await crypto.subtle.sign('HMAC', key, enc.encode(message));
  return bytesToBase64Url(new Uint8Array(sig));
}

// WebSocket hello doğrulaması için SHA-256 verifier üretir.
// Domain ayrıştırması: "inosense:ws:v1:<token>" biçimi başka amaçlarla çakışmayı önler.
export async function connectionVerifier(token) {
  const data = new TextEncoder().encode(`inosense:ws:v1:${token}`);
  const digest = await crypto.subtle.digest('SHA-256', data);
  return bytesToBase64Url(new Uint8Array(digest));
}

// Zamanlama saldırılarına karşı sabit süreli string karşılaştırması
export function timingSafeEqual(a, b) {
  const enc = new TextEncoder();
  const bufA = enc.encode(a);
  const bufB = enc.encode(b);
  if (bufA.length !== bufB.length) return false;
  let diff = 0;
  for (let i = 0; i < bufA.length; i++) diff |= bufA[i] ^ bufB[i];
  return diff === 0;
}
