// @vitest-environment node
import { describe, expect, it } from 'vitest';
import { buildManifest } from '../build/manifest.ts';

const config = { apiOrigin: 'https://api.exemplo.com', version: '1.2.3', versionName: '1.2.3' };

describe('manifest', () => {
  const manifest = buildManifest(config, 'release');

  it('asks only for storage and the API', () => {
    expect(manifest.permissions).toEqual(['storage']);
    expect(manifest.host_permissions).toEqual(['https://api.exemplo.com/*']);
    expect(manifest).not.toHaveProperty('background');
    expect(manifest).not.toHaveProperty('content_scripts');
    expect(JSON.stringify(manifest)).not.toContain('<all_urls>');
  });

  it('only lets the popup connect to the API', () => {
    expect(manifest.content_security_policy.extension_pages).toBe(
      "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; object-src 'none'; " +
        "base-uri 'none'; form-action 'none'; connect-src https://api.exemplo.com",
    );
  });

  it('is MV3 for Chrome 140 or newer', () => {
    expect(manifest.manifest_version).toBe(3);
    expect(manifest.minimum_chrome_version).toBe('140');
  });

  it('marks the development build', () => {
    expect(manifest.name).toBe('LinkedinBot');
    expect(buildManifest(config, 'dev').name).toBe('LinkedinBot (dev)');
  });
});
