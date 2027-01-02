import fs from 'node:fs';
import path from 'node:path';
import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';

const SHARED_INVENTORY_ICONS_DIR = path.resolve(__dirname, '../src/EvoV/Inventory/icons');

function listInventoryIconNames(): string[] {
  return fs
    .readdirSync(SHARED_INVENTORY_ICONS_DIR)
    .filter((f) => f.endsWith('.png') && f !== 'cursor.png')
    .map((f) => f.slice(0, -4))
    .sort();
}

// Serve & copy inventory PNG icons from the single source of truth in src/EvoV/Inventory/icons
// so we do not store 72 duplicate binary PNGs in ui/public/icons/inventory.
function sharedInventoryIconsPlugin(): Plugin {
  return {
    name: 'shared-inventory-icons',
    configureServer(server) {
      server.middlewares.use('/icons/inventory', (req, res, next) => {
        const rel = decodeURIComponent((req.url ?? '').split('?')[0]).replace(/^\/+/, '');
        if (!rel || rel.includes('..') || !rel.endsWith('.png')) return next();
        const filePath = path.join(SHARED_INVENTORY_ICONS_DIR, rel);
        if (!fs.existsSync(filePath)) return next();
        res.setHeader('Content-Type', 'image/png');
        fs.createReadStream(filePath).pipe(res);
      });
    },
    writeBundle(options) {
      const outDir = options.dir ?? path.resolve(__dirname, 'dist');
      const targetDir = path.join(outDir, 'icons', 'inventory');
      fs.mkdirSync(targetDir, { recursive: true });
      for (const entry of fs.readdirSync(SHARED_INVENTORY_ICONS_DIR)) {
        if (entry.endsWith('.png')) {
          fs.copyFileSync(
            path.join(SHARED_INVENTORY_ICONS_DIR, entry),
            path.join(targetDir, entry),
          );
        }
      }
    },
  };
}

// Ultralight 1.4.0 WebKit blocks ES module <script type="module" crossorigin> under file:///
// in offline release mode. Keep standard ESM + HMR in `npm run dev`, and emit classic IIFE
// scripts without `type="module"` or `crossorigin` in `npm run build`.
function ultralightClassicHtmlPlugin(): Plugin {
  return {
    name: 'ultralight-classic-html',
    apply: 'build',
    enforce: 'post',
    transformIndexHtml(html) {
      return html
        .replace(/<script\s+type="module"\s+crossorigin\s+src="([^"]+)"><\/script>/g, '<script defer src="$1"></script>')
        .replace(/\s+crossorigin/g, '');
    },
  };
}

export default defineConfig(({ command }) => ({
  base: command === 'build' ? './' : '/',
  define: {
    __EVOV_INVENTORY_ICONS__: JSON.stringify(listInventoryIconNames()),
  },
  plugins: [react(), sharedInventoryIconsPlugin(), ultralightClassicHtmlPlugin()],
  server: {
    host: '127.0.0.1',
    port: 5173,
    strictPort: true,
  },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
    cssCodeSplit: false,
    rollupOptions: {
      output: {
        format: 'iife',
        inlineDynamicImports: true,
        entryFileNames: 'assets/evov-hud-[hash].js',
        assetFileNames: 'assets/evov-hud-[hash].[ext]',
      },
    },
  },
}));
