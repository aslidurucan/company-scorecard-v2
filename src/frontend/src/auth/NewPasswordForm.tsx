import { Fragment, useCallback, useEffect, useId, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { focusIfLost, LOGIN_PATH, redirect } from '../navigation';
import { useFocusAfterSave, useSave } from '../quotes/formParts';
import { t } from '../strings.tr';
import { useAuth } from './AuthProvider';

/** What the two pages opened by a link share (specs 0008 and 0011): the page, its states and the new password's form. */

const MIN_PASSWORD = 12;
const MAX_PASSWORD = 128;

/** The server's own rule (PasswordRule): checked here first, so a slip costs no try. */
function passwordProblem(password: string): string | undefined {
  const texts = t.newPassword.errors;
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

/** What is left to say when there is no form (any more). */
export interface Notice {
  title: string;
  body: string;
  signIn?: boolean;
}

export type PasswordAnswer<R> = { kind: 'ok' } | { kind: 'password'; reason: string } | { kind: 'rate-limited' } | R;

interface NewPasswordFormProps<R extends { kind: string }> {
  texts: { password: string; repeat: string; submit: string; submitting: string; saveFailedTitle: string };
  intro: string;
  /** Whose password it is, as label and value. */
  details: [label: string, value: string][];
  email: string;
  save: (password: string) => Promise<PasswordAnswer<R>>;
  onEnd: (answer: { kind: 'ok' } | R) => void;
}

function NewPasswordForm<R extends { kind: string }>({ texts, intro, details, email, save, onEnd }: NewPasswordFormProps<R>) {
  const shared = t.newPassword;
  const [password, setPassword] = useState('');
  const [repeat, setRepeat] = useState('');
  const [errors, setErrors] = useState<{ password?: string; repeat?: string }>({});
  const [limited, setLimited] = useState(false);
  const formRef = useRef<HTMLFormElement>(null);
  const { pending, failed, run } = useSave((answer: PasswordAnswer<R>) => {
    if (answer.kind === 'rate-limited') setLimited(true);
    else if (answer.kind === 'password') {
      const messages: Record<string, string> = shared.errors;
      setErrors({ password: messages[(answer as { reason: string }).reason] ?? shared.hint });
    } else onEnd(answer as { kind: 'ok' } | R);
  });
  const submitRef = useFocusAfterSave(pending);

  useEffect(() => {
    if (errors.password || errors.repeat) formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [errors]);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setLimited(false);
    const problem = passwordProblem(password);
    const found = { password: problem, repeat: !problem && password !== repeat ? shared.mismatch : undefined };
    setErrors(found);
    if (!found.password && !found.repeat) void run(() => save(password));
  };

  return (
    <form ref={formRef} className="form" noValidate onSubmit={submit}>
      <p className="notice-body">{intro}</p>
      {limited && <Alert limited title={shared.limitedTitle} body={shared.limitedBody} />}
      {failed && !errors.password && !errors.repeat && <Alert title={texts.saveFailedTitle} body={shared.failedBody} />}
      <dl className="detail-list">
        {details.map(([label, value]) => (
          <Fragment key={label}>
            <dt>{label}</dt>
            <dd>{value}</dd>
          </Fragment>
        ))}
      </dl>
      {/* For password managers: which account the new password belongs to. */}
      <input type="email" name="email" autoComplete="username" value={email} readOnly hidden />
      <PasswordField label={texts.password} hint={shared.hint} value={password} onChange={setPassword} error={errors.password} />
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
      {failed && <Alert title={t.newPassword.signOutFailedTitle} body={t.newPassword.failedBody} />}
      <button ref={buttonRef} type="button" className="primary-button" disabled={pending} onClick={() => void signIn()}>
        {t.newPassword.signIn}
      </button>
    </>
  );
}

type State<P> = { kind: 'loading' } | { kind: 'form'; data: P } | { kind: 'notice'; notice: Notice } | { kind: 'rate-limited' } | { kind: 'error' };

interface NewPasswordPageProps<P, R extends { kind: string }> {
  texts: NewPasswordFormProps<R>['texts'] & { loading: string; loadFailedTitle: string; title: string };
  /** Looks at the link; the same function as long as the link is the same. */
  preview: () => Promise<{ kind: 'ok'; data: P } | { kind: 'rate-limited' } | R>;
  describe: (data: P) => Pick<NewPasswordFormProps<R>, 'intro' | 'details' | 'email'>;
  save: NewPasswordFormProps<R>['save'];
  /** What the page says when the password is saved ("ok") or the link is refused; the same object each time. */
  notices: Record<'ok' | R['kind'], Notice>;
}

/** The page behind a link, the same with or without a session. The link goes to the server in the request body only. */
export function NewPasswordPage<P, R extends { kind: string }>({ texts, preview, describe, save, notices }: NewPasswordPageProps<P, R>) {
  const shared = t.newPassword;
  const [state, setState] = useState<State<P>>({ kind: 'loading' });
  const headingRef = useRef<HTMLHeadingElement>(null);
  const actedRef = useRef(false);

  const noticeOf = useCallback((answer: { kind: string }): State<P> => ({ kind: 'notice', notice: notices[answer.kind as R['kind']] }), [notices]);

  const load = useCallback(() => {
    let active = true;
    preview().then(
      (answer) => {
        if (!active) return;
        if (answer.kind === 'ok') setState({ kind: 'form', data: (answer as { data: P }).data });
        else setState(answer.kind === 'rate-limited' ? { kind: 'rate-limited' } : noticeOf(answer));
      },
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [preview, noticeOf]);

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
          <NewPasswordForm
            texts={texts}
            {...describe(state.data)}
            save={save}
            onEnd={(answer) => {
              actedRef.current = true;
              setState(noticeOf(answer));
            }}
          />
        </>
      );
      break;
    case 'notice':
      content = (
        <>
          {heading(state.notice.title)}
          <p className="notice-body">{state.notice.body}</p>
          {state.notice.signIn && <SignInButton />}
        </>
      );
      break;
    default: // the link could not be looked at yet: too many tries, or no answer
      content = (
        <>
          {heading(texts.title)}
          {state.kind === 'rate-limited' ? (
            <Alert limited title={shared.limitedTitle} body={shared.limitedBody} />
          ) : (
            <Alert title={texts.loadFailedTitle} body={shared.failedBody} />
          )}
          <button type="button" className="primary-button" onClick={retry}>
            {shared.retry}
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
        <p className="accept-slogan">{shared.slogan}</p>
        <p className="accept-note">{shared.vatNote}</p>
      </aside>
      <main className="accept-main">
        <section className="accept-card" aria-busy={state.kind === 'loading'}>
          {content}
        </section>
      </main>
    </div>
  );
}
