import { render } from '@testing-library/react';
import { vi } from 'vitest';
import { App } from '../src/App.tsx';
import { AuthProvider } from '../src/contexts/AuthContext.tsx';
import type { AuthService } from '../src/services/authService.ts';
import type { AuthResult, UserInfo } from '../src/types/auth.ts';

export const ANA: UserInfo = { userId: 1, name: 'Ana', email: 'ana@exemplo.com' };
export const BIA: UserInfo = { userId: 2, name: 'Bia', email: 'bia@exemplo.com' };

export const session = (user: UserInfo = ANA, token = 'token-ana'): AuthResult => ({
  token,
  expiresAt: '2099-01-01T00:00:00Z',
  user,
});

export function fakeService() {
  return {
    login: vi.fn<AuthService['login']>(async () => session()),
    getMe: vi.fn<AuthService['getMe']>(async () => ANA),
  };
}

export function renderApp(service = fakeService()) {
  const view = render(
    <AuthProvider service={service as unknown as AuthService}>
      <App />
    </AuthProvider>,
  );
  return { service, view };
}

/** A promise the test resolves or rejects when it wants. */
export function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason: unknown) => void;
  const promise = new Promise<T>((done, fail) => {
    resolve = done;
    reject = fail;
  });
  return { promise, resolve, reject };
}
