import { getBuffer, isStale, getRevision, getDiagnostics, setPanel } from './ws.js';
import * as panel from './tracking-panel.js';
import { startNew } from './pairing-flow.js';

// .jslib, getBuffer() ile browser Float32Array'ini okur ve Unity'nin
// HEAPF32 belleğine 254 sayıyı kopyalar. Frame başına JSON, string veya SendMessage kullanılmaz.
window._inosenseWs = { getBuffer, isStale, getRevision, getDiagnostics };
window._inosenseMovementRules = { receive: panel.updateMovementRules };

const btn             = document.querySelector('#create-btn');
const trackingPanel   = document.querySelector('#tracking-panel');
const trackingOverlay = document.querySelector('#tracking-overlay');
const movementRulesPanel = document.querySelector('#movement-rules-panel');

panel.init(trackingPanel, trackingOverlay, movementRulesPanel);
setPanel(panel);

btn.addEventListener('click', startNew);
