// @vitest-environment node
import { describe, expect, it } from 'vitest';
import { resolveConfig, type BuildEnv, type BuildMode } from '../build/config.ts';

const env = (url?: string, version = '1.2.3'): BuildEnv => ({ EXTENSION_API_URL: url, EXTENSION_VERSION: version });

describe('API address', () => {
  it.each([
    ['https://api.exemplo.com', 'dev', 'https://api.exemplo.com'],
    ['https://api.exemplo.com/', 'release', 'https://api.exemplo.com'],
    ['https://api.exemplo.com:8443', 'release', 'https://api.exemplo.com:8443'],
    ['http://localhost:5223', 'dev', 'http://localhost:5223'],
    ['http://127.0.0.1:8080', 'dev', 'http://127.0.0.1:8080'],
    [undefined, 'dev', 'http://localhost:5223'],
  ] as const)('accepts %s in %s', (url, mode, origin) => {
    expect(resolveConfig(env(url), mode).apiOrigin).toBe(origin);
  });

  it.each([
    ['http://localhost:5223', 'release'],
    ['http://127.0.0.1:8080', 'release'],
    ['http://api.exemplo.com', 'dev'],
    ['http://api.exemplo.com', 'release'],
    [undefined, 'release'],
    ['  ', 'release'],
    ['https://api.exemplo.com/api', 'dev'],
    ['https://api.exemplo.com?a=1', 'dev'],
    ['https://api.exemplo.com#x', 'dev'],
    ['https://user:pass@api.exemplo.com', 'dev'],
    ['https://*.exemplo.com', 'release'],
    ['https://a.com;script-src', 'release'],
    ['ftp://api.exemplo.com', 'dev'],
    ['api.exemplo.com', 'dev'],
  ] as [string | undefined, BuildMode][])('refuses %s in %s, naming the variable', (url, mode) => {
    expect(() => resolveConfig(env(url), mode)).toThrow('EXTENSION_API_URL');
  });
});

describe('version', () => {
  const version = (value: string | undefined, mode: BuildMode = 'dev') =>
    resolveConfig({ EXTENSION_API_URL: 'https://a.com', EXTENSION_VERSION: value }, mode);

  it('has a default only in development', () => {
    expect(version(undefined)).toMatchObject({ version: '0.0.1', versionName: '0.0.1-dev' });
    expect(() => version(undefined, 'release')).toThrow('EXTENSION_VERSION');
  });

  it.each([
    ['0.5.0', '0.5.0', '0.5.0'],
    ['v0.5.0', '0.5.0', '0.5.0'],
    ['1.2.3-beta.4', '1.2.3', '1.2.3-beta.4'],
    ['65535.0.0', '65535.0.0', '65535.0.0'],
  ])('reads %s', (value, numeric, name) => {
    expect(version(value, 'release')).toMatchObject({ version: numeric, versionName: name });
  });

  it.each(['65536.0.0', '0.0.0', '1.2', 'abc', '1.2.3 4'])('refuses %s', (value) => {
    expect(() => version(value)).toThrow('EXTENSION_VERSION');
  });
});
