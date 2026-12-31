import { AuthError, parseAuthResult, parseUserInfo, type AuthResult, type UserInfo } from '../types/auth.ts';

export const REQUEST_TIMEOUT_MS = 15_000;

/** The API refused the token (401 on an authenticated call). */
export class UnauthorizedError extends Error {
  constructor() {
    super('unauthorized');
    this.name = 'UnauthorizedError';
  }
}

interface ApiResponse {
  status: number;
  /** Parsed body of a 200; null otherwise or when it is not JSON. */
  body: unknown;
}

export class AuthService {
  private readonly baseUrl: string;

  constructor(baseUrl: string) {
    this.baseUrl = baseUrl;
  }

  async login(email: string, password: string): Promise<AuthResult> {
    const { status, body } = await this.request('/api/auth/login', {
      method: 'POST',
      headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
      body: JSON.stringify({ email: email.trim(), password }),
    });
    if (status === 401) throw new AuthError('invalidCredentials');
    if (status === 429) throw new AuthError('tooManyAttempts');
    const result = status === 200 ? parseAuthResult(body) : null;
    if (!result) throw new AuthError('unexpected');
    return result;
  }

  /** The token comes as a parameter: only sessionStore reads it (constitution, Principle VI). */
  async getMe(token: string): Promise<UserInfo> {
    const { status, body } = await this.request('/api/auth/me', {
      method: 'GET',
      headers: { Accept: 'application/json', Authorization: `Bearer ${token}` },
    });
    if (status === 401) throw new UnauthorizedError();
    const user = status === 200 ? parseUserInfo(body) : null;
    if (!user) throw new AuthError('unexpected');
    return user;
  }

  private async request(path: string, init: RequestInit): Promise<ApiResponse> {
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS);
    try {
      const response = await fetch(`${this.baseUrl}${path}`, {
        ...init,
        cache: 'no-store',
        credentials: 'omit',
        // A redirect would send the password or the token somewhere else.
        redirect: 'error',
        signal: controller.signal,
      });
      return { status: response.status, body: response.status === 200 ? await this.readBody(response, controller) : null };
    } catch {
      throw new AuthError('connection');
    } finally {
      clearTimeout(timer);
    }
  }

  private async readBody(response: Response, controller: AbortController): Promise<unknown> {
    try {
      return await response.json();
    } catch (error) {
      if (controller.signal.aborted) throw error;
      return null;
    }
  }
}

export const authService = new AuthService(__API_ORIGIN__);
