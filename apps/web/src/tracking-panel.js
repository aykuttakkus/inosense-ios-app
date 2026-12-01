import { sendControl } from './ws.js';

// Pairing ekranı yalnız oturum durumunu gösterir. Landmark, world ve gesture
// verileri web UI'a uğramadan Unity'nin raw buffer hattına gider.
let _panelEl = null;
let _overlayEl = null;
let _movementRulesPanelEl = null;
let _isLoadingGame = false;

export function init(panelEl, overlayEl, movementRulesPanelEl = null) {
  _panelEl = panelEl;
  _overlayEl = overlayEl;
  _movementRulesPanelEl = movementRulesPanelEl;
}

export function onStreamStart() {
  if (_isLoadingGame || !_panelEl) return;
  showPanel();
  _panelEl.innerHTML = `
    <p class="panel-hint">Telefon bağlantısı hazır.</p>
    <button id="btn-start-game" class="panel-btn">Oyuna Başla</button>`;
  _panelEl.querySelector('#btn-start-game').onclick = () => sendControl('startGame');
}

export function onControlAck(msg) {
  if (msg.accepted || !_panelEl) return;
  showPanel();
  _panelEl.innerHTML = '<p class="panel-hint">Oyun başlatılamadı. Bağlantıyı yenileyip tekrar deneyin.</p>';
}

export function showLoading() {
  _isLoadingGame = true;
  showPanel();
  _panelEl.innerHTML = '<p class="panel-hint">Oyun hazırlanıyor…</p>';
}

export function finishLoading() {
  _isLoadingGame = false;
  if (_panelEl) _panelEl.hidden = true;
}

// Unity canvas görünür olduktan sonra açılır. Tekil kural satırları Unity WebGL
// bridge payload'ı geldikçe bu ayrı yüzeye çizilir.
export function showMovementRules() {
  if (!_movementRulesPanelEl) return;
  _movementRulesPanelEl.hidden = false;
  _movementRulesPanelEl.textContent = 'Hareket kuralları hazırlanıyor…';
}

export function parseMovementRulesPayload(rawPayload) {
  let payload;
  try { payload = JSON.parse(rawPayload); } catch { return null; }
  if (!payload || !Array.isArray(payload.movements)) return null;

  const movements = [];
  for (const movement of payload.movements) {
    if (!movement || typeof movement.name !== 'string' || !Array.isArray(movement.groups)) continue;
    const groups = [];
    for (const group of movement.groups) {
      if (!group || typeof group.label !== 'string' || !Array.isArray(group.items)) continue;
      const items = group.items
        .filter(item => item && typeof item.label === 'string' && typeof item.passed === 'boolean')
        .map(item => ({ label: item.label, passed: item.passed }));
      if (items.length > 0) groups.push({ label: group.label, items });
    }
    movements.push({ name: movement.name, groups });
  }
  return { movements };
}

export function updateMovementRules(rawPayload) {
  const payload = parseMovementRulesPayload(rawPayload);
  if (!payload || !_movementRulesPanelEl) return;

  const fragment = document.createDocumentFragment();
  for (const movement of payload.movements) {
    const card = document.createElement('section');
    card.className = 'movement-rule-card';
    const title = document.createElement('h2');
    title.className = 'movement-rule-title';
    title.textContent = movement.name;
    card.append(title);

    for (const group of movement.groups) {
      const heading = document.createElement('h3');
      heading.className = 'movement-rule-group';
      heading.textContent = group.label;
      card.append(heading);
      for (const item of group.items) {
        const row = document.createElement('div');
        row.className = item.passed ? 'movement-rule-item is-passed' : 'movement-rule-item is-failed';
        row.textContent = item.label;
        card.append(row);
      }
    }
    fragment.append(card);
  }

  if (payload.movements.length === 0) {
    const empty = document.createElement('p');
    empty.className = 'movement-rule-empty';
    empty.textContent = 'Aktif hareket yok.';
    fragment.append(empty);
  }
  _movementRulesPanelEl.replaceChildren(fragment);
}

export function reset() {
  _isLoadingGame = false;
  if (_panelEl) _panelEl.hidden = true;
  if (_overlayEl) _overlayEl.hidden = true;
  if (_movementRulesPanelEl) {
    _movementRulesPanelEl.hidden = true;
    _movementRulesPanelEl.textContent = '';
  }
}

function showPanel() {
  if (_overlayEl) _overlayEl.hidden = true;
  if (_panelEl) _panelEl.hidden = false;
}
