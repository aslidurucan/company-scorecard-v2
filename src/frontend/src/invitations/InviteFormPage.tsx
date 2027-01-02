import { useEffect, useRef, useState, type FormEvent } from 'react';
import type { Errors, SaveAnswer } from '../api';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import { focusIfLost, USERS_PATH } from '../navigation';
import { Field, TextField, useFocusAfterSave, useFocusOnError, useSave } from '../quotes/formParts';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { InvitationReady } from './InvitationReady';
import { createInvitation, ROLE_CODES, type InvitationReadyData, type RoleCode } from './invitationsApi';

function errorText(errors: Errors, field: 'name' | 'email' | 'role'): string | undefined {
  const reason = errors[field];
  if (reason === undefined) return undefined;
  const messages: Record<string, string> = t.invitations.fieldErrors[field];
  return messages[reason] ?? messages.other;
}

/** "Kullanıcı davet et" (spec 0008, Req 2): the form, then the link in its place. */
export function InviteFormPage() {
  const { client } = useAuth();
  const [name, setName] = useState('');
  const [email, setEmail] = useState('');
  const [role, setRole] = useState<RoleCode>('satis');
  const [errors, setErrors] = useState<Errors>({});
  const [result, setResult] = useState<{ kind: 'ready'; message: string; ready: InvitationReadyData } | { kind: 'forbidden' } | null>(null);
  const formRef = useFocusOnError(errors);
  const { pending, failed, run } = useSave((answer: SaveAnswer<InvitationReadyData>) => {
    if (answer.kind === 'ok') setResult({ kind: 'ready', message: t.invitations.created(name.trim()), ready: answer.data });
    else if (answer.kind === 'invalid') setErrors(answer.errors);
    else if (answer.kind === 'forbidden') setResult({ kind: 'forbidden' });
    else throw new Error(`unexpected answer: ${answer.kind}`); // shown as a failed save
  });
  const submitRef = useFocusAfterSave(pending);
  const forbiddenRef = useRef<HTMLHeadingElement>(null);
  // The form is gone with the button that was pressed: the notice takes the focus and is read out.
  useEffect(() => {
    if (result?.kind === 'forbidden') focusIfLost(forbiddenRef.current);
  }, [result]);
  const texts = t.invitations;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    setErrors({}); // they were about what was sent before
    void run(() => createInvitation(client, { name, email, role }));
  };

  return (
    <AppShell title={t.users.pageTitle}>
      {result?.kind === 'forbidden' && <ForbiddenNotice headingRef={forbiddenRef} />}
      {result?.kind === 'ready' && <InvitationReady message={result.message} ready={result.ready} />}
      {result === null && (
        <>
          <AppLink className="back-link" to={USERS_PATH}>
            {t.users.back}
          </AppLink>
          <section className="panel form-panel">
            <h1>{texts.formTitle}</h1>
            <form ref={formRef} className="form" noValidate onSubmit={submit}>
              {failed && (
                <p role="alert" className="form-alert">
                  <strong>{texts.createFailedTitle}</strong> {texts.createFailedBody}
                </p>
              )}
              <TextField label={texts.fields.name} autoComplete="off" value={name} onChange={setName} error={errorText(errors, 'name')} />
              <TextField label={texts.fields.email} type="email" autoComplete="off" value={email} onChange={setEmail} error={errorText(errors, 'email')} />
              <Field label={texts.fields.role} error={errorText(errors, 'role')}>
                {(control) => (
                  <select {...control} className="field" value={role} onChange={(event) => setRole(event.target.value as RoleCode)}>
                    {ROLE_CODES.map((code) => (
                      <option key={code} value={code}>
                        {texts.roles[code]}
                      </option>
                    ))}
                  </select>
                )}
              </Field>
              <div className="button-row">
                <button ref={submitRef} type="submit" className="primary-button" disabled={pending}>
                  {pending ? texts.submitting : texts.submit}
                </button>
                {pending ? (
                  <button type="button" className="secondary-button" disabled>
                    {texts.dismiss}
                  </button>
                ) : (
                  <AppLink className="secondary-button" to={USERS_PATH}>
                    {texts.dismiss}
                  </AppLink>
                )}
              </div>
            </form>
          </section>
        </>
      )}
    </AppShell>
  );
}
