import { loadEnv, type Plugin } from 'vite';
import { defineConfig } from 'vitest/config';
import { DEFAULT_API_URL, resolveConfig, type BuildConfig, type BuildMode } from './build/config.ts';
import { buildManifest } from './build/manifest.ts';

function manifestPlugin(config: BuildConfig, mode: BuildMode): Plugin {
  return {
    name: 'linkedinbot-manifest',
    generateBundle() {
      this.emitFile({
        type: 'asset',
        fileName: 'manifest.json',
        source: `${JSON.stringify(buildManifest(config, mode), null, 2)}\n`,
      });
    },
  };
}

export default defineConfig(({ command, mode }) => {
  const test = {
    environment: 'jsdom',
    setupFiles: ['tests/setup.ts'],
    include: ['tests/**/*.test.{ts,tsx}'],
  };

  // Tests do not depend on the developer's .env.
  if (command !== 'build') {
    return { define: { __API_ORIGIN__: JSON.stringify(DEFAULT_API_URL) }, test };
  }

  const buildMode: BuildMode = mode === 'release' ? 'release' : 'dev';
  // Environment variables win over extension/.env.
  const config = resolveConfig(loadEnv(mode, import.meta.dirname, 'EXTENSION_'), buildMode);

  return {
    define: { __API_ORIGIN__: JSON.stringify(config.apiOrigin) },
    plugins: [manifestPlugin(config, buildMode)],
    build: {
      outDir: 'dist',
      emptyOutDir: true,
      sourcemap: false,
      modulePreload: { polyfill: false },
      rollupOptions: { input: 'popup.html' },
    },
  };
});
