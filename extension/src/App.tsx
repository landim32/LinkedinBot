import { AccountPanel } from './components/AccountPanel.tsx';
import { LoginForm } from './components/LoginForm.tsx';
import { useAuth } from './hooks/useAuth.ts';
import { MESSAGES } from './messages.ts';

export function App() {
  const { state } = useAuth();

  return (
    <main>
      <h1>{MESSAGES.title}</h1>
      {state.status === 'loading' && <p role="status">{MESSAGES.loading}</p>}
      {state.status === 'signedOut' && <LoginForm />}
      {state.status === 'signedIn' && <AccountPanel />}
    </main>
  );
}
