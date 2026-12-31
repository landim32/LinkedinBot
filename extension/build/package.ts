import { mkdir, readdir, readFile, rm, writeFile } from 'node:fs/promises';
import { join, relative, resolve, sep } from 'node:path';
import { pathToFileURL } from 'node:url';
import { zipSync } from 'fflate';
import { build, loadEnv } from 'vite';
import { resolveConfig, type BuildEnv, type BuildMode } from './config.ts';

const ROOT_FILES = ['manifest.json', 'popup.html'];
const ASSET_PATTERN = /^assets\/[\w.-]+\.(js|css|svg|png|woff2)$/;

export function zipName(versionName: string, mode: BuildMode): string {
  const suffix = mode === 'dev' && !versionName.endsWith('-dev') ? '-dev' : '';
  return `linkedinbot-extension-${versionName}${suffix}.zip`;
}

/** Zips the build, refusing anything that does not belong in it (no source maps, tests or .env). */
export function createZip(files: Record<string, Uint8Array>): Uint8Array {
  const names = Object.keys(files);
  const missing = ROOT_FILES.filter((name) => !names.includes(name));
  if (missing.length) throw new Error(`Faltam arquivos no build: ${missing.join(', ')}.`);

  const unexpected = names.filter(
    (name) => !ROOT_FILES.includes(name) && (!ASSET_PATTERN.test(name) || name.includes('.test.')),
  );
  if (unexpected.length) throw new Error(`Arquivos que não podem ir no pacote: ${unexpected.join(', ')}.`);

  return zipSync(files);
}

export async function readFiles(directory: string): Promise<Record<string, Uint8Array>> {
  const entries = await readdir(directory, { recursive: true, withFileTypes: true });
  const files: Record<string, Uint8Array> = {};
  for (const entry of entries.filter((item) => !item.isDirectory())) {
    const path = join(entry.parentPath, entry.name);
    files[relative(directory, path).split(sep).join('/')] = await readFile(path);
  }
  return files;
}

interface PackageOptions {
  mode: BuildMode;
  env: BuildEnv;
  distDir: string;
  outDir: string;
  runBuild: () => Promise<unknown>;
}

export async function packageExtension({ mode, env, distDir, outDir, runBuild }: PackageOptions): Promise<string> {
  // Refuses a bad address or version before building anything.
  const { versionName } = resolveConfig(env, mode);
  const target = join(outDir, zipName(versionName, mode));
  await rm(target, { force: true });

  await rm(distDir, { recursive: true, force: true });
  await runBuild();

  const zip = createZip(await readFiles(distDir));
  await mkdir(outDir, { recursive: true });
  await writeFile(target, zip);
  return target;
}

async function main(): Promise<void> {
  const mode: BuildMode = process.argv[2] === 'release' ? 'release' : 'dev';
  const root = resolve(import.meta.dirname, '..');
  const target = await packageExtension({
    mode,
    env: loadEnv(mode, root, 'EXTENSION_'),
    distDir: join(root, 'dist'),
    outDir: join(root, 'artifacts'),
    runBuild: () => build({ root, mode, configFile: join(root, 'vite.config.ts') }),
  });
  process.stdout.write(`Pacote gerado: ${target}\n`);
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) {
  main().catch((error: unknown) => {
    process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
    process.exitCode = 1;
  });
}
