import { parseStoredSession, type StoredSession } from '../types/auth.ts';

const KEY = 'session';

/** The only place that uses chrome.storage (constitution, Principle VI). */
export class SessionStore {
  /** Reads the stored access; anything unreadable is erased. */
  async load(): Promise<StoredSession | null> {
    const stored: unknown = (await chrome.storage.local.get(KEY))[KEY];
    if (stored === undefined) return null;
    const session = parseStoredSession(stored);
    if (!session) await this.clear();
    return session;
  }

  async save(session: StoredSession): Promise<void> {
    // Closes the storage to content scripts BEFORE writing: if this fails, nothing is written.
    await chrome.storage.local.setAccessLevel({ accessLevel: 'TRUSTED_CONTEXTS' });
    const { token, expiresAt, user } = session;
    await chrome.storage.local.set({
      [KEY]: { token, expiresAt, user: { userId: user.userId, name: user.name, email: user.email } },
    });
  }

  async clear(): Promise<void> {
    await chrome.storage.local.remove(KEY);
  }

  /** Erases only if the stored token is still the given one: a late answer must not undo a newer login. */
  async clearIf(token: string): Promise<void> {
    const session = await this.load();
    if (session?.token === token) await this.clear();
  }

  /** Calls the listener when the stored access changes, in this window or another. */
  subscribe(listener: () => void): () => void {
    const onChanged = (changes: Record<string, chrome.storage.StorageChange>, area: string) => {
      if (area === 'local' && KEY in changes) listener();
    };
    chrome.storage.onChanged.addListener(onChanged);
    return () => chrome.storage.onChanged.removeListener(onChanged);
  }
}

export const sessionStore = new SessionStore();
