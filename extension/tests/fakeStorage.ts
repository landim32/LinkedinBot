import { vi } from 'vitest';

type Listener = (changes: Record<string, unknown>, area: string) => void;

/** In-memory stand-in for chrome.storage.local and chrome.storage.onChanged. */
export function installFakeStorage() {
  const data: Record<string, unknown> = {};
  const listeners = new Set<Listener>();
  const calls: string[] = [];
  const emit = (key: string) => listeners.forEach((listener) => listener({ [key]: {} }, 'local'));

  const local = {
    get: vi.fn(async (key: string) => (key in data ? { [key]: structuredClone(data[key]) } : {})),
    set: vi.fn(async (items: Record<string, unknown>) => {
      calls.push('set');
      for (const [key, value] of Object.entries(items)) {
        data[key] = structuredClone(value);
        emit(key);
      }
    }),
    remove: vi.fn(async (key: string) => {
      calls.push('remove');
      if (key in data) {
        delete data[key];
        emit(key);
      }
    }),
    setAccessLevel: vi.fn(async (options: { accessLevel: string }) => {
      calls.push(`setAccessLevel:${options.accessLevel}`);
    }),
  };

  const onChanged = {
    addListener: (listener: Listener) => listeners.add(listener),
    removeListener: (listener: Listener) => listeners.delete(listener),
  };

  const fake = { data, calls, local, listeners };
  vi.stubGlobal('chrome', { storage: { local, onChanged } });
  return fake;
}
