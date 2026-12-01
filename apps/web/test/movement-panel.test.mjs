import assert from 'node:assert/strict';
import { test } from 'node:test';
import { init, parseMovementRulesPayload, reset, showMovementRules } from '../src/tracking-panel.js';

test('movement-panel-01: Unity görünür olduğunda ayrı panel açılır, reset eski metni temizler', () => {
  const movementPanel = { hidden: true, textContent: '' };

  init(null, null, movementPanel);
  showMovementRules();

  assert.equal(movementPanel.hidden, false);
  assert.equal(movementPanel.textContent, 'Hareket kuralları hazırlanıyor…');

  reset();

  assert.equal(movementPanel.hidden, true);
  assert.equal(movementPanel.textContent, '');
});

test('movement-panel-02: yalnız geçerli tekil rule sonuçları korunur', () => {
  const payload = parseMovementRulesPayload(JSON.stringify({
    movements: [{
      name: 'thumb-pinky-open',
      groups: [{
        label: 'Angle',
        items: [
          { label: 'ThumbMCP', passed: true },
          { label: 'PinkyPIP', passed: false },
          { label: 42, passed: true },
        ],
      }],
    }],
  }));

  assert.deepEqual(payload, {
    movements: [{
      name: 'thumb-pinky-open',
      groups: [{
        label: 'Angle',
        items: [
          { label: 'ThumbMCP', passed: true },
          { label: 'PinkyPIP', passed: false },
        ],
      }],
    }],
  });
  assert.equal(parseMovementRulesPayload('{'), null);
});
