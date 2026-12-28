import { defineConfig } from 'vite';
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';

// Serve the original stylesheet so DevTools can show its source lines.
function inspectableStyles() {
  const css = readFileSync(new URL('./src/styles.css', import.meta.url), 'utf8');
  const name = `assets/styles-${createHash('sha256').update(css).digest('hex').slice(0, 8)}.css`;
  return {
    name: 'inspectable-styles',
    apply: 'build',
    enforce: 'pre',
    transform(code, id) {
      if (id.endsWith('/src/main.jsx')) {
        return code.replace("import './styles.css';", '');
      }
    },
    generateBundle() { this.emitFile({ type: 'asset', fileName: name, source: css }); },
    transformIndexHtml() {
      return [{ tag: 'link', attrs: { rel: 'stylesheet', href: `/${name}` }, injectTo: 'head' }];
    },
  };
}

export default defineConfig({
  css: { devSourcemap: true },
  plugins: [inspectableStyles()],
  server: {
    proxy: {
      '/api': {
        target: process.env.API_PROXY_TARGET || 'http://localhost:5080',
        changeOrigin: true,
      },
    },
  },
});
