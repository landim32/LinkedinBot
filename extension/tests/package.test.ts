// @vitest-environment node
import { existsSync } from 'node:fs';
import { mkdir, mkdtemp, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { unzipSync } from 'fflate';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createZip, packageExtension, zipName } from '../build/package.ts';

const file = new TextEncoder().encode('x');
const BUILD = { 'manifest.json': file, 'popup.html': file, 'assets/popup-abc.js': file, 'assets/popup-abc.css': file };
const ENV = { EXTENSION_API_URL: 'https://api.exemplo.com', EXTENSION_VERSION: 'v0.5.0' };

let directory: string;

beforeEach(async () => {
  directory = await mkdtemp(join(tmpdir(), 'extension-package-'));
});

afterEach(async () => {
  await rm(directory, { recursive: true, force: true });
});

const fakeBuild = (files: Record<string, Uint8Array>) =>
  vi.fn(async () => {
    for (const [name, content] of Object.entries(files)) {
      const path = join(directory, 'dist', name);
      await mkdir(join(path, '..'), { recursive: true });
      await writeFile(path, content);
    }
  });

const run = (runBuild: () => Promise<unknown>, env: Record<string, string> = ENV) =>
  packageExtension({
    mode: 'release',
    env,
    distDir: join(directory, 'dist'),
    outDir: join(directory, 'artifacts'),
    runBuild,
  });

describe('package', () => {
  it('zips exactly the build, with the manifest at the root', async () => {
    const target = await run(fakeBuild(BUILD));

    expect(target.endsWith('linkedinbot-extension-0.5.0.zip')).toBe(true);
    expect(Object.keys(unzipSync(await readFile(target))).sort()).toEqual(Object.keys(BUILD).sort());
  });

  it.each(['assets/popup-abc.js.map', '.env', 'assets/a.test.js', 'tests/a.js'])('refuses %s', async (name) => {
    await expect(run(fakeBuild({ ...BUILD, [name]: file }))).rejects.toThrow(name);

    expect(existsSync(join(directory, 'artifacts'))).toBe(false);
  });

  it('refuses a build without the manifest', () => {
    expect(() => createZip({ 'popup.html': file })).toThrow('manifest.json');
  });

  it('builds and writes nothing when the configuration is invalid', async () => {
    const runBuild = fakeBuild(BUILD);

    await expect(run(runBuild, { EXTENSION_VERSION: '0.5.0' })).rejects.toThrow('EXTENSION_API_URL');

    expect(runBuild).not.toHaveBeenCalled();
    expect(await readdir(directory)).toEqual([]);
  });

  it('names the zip by mode', () => {
    expect(zipName('0.5.0', 'release')).toBe('linkedinbot-extension-0.5.0.zip');
    expect(zipName('0.5.0', 'dev')).toBe('linkedinbot-extension-0.5.0-dev.zip');
    expect(zipName('0.0.1-dev', 'dev')).toBe('linkedinbot-extension-0.0.1-dev.zip');
  });
});
