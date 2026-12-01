// Test ortamı yardımcısı: node:sqlite ile in-memory D1 mock ve env nesnesi oluşturur.

import { readFileSync, readdirSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { DatabaseSync } from 'node:sqlite';

const dir = dirname(fileURLToPath(import.meta.url));
const migrationsDir = join(dir, '../migrations');

// migrations/*.sql dosyalarını dosya adına göre sıralı döndürür ([{ name, sql }]).
export function loadMigrations() {
  return readdirSync(migrationsDir)
    .filter((f) => f.endsWith('.sql'))
    .sort()
    .map((name) => ({ name, sql: readFileSync(join(migrationsDir, name), 'utf8') }));
}

// Migration'ları dosya adı sırasıyla uygular. upToName verilirse o dosya dahil durur.
export function applyMigrations(db, upToName = null) {
  for (const { name, sql } of loadMigrations()) {
    db.exec(sql);
    if (upToName && name === upToName) break;
  }
}

// D1'in .prepare().bind().run() ve .first() arayüzünü senkron SQLite üzerine sarmalar
function createDbMock(db) {
  return {
    prepare(sql) {
      return {
        bind(...args) {
          return {
            async run() {
              try {
                const result = db.prepare(sql).run(...args);
                return { success: true, meta: { changes: result.changes ?? 0 } };
              } catch {
                // Kısıt ihlali gibi SQLite hataları — D1 success:false davranışını taklit eder
                return { success: false, meta: { changes: 0 } };
              }
            },
            async first() {
              try {
                const row = db.prepare(sql).get(...args);
                return row ?? null;
              } catch {
                return null;
              }
            },
          };
        },
      };
    },
  };
}

// ASSETS binding mock'u: route testlerinde gerçek dosya okumadan basit yanıt döner
function createAssetsMock() {
  return {
    async fetch(req) {
      const path = new URL(req.url).pathname;
      if (path === '/swagger.html') {
        return new Response('<html><body>Swagger UI</body></html>', {
          headers: { 'Content-Type': 'text/html' },
        });
      }
      if (path === '/openapi.yaml') {
        return new Response('openapi: "3.1.0"\ninfo:\n  title: Pairing API\n', {
          headers: { 'Content-Type': 'text/plain' },
        });
      }
      return new Response('Not Found', { status: 404 });
    },
  };
}

/**
 * Yeni bir test ortamı oluşturur.
 * env._db ile ham SQLite veritabanına doğrudan erişilebilir (yalnızca test assertions için).
 */
export function createEnv(options = {}) {
  const db = new DatabaseSync(':memory:');
  applyMigrations(db);

  return {
    DB: createDbMock(db),
    HMAC_SECRET: options.hmacSecret ?? 'test-secret-that-is-at-least-32-bytes-long!!',
    WEB_ORIGIN: options.webOrigin,
    ASSETS: createAssetsMock(),
    _db: db,
  };
}

/** Weak HMAC_SECRET — 503 yollarını test etmek için */
export function createEnvNoSecret() {
  const db = new DatabaseSync(':memory:');
  applyMigrations(db);
  return { DB: createDbMock(db), HMAC_SECRET: 'short', ASSETS: createAssetsMock(), _db: db };
}

/** DB eksik env — 503 yollarını test etmek için */
export function createEnvNoDb() {
  return { HMAC_SECRET: 'test-secret-that-is-at-least-32-bytes-long!!', ASSETS: createAssetsMock() };
}
