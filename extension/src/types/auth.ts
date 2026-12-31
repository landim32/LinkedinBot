/** Types of the login, plus the checks of everything that comes from outside (API and storage). */

export interface UserInfo {
  userId: number;
  name: string;
  email: string;
}

/** Response of POST api/auth/login. */
export interface AuthResult {
  token: string;
  /** ISO 8601, UTC. */
  expiresAt: string;
  user: UserInfo;
}

/** What the extension keeps in chrome.storage.local. It never holds the password. */
export type StoredSession = AuthResult;

export type AuthState =
  | { status: 'loading' }
  | { status: 'signedOut'; notice?: 'expired' }
  | { status: 'signedIn'; user: UserInfo; offline: boolean };

export type AuthErrorCode = 'invalidCredentials' | 'tooManyAttempts' | 'connection' | 'unexpected';

/** A failed call. It carries only the code: never the API text, the password or the token. */
export class AuthError extends Error {
  readonly code: AuthErrorCode;

  constructor(code: AuthErrorCode) {
    super(code);
    this.name = 'AuthError';
    this.code = code;
  }
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

export function parseUserInfo(value: unknown): UserInfo | null {
  if (!isRecord(value)) return null;
  const { userId, name, email } = value;
  if (typeof userId !== 'number' || !Number.isInteger(userId) || userId <= 0) return null;
  if (typeof name !== 'string' || typeof email !== 'string' || !email) return null;
  return { userId, name, email };
}

export function parseAuthResult(value: unknown): AuthResult | null {
  if (!isRecord(value)) return null;
  const { token, expiresAt } = value;
  const user = parseUserInfo(value.user);
  if (typeof token !== 'string' || !token || !user) return null;
  if (typeof expiresAt !== 'string' || Number.isNaN(Date.parse(expiresAt))) return null;
  return { token, expiresAt, user };
}

export const parseStoredSession: (value: unknown) => StoredSession | null = parseAuthResult;
