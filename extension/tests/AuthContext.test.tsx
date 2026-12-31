import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { ERROR_MESSAGES, MESSAGES } from '../src/messages.ts';
import { UnauthorizedError } from '../src/services/authService.ts';
import { SessionStore } from '../src/services/sessionStore.ts';
import { AuthError, type UserInfo } from '../src/types/auth.ts';
import { ANA, BIA, deferred, fakeService, renderApp, session } from './helpers.tsx';

const store = new SessionStore();
const stored = () => store.load();
const signInButton = () => screen.findByRole('button', { name: MESSAGES.signIn });

async function signIn() {
  const user = userEvent.setup();
  await user.type(await screen.findByLabelText(MESSAGES.email), 'ana@exemplo.com');
  await user.type(screen.getByLabelText(MESSAGES.password), 'segredo123');
  await user.click(screen.getByRole('button', { name: MESSAGES.signIn }));
  return user;
}

describe('opening', () => {
  it('asks to sign in without a stored access, and calls nothing', async () => {
    const { service } = renderApp();

    expect(await signInButton()).toBeTruthy();
    expect(screen.queryByText(MESSAGES.expired)).toBeNull();
    expect(service.getMe).not.toHaveBeenCalled();
  });

  it('erases an access expired by the clock without calling the API', async () => {
    await store.save({ ...session(), expiresAt: '2000-01-01T00:00:00Z' });
    const { service } = renderApp();

    expect(await screen.findByText(MESSAGES.expired)).toBeTruthy();
    expect(await stored()).toBeNull();
    expect(service.getMe).not.toHaveBeenCalled();
  });

  it('confirms the access and updates the account data', async () => {
    await store.save(session());
    const service = fakeService();
    service.getMe.mockResolvedValue({ ...ANA, name: 'Ana Maria' });
    renderApp(service);

    expect(await screen.findByText('Ana Maria')).toBeTruthy();
    expect((await stored())?.user.name).toBe('Ana Maria');
    expect(service.getMe).toHaveBeenCalledWith('token-ana');
  });

  it('erases a refused access and explains', async () => {
    await store.save(session());
    const service = fakeService();
    service.getMe.mockRejectedValue(new UnauthorizedError());
    renderApp(service);

    expect(await screen.findByText(MESSAGES.expired)).toBeTruthy();
    expect(await stored()).toBeNull();
  });

  it.each(['connection', 'unexpected'] as const)('keeps the access on %s and warns', async (code) => {
    await store.save(session());
    const service = fakeService();
    service.getMe.mockRejectedValue(new AuthError(code));
    renderApp(service);

    expect(await screen.findByText(MESSAGES.offline)).toBeTruthy();
    expect(screen.getByText('Ana')).toBeTruthy();
    expect(await stored()).toEqual(session());
  });
});

describe('races', () => {
  it('a late refusal of an old token does not undo a newer login', async () => {
    await store.save(session());
    const service = fakeService();
    const pending = deferred<UserInfo>();
    service.getMe.mockReturnValue(pending.promise);
    renderApp(service);
    await waitFor(() => expect(service.getMe).toHaveBeenCalled());

    await act(() => store.save(session(BIA, 'token-bia')));
    await act(async () => pending.reject(new UnauthorizedError()));

    expect(await screen.findByText('Bia')).toBeTruthy();
    expect((await stored())?.token).toBe('token-bia');
    expect(screen.queryByText(MESSAGES.expired)).toBeNull();
  });

  it('a late answer about an old token does not overwrite the new account', async () => {
    await store.save(session());
    const service = fakeService();
    const pending = deferred<UserInfo>();
    service.getMe.mockReturnValue(pending.promise);
    renderApp(service);
    await waitFor(() => expect(service.getMe).toHaveBeenCalled());

    await act(() => store.save(session(BIA, 'token-bia')));
    await act(async () => pending.resolve(ANA));

    expect(screen.queryByText('Ana')).toBeNull();
    expect((await stored())?.user).toEqual(BIA);
  });
});

describe('sign in and out', () => {
  it('keeps the access after signing in, without the password', async () => {
    renderApp();
    await signIn();

    expect(await screen.findByText('Ana')).toBeTruthy();
    expect(await stored()).toEqual(session());
  });

  it('stays signed out when the access cannot be kept', async () => {
    renderApp();
    const storage = chrome.storage.local as unknown as { setAccessLevel: () => Promise<void> };
    storage.setAccessLevel = () => Promise.reject(new Error('no'));
    await signIn();

    expect((await screen.findByRole('alert')).textContent).toBe(ERROR_MESSAGES.unexpected);
    expect(await stored()).toBeNull();
  });

  it('signs out without the API and leaves nothing behind', async () => {
    await store.save(session());
    const service = fakeService();
    service.getMe.mockRejectedValue(new AuthError('connection'));
    renderApp(service);

    await userEvent.click(await screen.findByRole('button', { name: MESSAGES.signOut }));

    expect(await signInButton()).toBeTruthy();
    expect(await stored()).toBeNull();
    expect(screen.queryByText(ANA.email)).toBeNull();
    expect(screen.queryByText(MESSAGES.expired)).toBeNull();
  });

  it('shows nothing of the previous account after changing accounts', async () => {
    await store.save(session());
    const service = fakeService();
    service.login.mockResolvedValue(session(BIA, 'token-bia'));
    renderApp(service);

    await userEvent.click(await screen.findByRole('button', { name: MESSAGES.signOut }));
    await signIn();

    expect(await screen.findByText('Bia')).toBeTruthy();
    expect(screen.queryByText(ANA.email)).toBeNull();
  });

  it('follows a sign out and a sign in made in another window', async () => {
    await store.save(session());
    renderApp();
    await screen.findByText('Ana');

    await act(() => store.clear());
    expect(await signInButton()).toBeTruthy();

    await act(() => store.save(session(BIA, 'token-bia')));
    expect(await screen.findByText('Bia')).toBeTruthy();
  });
});
