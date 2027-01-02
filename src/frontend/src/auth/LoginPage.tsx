import { useId, useRef, useState, type FormEvent } from 'react';
import { t } from '../strings.tr';
import { useAuth } from './AuthProvider';

type Failure = 'invalid' | 'locked' | 'rate-limited' | 'unreachable';

const messages: Record<Failure, string> = {
  invalid: t.login.invalid,
  locked: t.login.locked,
  'rate-limited': t.login.rateLimited,
  unreachable: t.login.unreachable,
};

/** The sign-in screen (spec 0002, User experience; mockup artboard "Giriş"). */
export function LoginPage() {
  const { client } = useAuth();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [failure, setFailure] = useState<Failure | null>(null);
  const inFlightRef = useRef(false);
  const emailInputRef = useRef<HTMLInputElement>(null);
  const emailId = useId();
  const passwordId = useId();
  const messageId = useId();

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (inFlightRef.current) return; // a double click is one attempt (AC-5)
    inFlightRef.current = true;
    setSubmitting(true);
    setFailure(null);

    const outcome = await client.login(email, password);
    inFlightRef.current = false;
    setSubmitting(false);
    if (outcome.kind === 'signed-in') return; // the provider moves the app to Karne

    setFailure(outcome.kind);
    if (outcome.kind === 'invalid') setPassword('');
    emailInputRef.current?.focus();
  };

  const invalid = failure === 'invalid';

  return (
    <div className="login">
      <div className="login-brand">
        <span className="brand">
          {t.brand.first} <span className="brand-accent">{t.brand.second}</span>
        </span>
      </div>
      <main className="login-card">
        <h1 className="login-title">{t.login.title}</h1>
        <p className="muted">{t.login.subtitle}</p>
        {failure && (
          <p id={messageId} role="alert" className="login-alert">
            {messages[failure]}
          </p>
        )}
        <form className="login-form" onSubmit={(event) => void submit(event)} noValidate>
          <label htmlFor={emailId} className="field-label">
            {t.login.email}
          </label>
          <input
            ref={emailInputRef}
            id={emailId}
            className="field"
            type="email"
            name="email"
            autoComplete="username"
            value={email}
            onChange={(event) => setEmail(event.target.value)}
            aria-invalid={invalid}
            aria-describedby={failure ? messageId : undefined}
          />
          <label htmlFor={passwordId} className="field-label">
            {t.login.password}
          </label>
          <input
            id={passwordId}
            className="field"
            type="password"
            name="password"
            autoComplete="current-password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            aria-invalid={invalid}
            aria-describedby={failure ? messageId : undefined}
          />
          <button type="submit" className="primary-button login-submit" disabled={submitting}>
            {submitting ? t.login.submitting : t.login.submit}
          </button>
        </form>
        <p className="login-note">{t.login.forgot}</p>
        <p className="login-note">{t.login.note}</p>
      </main>
    </div>
  );
}
