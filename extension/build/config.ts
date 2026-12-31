export type BuildMode = 'dev' | 'release';

export interface BuildConfig {
  /** Origin of the API (scheme, host and port), without a trailing slash. */
  apiOrigin: string;
  /** Manifest "version": three integers. */
  version: string;
  /** Manifest "version_name": the full version. */
  versionName: string;
}

export type BuildEnv = Record<string, string | undefined>;

export const DEFAULT_API_URL = 'http://localhost:5223';
export const DEFAULT_VERSION = '0.0.1-dev';

const LOCAL_HOSTS = ['localhost', '127.0.0.1'];
// The host goes into host_permissions and the CSP: no wildcards, separators or other surprises.
const HOST_PATTERN = /^[a-z0-9.-]+$/;
const VERSION_PATTERN = /^v?((\d+)\.(\d+)\.(\d+)(?:[-+][0-9A-Za-z.+-]*)?)$/;
const MAX_VERSION_PART = 65535;

export function resolveConfig(env: BuildEnv, mode: BuildMode): BuildConfig {
  return { apiOrigin: resolveApiOrigin(env.EXTENSION_API_URL, mode), ...resolveVersion(env.EXTENSION_VERSION, mode) };
}

function resolveApiOrigin(value: string | undefined, mode: BuildMode): string {
  const raw = value?.trim() ?? '';
  if (!raw && mode === 'release') throw new Error('EXTENSION_API_URL é obrigatória no pacote para usuários.');

  const text = raw || DEFAULT_API_URL;
  const url = parseUrl(text);
  if (!url || (url.protocol !== 'https:' && url.protocol !== 'http:')) {
    throw new Error('EXTENSION_API_URL deve ser um endereço http ou https válido.');
  }
  if (url.username || url.password || url.pathname !== '/' || text.includes('?') || text.includes('#')) {
    throw new Error('EXTENSION_API_URL deve ter só a origem: sem caminho, parâmetros, usuário ou senha.');
  }
  if (!HOST_PATTERN.test(url.hostname)) {
    throw new Error('EXTENSION_API_URL tem um nome de servidor inválido.');
  }
  if (url.protocol === 'http:' && (mode === 'release' || !LOCAL_HOSTS.includes(url.hostname))) {
    throw new Error('EXTENSION_API_URL deve usar https (http só com localhost, em desenvolvimento).');
  }
  return url.origin;
}

function parseUrl(text: string): URL | null {
  try {
    return new URL(text);
  } catch {
    return null;
  }
}

function resolveVersion(value: string | undefined, mode: BuildMode): Pick<BuildConfig, 'version' | 'versionName'> {
  const raw = value?.trim() ?? '';
  if (!raw && mode === 'release') throw new Error('EXTENSION_VERSION é obrigatória no pacote para usuários.');

  const match = VERSION_PATTERN.exec(raw || DEFAULT_VERSION);
  const parts = match?.slice(2, 5).map(Number) ?? [];
  if (!match || parts.some((part) => part > MAX_VERSION_PART) || parts.every((part) => part === 0)) {
    throw new Error('EXTENSION_VERSION deve ser como 1.2.3, com números até 65535 e não todos zero.');
  }
  return { version: parts.join('.'), versionName: match[1] ?? '' };
}
