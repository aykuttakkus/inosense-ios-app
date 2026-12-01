import QRCode from 'qrcode';

export function buildPairingUrl(sessionId, pairingToken, base = location.href.replace(/\/[^/]*$/, '')) {
  return `${base}/join/${sessionId}#pt=${pairingToken}`;
}

export async function renderQr(canvasEl, url) {
  await QRCode.toCanvas(canvasEl, url, { width: 320, margin: 2 });
}
