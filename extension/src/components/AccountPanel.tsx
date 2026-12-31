import { useAuth } from '../hooks/useAuth.ts';
import { ERROR_MESSAGES, MESSAGES } from '../messages.ts';

export function AccountPanel() {
  const { state, error, logout } = useAuth();
  if (state.status !== 'signedIn') return null;

  return (
    <section>
      {state.offline && (
        <p className="notice" role="status">
          {MESSAGES.offline}
        </p>
      )}
      <p className="hint">{MESSAGES.signedInAs}</p>
      <p className="name">{state.user.name}</p>
      <p>{state.user.email}</p>
      {error && (
        <p className="error" role="alert">
          {ERROR_MESSAGES[error]}
        </p>
      )}
      <button type="button" onClick={() => void logout()}>
        {MESSAGES.signOut}
      </button>
    </section>
  );
}
