import { useRef, useState, type FormEvent } from 'react';
import { useAuth } from '../hooks/useAuth.ts';
import { ERROR_MESSAGES, MESSAGES } from '../messages.ts';

export function LoginForm() {
  const { state, loading, error, login } = useAuth();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [missing, setMissing] = useState({ email: false, password: false });
  const emailRef = useRef<HTMLInputElement>(null);
  const passwordRef = useRef<HTMLInputElement>(null);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (loading) return;

    const empty = { email: !email.trim(), password: !password };
    setMissing(empty);
    if (empty.email || empty.password) {
      (empty.email ? emailRef : passwordRef).current?.focus();
      return;
    }

    await login(email, password);
    setPassword('');
  };

  const expired = state.status === 'signedOut' && state.notice === 'expired';

  return (
    <form onSubmit={submit} noValidate>
      {expired && !error && (
        <p className="notice" role="status">
          {MESSAGES.expired}
        </p>
      )}

      <label htmlFor="email">{MESSAGES.email}</label>
      <input
        id="email"
        ref={emailRef}
        type="email"
        autoComplete="username"
        autoFocus
        value={email}
        onChange={(event) => setEmail(event.target.value)}
        aria-invalid={missing.email}
        aria-describedby={missing.email ? 'email-error' : undefined}
      />
      {missing.email && (
        <span id="email-error" className="field-error">
          {MESSAGES.emailRequired}
        </span>
      )}

      <label htmlFor="password">{MESSAGES.password}</label>
      <input
        id="password"
        ref={passwordRef}
        type="password"
        autoComplete="current-password"
        value={password}
        onChange={(event) => setPassword(event.target.value)}
        aria-invalid={missing.password}
        aria-describedby={missing.password ? 'password-error' : undefined}
      />
      {missing.password && (
        <span id="password-error" className="field-error">
          {MESSAGES.passwordRequired}
        </span>
      )}

      {error && (
        <p className="error" role="alert">
          {ERROR_MESSAGES[error]}
        </p>
      )}

      <button type="submit" disabled={loading}>
        {loading ? MESSAGES.signingIn : MESSAGES.signIn}
      </button>

      <p className="hint">{MESSAGES.noAccount}</p>
    </form>
  );
}
