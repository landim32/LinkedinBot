import { createContext, useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { authService, UnauthorizedError, type AuthService } from '../services/authService.ts';
import { sessionStore, type SessionStore } from '../services/sessionStore.ts';
import { AuthError, type AuthErrorCode, type AuthState, type StoredSession, type UserInfo } from '../types/auth.ts';

export interface AuthContextValue {
  state: AuthState;
  /** A login is in progress. */
  loading: boolean;
  error: AuthErrorCode | null;
  login: (email: string, password: string) => Promise<void>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

interface AuthProviderProps {
  children: ReactNode;
  service?: AuthService;
  store?: SessionStore;
}

const signedIn = (user: UserInfo, offline = false): AuthState => ({ status: 'signedIn', user, offline });

const sameUser = (a: UserInfo, b: UserInfo) => a.userId === b.userId && a.name === b.name && a.email === b.email;

const isExpired = (session: StoredSession) => Date.parse(session.expiresAt) <= Date.now();

export function AuthProvider({ children, service = authService, store = sessionStore }: AuthProviderProps) {
  const [state, setState] = useState<AuthState>({ status: 'loading' });
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<AuthErrorCode | null>(null);
  const loggingIn = useRef(false);

  // Opening the popup: the clock first, then the API.
  useEffect(() => {
    let active = true;
    const apply = (next: AuthState) => {
      if (active) setState(next);
    };

    /** Another window may have changed the access while the API was answering. */
    const applyIfSame = async (token: string, next: AuthState) => {
      const current = await store.load();
      if (current?.token === token) apply(next);
      else apply(current ? signedIn(current.user) : { status: 'signedOut' });
    };

    const expire = async (token: string) => {
      await store.clearIf(token);
      const current = await store.load();
      apply(current ? signedIn(current.user) : { status: 'signedOut', notice: 'expired' });
    };

    const open = async () => {
      const session = await store.load();
      if (!session) return apply({ status: 'signedOut' });
      if (isExpired(session)) return expire(session.token);

      try {
        const user = await service.getMe(session.token);
        const current = await store.load();
        if (current?.token === session.token && !sameUser(current.user, user)) {
          // Failing to refresh the name does not end the session.
          await store.save({ ...current, user }).catch(() => undefined);
        }
        await applyIfSame(session.token, signedIn(user));
      } catch (failure) {
        if (failure instanceof UnauthorizedError) await expire(session.token);
        else await applyIfSame(session.token, signedIn(session.user, true));
      }
    };

    open().catch(() => apply({ status: 'signedOut' }));
    return () => {
      active = false;
    };
  }, [service, store]);

  // Login or logout in another window.
  useEffect(() => {
    let latest = 0;
    return store.subscribe(() => {
      const mine = ++latest;
      store
        .load()
        .then((session) => {
          if (mine !== latest) return;
          setState((previous) => {
            if (!session) return previous.status === 'signedOut' ? previous : { status: 'signedOut' };
            const offline =
              previous.status === 'signedIn' && previous.user.userId === session.user.userId && previous.offline;
            return signedIn(session.user, offline);
          });
        })
        .catch(() => undefined);
    });
  }, [store]);

  const login = useCallback(
    async (email: string, password: string) => {
      if (loggingIn.current) return;
      loggingIn.current = true;
      setLoading(true);
      setError(null);
      try {
        const result = await service.login(email, password);
        await store.save(result);
        setState(signedIn(result.user));
      } catch (failure) {
        setError(failure instanceof AuthError ? failure.code : 'unexpected');
      } finally {
        loggingIn.current = false;
        setLoading(false);
      }
    },
    [service, store],
  );

  // No call to the API: leaving works offline.
  const logout = useCallback(async () => {
    setError(null);
    try {
      await store.clear();
      setState({ status: 'signedOut' });
    } catch {
      setError('unexpected');
    }
  }, [store]);

  const value = useMemo(() => ({ state, loading, error, login, logout }), [state, loading, error, login, logout]);

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export default AuthContext;
