import { beforeEach, describe, expect, it, vi } from 'vitest';
import { SessionStore } from '../src/services/sessionStore.ts';
import { installFakeStorage } from './fakeStorage.ts';

const SESSION = {
  token: 'token-1',
  expiresAt: '2099-01-01T00:00:00Z',
  user: { userId: 1, name: 'Ana', email: 'ana@exemplo.com' },
};

const store = new SessionStore();
let storage: ReturnType<typeof installFakeStorage>;

beforeEach(() => {
  storage = installFakeStorage();
});

describe('save', () => {
  it('closes the storage to content scripts before writing', async () => {
    await store.save(SESSION);

    expect(storage.calls).toEqual(['setAccessLevel:TRUSTED_CONTEXTS', 'set']);
    expect(await store.load()).toEqual(SESSION);
  });

  it('writes nothing when the restriction fails', async () => {
    storage.local.setAccessLevel.mockRejectedValueOnce(new Error('no'));

    await expect(store.save(SESSION)).rejects.toThrow();

    expect(storage.data).toEqual({});
  });

  it('writes nothing when the restriction does not exist', async () => {
    Reflect.deleteProperty(storage.local, 'setAccessLevel');

    await expect(store.save(SESSION)).rejects.toThrow();

    expect(storage.data).toEqual({});
  });

  it('keeps only the known fields, never a password', async () => {
    await store.save({ ...SESSION, password: 'segredo', user: { ...SESSION.user, password: 'segredo' } } as never);

    expect(JSON.stringify(storage.data)).not.toContain('segredo');
  });
});

describe('load and clear', () => {
  it.each([
    ['text', 'lixo'],
    ['no token', { ...SESSION, token: '' }],
    ['bad date', { ...SESSION, expiresAt: 'amanhã' }],
    ['bad user', { ...SESSION, user: { userId: 0, name: 'x', email: 'x' } }],
  ])('erases invalid data (%s)', async (_label, value) => {
    storage.data.session = value;

    expect(await store.load()).toBeNull();
    expect(storage.data).toEqual({});
  });

  it('clearIf only erases the refused token', async () => {
    await store.save(SESSION);

    await store.clearIf('old-token');
    expect(await store.load()).toEqual(SESSION);

    await store.clearIf(SESSION.token);
    expect(storage.data).toEqual({});
  });

  it('tells the listener about changes until unsubscribed', async () => {
    const listener = vi.fn();
    const unsubscribe = store.subscribe(listener);

    await store.save(SESSION);
    await store.clear();
    expect(listener).toHaveBeenCalledTimes(2);

    unsubscribe();
    await store.save(SESSION);
    expect(listener).toHaveBeenCalledTimes(2);
  });
});
