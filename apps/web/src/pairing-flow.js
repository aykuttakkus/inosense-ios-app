import { createSession, pollUntilReady, activateSession, deleteSession } from './api.js';
import { buildPairingUrl, renderQr } from './qr.js';
import { connect, disconnect, enableBuffer, setOnStartGameAccepted } from './ws.js';
import { loadUnity, isUnityReady } from './unity-loader.js';
import * as panel from './tracking-panel.js';

const btn          = document.querySelector('#create-btn');
const canvas       = document.querySelector('#qr-canvas');
const spinner      = document.querySelector('#loading-spinner');
const status       = document.querySelector('#status');
const shell        = document.querySelector('.shell');
const unityCanvas  = document.querySelector('#unity-canvas');

const MESAJ = {
  yukleniyor:  'Bağlantı oluşturuluyor…',
  hazir:       'iPhone\'unuzla QR kodu okutun.',
  baglaniyor:  'Telefon bağlandı.',
  suresDoldu:  'Bu bağlantı artık kullanılamıyor.',
  koptu:       'Telefon bağlantısı kesildi. Uygulama arka planda olabilir.\n'
             + 'iPhone uygulamasını ön plana alın, ardından yeni QR oluşturun.',
  hata:        'Bağlantı kurulamadı.',
  unityHata:   'Unity yüklenemedi. Sayfayı yenileyip tekrar deneyin.',
};

// Tokenlar yalnızca sayfa açıkken bellekte tutulur.
let currentSession      = null;
let pollAbortController = null;
let sessionGeneration   = 0;
let expiryTimeoutId     = null;

function showSpinner() {
  canvas.hidden  = true;
  spinner.hidden = false;
  btn.disabled   = true;
}

function hideSpinner() {
  spinner.hidden = true;
}

function showRecovery(text) {
  canvas.hidden  = true;
  hideSpinner();
  unityCanvas.style.visibility    = 'hidden';
  unityCanvas.style.pointerEvents = 'none';
  panel.reset();
  shell.style.display = '';
  status.textContent  = text;
  btn.disabled        = false;
}

export async function startNew() {
  // Eski oturumu temizle
  pollAbortController?.abort();
  disconnect();
  panel.reset();
  if (expiryTimeoutId) { clearTimeout(expiryTimeoutId); expiryTimeoutId = null; }
  if (currentSession) {
    deleteSession(currentSession.sessionId, currentSession.webAccessToken);
    currentSession = null;
  }

  const gen = ++sessionGeneration;
  let errorHandled = false;
  let wsOpen       = false;

  function invalidateCurrentSession(message) {
    if (sessionGeneration !== gen) return;
    errorHandled = true;
    if (expiryTimeoutId) { clearTimeout(expiryTimeoutId); expiryTimeoutId = null; }
    pollAbortController?.abort();
    wsOpen = false;
    disconnect();
    if (currentSession) {
      deleteSession(currentSession.sessionId, currentSession.webAccessToken);
      currentSession = null;
    }
    showRecovery(message);
  }

  // UI: yükleniyor
  unityCanvas.style.visibility    = 'hidden';
  unityCanvas.style.pointerEvents = 'none';
  shell.style.display = '';
  canvas.hidden       = true;
  spinner.hidden      = true;
  btn.disabled        = true;
  status.textContent  = MESAJ.yukleniyor;

  // Aşama 1: session yarat + QR göster
  try {
    currentSession = await createSession();
    const url = buildPairingUrl(currentSession.sessionId, currentSession.pairingToken);
    await renderQr(canvas, url);
    if (sessionGeneration !== gen) return;
    canvas.hidden      = false;
    status.textContent = MESAJ.hazir;
    btn.textContent    = 'Yeni QR oluştur';
    btn.disabled       = false;
  } catch {
    if (sessionGeneration !== gen) return;
    status.textContent = MESAJ.hata;
    btn.disabled       = false;
    return;
  }

  // Expiry timer: pairingExpiresAt gerçek süre kaynağı
  const msUntilExpiry = new Date(currentSession.pairingExpiresAt).getTime() - Date.now();
  const abortController = new AbortController();
  pollAbortController = abortController;

  if (msUntilExpiry <= 0) { invalidateCurrentSession(MESAJ.suresDoldu); return; }

  expiryTimeoutId = setTimeout(() => {
    invalidateCurrentSession(MESAJ.suresDoldu);
  }, msUntilExpiry);

  // Aşama 2: arka planda endpoint bekle
  let endpoint;
  try {
    endpoint = await pollUntilReady(
      currentSession.sessionId,
      currentSession.webAccessToken,
      { signal: abortController.signal, maxAttempts: 300, intervalMs: 2000 }
    );
    if (abortController.signal.aborted || pollAbortController !== abortController) return;
    if (expiryTimeoutId) { clearTimeout(expiryTimeoutId); expiryTimeoutId = null; }
  } catch (err) {
    if (err.message === 'aborted') return;
    if (pollAbortController !== abortController) return;
    invalidateCurrentSession(MESAJ.hata);
    return;
  }

  // Aşama 3: QR tarandı; spinner göster, WebSocket + hello/hello_ack + activate
  showSpinner();
  status.textContent = MESAJ.baglaniyor;

  connect(`ws://${endpoint.host}:${endpoint.port}`, {
    sessionId:       currentSession.sessionId,
    connectionToken: currentSession.connectionToken,

    onOpen: async () => {
      if (sessionGeneration !== gen) return;
      wsOpen = true;

      // hello_ack alındı; activate tamamlanana kadar Unity ve buffer kapalı kalır
      try {
        await activateSession(currentSession.sessionId, currentSession.webAccessToken);
      } catch {
        if (!wsOpen) return;
        if (sessionGeneration !== gen) return;
        wsOpen = false;
        invalidateCurrentSession(MESAJ.hata);
        return;
      }

      if (!wsOpen || sessionGeneration !== gen) return;
      hideSpinner();
      shell.style.display = 'none';

      // startGame accepted gelince Unity yüklenir; fire-once callback
      setOnStartGameAccepted(async () => {
        if (!wsOpen || sessionGeneration !== gen) return;

        if (isUnityReady()) {
          enableBuffer();
          unityCanvas.style.visibility    = 'visible';
          unityCanvas.style.pointerEvents = 'auto';
          panel.showMovementRules();
          return;
        }

        panel.showLoading();
        try {
          await loadUnity(unityCanvas);
        } catch {
          if (!wsOpen || sessionGeneration !== gen) return;
          invalidateCurrentSession(MESAJ.unityHata);
          return;
        }
        if (!wsOpen || sessionGeneration !== gen) return;
        enableBuffer();
        unityCanvas.style.visibility    = 'visible';
        unityCanvas.style.pointerEvents = 'auto';
        panel.finishLoading();
        panel.showMovementRules();
      });
    },

    onError: () => {
      if (sessionGeneration !== gen) return;
      invalidateCurrentSession(MESAJ.hata);
    },

    onClose: (wasOpened) => {
      if (sessionGeneration !== gen) return;
      if (errorHandled) { wsOpen = false; return; }
      const prevWsOpen = wsOpen;
      wsOpen = false;
      if (prevWsOpen) {
        invalidateCurrentSession(MESAJ.koptu);
      } else if (!wasOpened) {
        invalidateCurrentSession(MESAJ.hata);
      }
    },
  });
}
