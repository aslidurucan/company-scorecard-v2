import { useCallback, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { useAuth } from '../auth/AuthProvider';
import { focusIfLost, LOGIN_PATH, redirect } from '../navigation';
import { useFocusAfterSave, useSave } from '../quotes/formParts';
import { t } from '../strings.tr';
import { acceptInvitation, previewInvitation, type InvitationPreview, type LinkRefusal } from './invitationsApi';

type State = { kind: 'loading' } | { kind: 'form'; invitation: InvitationPreview } | { kind: 'done' } | { kind: 'error' } | LinkRefusal;

const MIN_PASSWORD = 12;
const MAX_PASSWORD = 128;

/** The server's own rule (PasswordRule): checked here first, so a slip costs no try. */
function passwordProblem(password: string): string | undefined {
  const texts = t.accept.passwordErrors;
  if (password.length === 0) return texts.required;
  if (password.length < MIN_PASSWORD) return texts['too-short'];
  return password.length > MAX_PASSWORD ? texts['too-long'] : undefined;
}

function Alert({ title, body, limited = false }: { title: string; body: string; limited?: boolean }) {
  return (
    <p role="alert" className={limited ? 'form-alert form-alert-limited' : 'form-alert'}>
      <strong>{title}</strong> {body}
    </p>
  );
}

interface PasswordFieldProps {
  label: string;
  hint?: string;
  error?: string;
  value: string;
  onChange: (value: string) => void;
}

function PasswordField({ label, hint, error, value, onChange }: PasswordFieldProps) {
  const id = useId();
  const described = [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ');
  return (
    <div className="form-field">
      <label htmlFor={id} className="form-label">
        {label}
      </label>
      <input
        id={id}
        className="field"
        type="password"
        autoComplete="new-password"
        value={value}
        onChange={(event) => onChange(event.target.value)}
        aria-invalid={error ? true : undefined}
        aria-describedby={described || undefined}
      />
      {hint && (
        <p id={`${id}-hint`} className="hint">
          {hint}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} className="field-error">
          {error}
        </p>
      )}
    </div>
  );
}

interface AcceptFormProps {
  token: string;
  invitation: InvitationPreview;
  onEnd: (state: { kind: 'done' } | LinkRefusal) => void;
}

function AcceptForm({ token, invitation, onEnd }: AcceptFormProps) {
  const texts = t.accept;
  const [password, setPassword] = useState('');
  const [repeat, setRepeat] = useState('');
  const [errors, setErrors] = useState<{ password?: string; repeat?: string }>({});
  const [limited, setLimited] = useState(false);
  const formRef = useRef<HTMLFormElement>(null);
  const { pending, failed, run } = useSave((answer: Awaited<ReturnType<typeof acceptInvitation>>) => {
    if (answer.kind === 'ok') onEnd({ kind: 'done' });
    else if (answer.kind === 'rate-limited') setLimited(true);
    else if (answer.kind === 'password') {
      const messages: Record<string, string> = texts.passwordErrors;
      setErrors({ password: messages[answer.reason] ?? texts.passwordHint });
    } else onEnd(answer);
  });
  const submitRef = useFocusAfterSave(pending);

  useEffect(() => {
    if (errors.password || errors.repeat) formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [errors]);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setLimited(false);
    const problem = passwordProblem(password);
    const found = { password: problem, repeat: !problem && password !== repeat ? texts.mismatch : undefined };
    setErrors(found);
    if (!found.password && !found.repeat) void run(() => acceptInvitation(token, password));
  };

  return (
    <form ref={formRef} className="form" noValidate onSubmit={submit}>
      <p className="notice-body">{texts.invitedBy(invitation.organizationName)}</p>
      {limited && <Alert limited title={texts.limitedTitle} body={texts.limitedBody} />}
      {failed && !errors.password && !errors.repeat && <Alert title={texts.acceptFailedTitle} body={texts.failedBody} />}
      <dl className="detail-list">
        <dt>{t.invitations.fields.name}</dt>
        <dd>{invitation.name}</dd>
        <dt>{t.invitations.fields.email}</dt>
        <dd>{invitation.email}</dd>
        <dt>{t.invitations.fields.role}</dt>
        <dd>{invitation.role}</dd>
      </dl>
      {/* For password managers: which account the new password belongs to. */}
      <input type="email" name="email" autoComplete="username" value={invitation.email} readOnly hidden />
      <PasswordField label={texts.password} hint={texts.passwordHint} value={password} onChange={setPassword} error={errors.password} />
      <PasswordField label={texts.repeat} value={repeat} onChange={setRepeat} error={errors.repeat} />
      <button ref={submitRef} type="submit" className="primary-button" disabled={pending}>
        {pending ? texts.submitting : texts.submit}
      </button>
    </form>
  );
}

/** Someone else may be signed in on this browser: "Giriş yap" ends that session first (plan 0008, Risks 5). */
function SignInButton() {
  const { client, status } = useAuth();
  const { pending, failed, run } = useSave(() => redirect(LOGIN_PATH));
  const buttonRef = useFocusAfterSave(pending);
  const signIn = () =>
    run(async () => {
      if (status !== 'signed-out') await client.logout();
      return { kind: 'ok' };
    });
  return (
    <>
      {failed && <Alert title={t.accept.signOutFailedTitle} body={t.accept.failedBody} />}
      <button ref={buttonRef} type="button" className="primary-button" disabled={pending} onClick={() => void signIn()}>
        {t.accept.signIn}
      </button>
    </>
  );
}

/**
 * The invited person's page (spec 0008, Req 3), the same with or without a session. `token` is what follows the # in
 * the link; it goes to the server in the request body only.
 */
export function AcceptInvitationPage({ token }: { token: string }) {
  const [state, setState] = useState<State>({ kind: 'loading' });
  const headingRef = useRef<HTMLHeadingElement>(null);
  const actedRef = useRef(false);
  const texts = t.accept;

  const load = useCallback(() => {
    let active = true;
    previewInvitation(token).then(
      (answer) => active && setState(answer.kind === 'ok' ? { kind: 'form', invitation: answer.data } : answer),
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [token]);

  useEffect(() => load(), [load]);

  // The button that was pressed is gone: the new screen's heading takes the focus and is read out.
  useEffect(() => {
    if (actedRef.current && state.kind !== 'loading') focusIfLost(headingRef.current);
  }, [state]);

  const retry = () => {
    actedRef.current = true;
    setState({ kind: 'loading' });
    load();
  };

  const heading = (title: string) => (
    <h1 ref={headingRef} tabIndex={-1}>
      {title}
    </h1>
  );

  let content: ReactNode;
  switch (state.kind) {
    case 'loading':
      content = (
        <>
          <p role="status" className="notice-body">
            {texts.loading}
          </p>
          <div className="skeleton skeleton-line" />
          <div className="skeleton skeleton-line" />
        </>
      );
      break;
    case 'form':
      content = (
        <>
          {heading(texts.title)}
          <AcceptForm
            token={token}
            invitation={state.invitation}
            onEnd={(end) => {
              actedRef.current = true;
              setState(end);
            }}
          />
        </>
      );
      break;
    case 'done':
      content = (
        <>
          {heading(texts.doneTitle)}
          <p className="notice-body">{texts.doneBody}</p>
          <SignInButton />
        </>
      );
      break;
    case 'invalid':
    case 'unusable':
      content = (
        <>
          {heading(state.kind === 'invalid' ? texts.invalidTitle : texts.unusableTitle)}
          <p className="notice-body">{state.kind === 'invalid' ? texts.invalidBody : texts.unusableBody}</p>
        </>
      );
      break;
    default: // the link could not be looked at yet: too many tries, or no answer
      content = (
        <>
          {heading(texts.title)}
          {state.kind === 'rate-limited' ? (
            <Alert limited title={texts.limitedTitle} body={texts.limitedBody} />
          ) : (
            <Alert title={texts.loadFailedTitle} body={texts.failedBody} />
          )}
          <button type="button" className="primary-button" onClick={retry}>
            {texts.retry}
          </button>
        </>
      );
  }

  return (
    <div className="accept">
      <aside className="accept-brand">
        <span className="brand">
          {t.brand.first} <span className="brand-accent">{t.brand.second}</span>
        </span>
        <p className="accept-slogan">{texts.slogan}</p>
        <p className="accept-note">{texts.vatNote}</p>
      </aside>
      <main className="accept-main">
        <section className="accept-card" aria-busy={state.kind === 'loading'}>
          {content}
        </section>
      </main>
    </div>
  );
}
