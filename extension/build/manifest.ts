import type { BuildConfig, BuildMode } from './config.ts';

export function buildManifest(config: BuildConfig, mode: BuildMode) {
  return {
    manifest_version: 3,
    name: mode === 'dev' ? 'LinkedinBot (dev)' : 'LinkedinBot',
    description: 'Conecte-se à sua conta do LinkedinBot.',
    version: config.version,
    version_name: config.versionName,
    // Oldest tested version where storage.local can be closed to content scripts (research R2).
    minimum_chrome_version: '140',
    action: { default_popup: 'popup.html', default_title: 'LinkedinBot' },
    permissions: ['storage'],
    host_permissions: [`${config.apiOrigin}/*`],
    content_security_policy: {
      extension_pages:
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; object-src 'none'; " +
        `base-uri 'none'; form-action 'none'; connect-src ${config.apiOrigin}`,
    },
  };
}
