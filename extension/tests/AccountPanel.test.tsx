import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { MESSAGES } from '../src/messages.ts';
import { SessionStore } from '../src/services/sessionStore.ts';
import { AuthError } from '../src/types/auth.ts';
import { fakeService, renderApp, session } from './helpers.tsx';

const store = new SessionStore();

describe('account panel', () => {
  it('shows the account and leaves with the keyboard', async () => {
    await store.save(session());
    renderApp();
    const user = userEvent.setup();

    expect(await screen.findByText('Ana')).toBeTruthy();
    expect(screen.getByText('ana@exemplo.com')).toBeTruthy();
    expect(screen.queryByText(MESSAGES.offline)).toBeNull();

    await user.tab();
    expect(document.activeElement).toBe(screen.getByRole('button', { name: MESSAGES.signOut }));
    await user.keyboard('{Enter}');

    expect(await screen.findByLabelText(MESSAGES.email)).toBeTruthy();
  });

  it('warns when the API did not answer', async () => {
    await store.save(session());
    const service = fakeService();
    service.getMe.mockRejectedValue(new AuthError('connection'));
    renderApp(service);

    expect(await screen.findByText(MESSAGES.offline)).toBeTruthy();
  });
});
