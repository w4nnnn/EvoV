import { defineConfig, type Plugin } from 'vite';
import react from '@vitejs/plugin-react';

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
  plugins: [react(), ultralightClassicHtmlPlugin()],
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
