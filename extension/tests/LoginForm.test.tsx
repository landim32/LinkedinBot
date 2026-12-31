import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { ERROR_MESSAGES, MESSAGES } from '../src/messages.ts';
import { AuthError, type AuthErrorCode, type AuthResult } from '../src/types/auth.ts';
import { deferred, fakeService, renderApp, session } from './helpers.tsx';

const emailField = () => screen.findByLabelText<HTMLInputElement>(MESSAGES.email);
const passwordField = () => screen.getByLabelText<HTMLInputElement>(MESSAGES.password);

async function type(email: string, password: string) {
  const user = userEvent.setup();
  if (email) await user.type(await emailField(), email);
  if (password) await user.type(passwordField(), password);
  return user;
}

describe('login form', () => {
  it('says that registering is not available, without offering it', async () => {
    renderApp();

    expect(await screen.findByText(MESSAGES.noAccount)).toBeTruthy();
    expect(screen.getAllByRole('button')).toHaveLength(1);
    expect(screen.queryByRole('link')).toBeNull();
  });

  it('points at empty fields, focuses the first and sends nothing', async () => {
    const { service } = renderApp();
    await emailField();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: MESSAGES.signIn }));

    expect(screen.getByText(MESSAGES.emailRequired)).toBeTruthy();
    expect(screen.getByText(MESSAGES.passwordRequired)).toBeTruthy();
    expect(document.activeElement).toBe(await emailField());

    await user.type(await emailField(), 'ana@exemplo.com');
    await user.click(screen.getByRole('button', { name: MESSAGES.signIn }));

    expect(document.activeElement).toBe(passwordField());
    expect(service.login).not.toHaveBeenCalled();
  });

  it('signs in with the keyboard only', async () => {
    const { service } = renderApp();
    await emailField();
    const user = userEvent.setup();

    await user.keyboard('ana@exemplo.com');
    await user.tab();
    await user.keyboard('segredo123{Enter}');

    expect(await screen.findByText('ana@exemplo.com')).toBeTruthy();
    expect(screen.getByText('Ana')).toBeTruthy();
    expect(service.login).toHaveBeenCalledWith('ana@exemplo.com', 'segredo123');
  });

  it('sends one attempt at a time', async () => {
    const service = fakeService();
    const pending = deferred<AuthResult>();
    service.login.mockReturnValue(pending.promise);
    renderApp(service);
    const user = await type('ana@exemplo.com', 'segredo123');

    await user.click(screen.getByRole('button', { name: MESSAGES.signIn }));
    const button = screen.getByRole<HTMLButtonElement>('button', { name: MESSAGES.signingIn });
    expect(button.disabled).toBe(true);
    await user.click(button);
    await user.type(passwordField(), '{Enter}');

    expect(service.login).toHaveBeenCalledTimes(1);
    pending.resolve(session());
    expect(await screen.findByText('Ana')).toBeTruthy();
  });

  it.each(['invalidCredentials', 'tooManyAttempts', 'connection', 'unexpected'] as AuthErrorCode[])(
    'shows the message of %s, keeps the e-mail and clears the password',
    async (code) => {
      const service = fakeService();
      service.login.mockRejectedValue(new AuthError(code));
      renderApp(service);
      const user = await type('ana@exemplo.com', 'segredo123');

      await user.click(screen.getByRole('button', { name: MESSAGES.signIn }));

      expect((await screen.findByRole('alert')).textContent).toBe(ERROR_MESSAGES[code]);
      expect((await emailField()).value).toBe('ana@exemplo.com');
      await waitFor(() => expect(passwordField().value).toBe(''));
    },
  );
});
