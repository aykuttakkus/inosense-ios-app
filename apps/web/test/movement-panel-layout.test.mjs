import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const styles = readFileSync(new URL('../styles.css', import.meta.url), 'utf8');

test('movement-panel-layout-01: iki hareket kartı yan yana ve kaydırmasızdır', () => {
  const panelRule = styles.match(/#movement-rules-panel\s*\{[^}]*\}/s)?.[0] ?? '';

  assert.match(panelRule, /grid-template-columns:\s*repeat\(2, minmax\(0, 1fr\)\)/);
  assert.match(panelRule, /overflow:\s*hidden/);
  assert.doesNotMatch(panelRule, /overflow-y/);
});
