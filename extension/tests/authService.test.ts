import { describe, expect, it, vi } from 'vitest';
import { AuthService, UnauthorizedError } from '../src/services/authService.ts';
import { AuthError, type AuthErrorCode } from '../src/types/auth.ts';

const BASE = 'http://localhost:5223';
const USER = { userId: 1, name: 'Ana', email: 'ana@exemplo.com' };
const RESULT = { token: 'secret-token', expiresAt: '2099-01-01T00:00:00Z', user: USER };
// Made up on each run. The spaces check that the password is sent exactly as typed.
const PASSWORD = ` ${crypto.randomUUID()} `;

const service = new AuthService(BASE);

function answer(status: number, body?: unknown) {
  const fetchMock = vi.fn(async () => new Response(body === undefined ? null : JSON.stringify(body), { status }));
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

async function failure(call: Promise<unknown>) {
  const error = await call.then(
    () => null,
    (reason: unknown) => reason,
  );
  expect(error).toBeInstanceOf(AuthError);
  return error as AuthError;
}

describe('login', () => {
  it('returns the access and calls the API safely', async () => {
    const fetchMock = answer(200, RESULT);

    await expect(service.login('  ana@exemplo.com  ', PASSWORD)).resolves.toEqual(RESULT);

    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe(`${BASE}/api/auth/login`);
    expect(init).toMatchObject({ method: 'POST', credentials: 'omit', redirect: 'error', cache: 'no-store' });
    expect(JSON.parse(init.body as string)).toEqual({ email: 'ana@exemplo.com', password: PASSWORD });
  });

  it.each([
    [401, { message: 'API text' }, 'invalidCredentials'],
    [429, undefined, 'tooManyAttempts'],
    [500, { message: 'API text' }, 'unexpected'],
    [400, {}, 'unexpected'],
    [200, { token: '' }, 'unexpected'],
    [200, undefined, 'unexpected'],
  ] as [number, unknown, AuthErrorCode][])('turns %s %j into %s', async (status, body, code) => {
    answer(status, body);

    const error = await failure(service.login('ana@exemplo.com', PASSWORD));

    expect(error.code).toBe(code);
    const shown = `${error.message} ${error.stack}`;
    for (const hidden of [PASSWORD.trim(), RESULT.token, 'API text']) expect(shown).not.toContain(hidden);
  });

  it('reports a network failure or a redirect as connection', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => Promise.reject(new TypeError('Failed to fetch'))));

    expect((await failure(service.login('a@a.com', PASSWORD))).code).toBe('connection');
  });

  it('gives up after 15 seconds', async () => {
    vi.useFakeTimers();
    vi.stubGlobal(
      'fetch',
      vi.fn(
        (_url: string, init: RequestInit) =>
          new Promise((_resolve, reject) => init.signal?.addEventListener('abort', () => reject(new Error('abort')))),
      ),
    );

    const pending = failure(service.login('a@a.com', PASSWORD));
    await vi.advanceTimersByTimeAsync(14_999);
    expect(vi.getTimerCount()).toBe(1);
    await vi.advanceTimersByTimeAsync(1);

    expect((await pending).code).toBe('connection');
  });
});

describe('getMe', () => {
  it('sends the token only in the Authorization header', async () => {
    const fetchMock = answer(200, USER);

    await expect(service.getMe('secret-token')).resolves.toEqual(USER);

    const [url, init] = fetchMock.mock.calls[0] as unknown as [string, RequestInit];
    expect(url).toBe(`${BASE}/api/auth/me`);
    expect(init.headers).toMatchObject({ Authorization: 'Bearer secret-token' });
    expect(init).toMatchObject({ credentials: 'omit', redirect: 'error', cache: 'no-store' });
  });

  it('tells a refused token apart from other failures', async () => {
    answer(401);
    await expect(service.getMe('t')).rejects.toBeInstanceOf(UnauthorizedError);

    answer(503);
    expect((await failure(service.getMe('t'))).code).toBe('unexpected');
  });
});
