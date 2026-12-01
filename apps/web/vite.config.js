import { defineConfig } from 'vite';
import { resolve } from 'path';
import { statSync, createReadStream, readdirSync, mkdirSync, copyFileSync } from 'fs';

const root = new URL('.', import.meta.url).pathname.replace(/\/$/, '');
const unityBuild = resolve(root, 'unity', 'WebGL', 'Build');
// Yerel web arayüzünü production Pairing API ile test ederken tarayıcı CORS'a
// takılmasın diye Vite isteği sunucu tarafında proxy'ler. Varsayılan, yerel API'dir.
const pairingApiProxyTarget = process.env.VITE_PROXY_API_BASE_URL ?? 'http://localhost:8787';

function copyDir(src, dest) {
  mkdirSync(dest, { recursive: true });
  for (const ent of readdirSync(src, { withFileTypes: true })) {
    const s = resolve(src, ent.name), d = resolve(dest, ent.name);
    ent.isDirectory() ? copyDir(s, d) : copyFileSync(s, d);
  }
}

export default defineConfig({
  base: './',
  server: {
    proxy: {
      '/v1': {
        target: pairingApiProxyTarget,
        changeOrigin: true,
        // Geliştirme isteği Vite tarafından sunucu tarafında üretildiğinden,
        // Worker'a izin verilen web origin'i gönderilir. Tarayıcı yine yalnız
        // kendi yerel Vite sunucusuyla konuşur.
        headers: { origin: 'https://aykuttakkus.github.io' },
      },
    },
  },
  plugins: [{
    name: 'unity-static',
    configureServer(server) {
      server.middlewares.use('/unity/WebGL/Build', (req, res, next) => {
        try {
          const rel = decodeURIComponent((req.url ?? '/').split('?')[0]).replace(/^\//, '');
          const file = resolve(unityBuild, rel);
          if (file.startsWith(`${unityBuild}/`) && statSync(file).isFile()) {
            if (file.endsWith('.wasm')) res.setHeader('Content-Type', 'application/wasm');
            createReadStream(file).pipe(res);
            return;
          }
        } catch {}
        next();
      });
    },
    closeBundle() {
      copyDir(unityBuild, resolve(root, 'dist', 'unity', 'WebGL', 'Build'));
    }
  }]
});
