import { useCallback, useEffect, useRef, useState } from 'react';
import type { SaveAnswer } from '../api';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import { can, PERMISSIONS } from '../auth/permissions';
import { focusIfLost, INVITATION_CANCELLED, navigate, USERS_PATH } from '../navigation';
import { useSave } from '../quotes/formParts';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { InvitationReady } from './InvitationReady';
import { cancelInvitation, fetchInvitation, formatMoment, renewInvitation, type InvitationDetail, type InvitationReadyData } from './invitationsApi';

type State =
  | { kind: 'loading' }
  | { kind: 'ready'; invitation: InvitationDetail; conflict: boolean }
  | { kind: 'renewed'; message: string; ready: InvitationReadyData }
  | { kind: 'not-found' }
  | { kind: 'forbidden' }
  | { kind: 'error' };

interface ActionsProps {
  invitation: InvitationDetail;
  onRenewed: (ready: InvitationReadyData) => void;
  /** Any answer but success: the record is no longer what this page shows. */
  onRefused: (answer: Exclude<SaveAnswer<unknown>, { kind: 'ok' }>) => void;
}

interface CancelQuestionProps {
  invitation: InvitationDetail;
  onDismiss: () => void;
  onRefused: ActionsProps['onRefused'];
}

/** Asked anew each time: a request that failed in an earlier question is not shown again. */
function CancelQuestion({ invitation, onDismiss, onRefused }: CancelQuestionProps) {
  const { client } = useAuth();
  const texts = t.invitations;
  const questionRef = useRef<HTMLDivElement>(null);
  const confirmRef = useRef<HTMLButtonElement>(null);
  const { pending, failed, run } = useSave((answer: SaveAnswer<null>) =>
    answer.kind === 'ok' ? navigate(USERS_PATH, INVITATION_CANCELLED) : onRefused(answer),
  );

  useEffect(() => questionRef.current?.focus(), []);

  // A disabled button loses the focus; a failed request gives it back.
  useEffect(() => {
    if (failed && !pending) focusIfLost(confirmRef.current);
  }, [failed, pending]);

  return (
    <div ref={questionRef} tabIndex={-1} role="group" aria-label={texts.cancel} className="question">
      <p>{texts.cancelWarning(invitation.name)}</p>
      {failed && (
        <p role="alert" className="form-alert">
          <strong>{texts.cancelFailedTitle}</strong> {texts.errorBody}
        </p>
      )}
      <div className="button-row">
        <button
          ref={confirmRef}
          type="button"
          className="secondary-button danger-button"
          disabled={pending}
          onClick={() => void run(() => cancelInvitation(client, invitation.id))}
        >
          {pending ? texts.cancelling : texts.cancel}
        </button>
        <button type="button" className="secondary-button" disabled={pending} onClick={onDismiss}>
          {texts.dismiss}
        </button>
      </div>
    </div>
  );
}

interface ActionButtonsProps {
  invitation: InvitationDetail;
  /** The question was just closed: the focus goes back to the button that opened it. */
  returned: boolean;
  onAsk: () => void;
  onRenewed: ActionsProps['onRenewed'];
  onRefused: ActionsProps['onRefused'];
}

function ActionButtons({ invitation, returned, onAsk, onRenewed, onRefused }: ActionButtonsProps) {
  const { client } = useAuth();
  const texts = t.invitations;
  const renewRef = useRef<HTMLButtonElement>(null);
  const cancelRef = useRef<HTMLButtonElement>(null);
  const { pending, failed, run } = useSave((answer: SaveAnswer<InvitationReadyData>) =>
    answer.kind === 'ok' ? onRenewed(answer.data) : onRefused(answer),
  );

  useEffect(() => {
    if (returned) cancelRef.current?.focus();
  }, [returned]);

  useEffect(() => {
    if (failed && !pending) focusIfLost(renewRef.current);
  }, [failed, pending]);

  return (
    <>
      {failed && (
        <p role="alert" className="form-alert">
          <strong>{texts.renewFailedTitle}</strong> {texts.errorBody}
        </p>
      )}
      <div className="button-row">
        <button
          ref={renewRef}
          type="button"
          className="primary-button"
          disabled={pending}
          onClick={() => void run(() => renewInvitation(client, invitation.id))}
        >
          {pending ? texts.renewing : texts.renew}
        </button>
        <button ref={cancelRef} type="button" className="secondary-button danger-button" disabled={pending} onClick={onAsk}>
          {texts.cancel}
        </button>
      </div>
    </>
  );
}

/** "Bağlantıyı yenile" and "Daveti iptal et"; cancelling asks first (spec 0008, Req 4). */
function Actions({ invitation, onRenewed, onRefused }: ActionsProps) {
  const [step, setStep] = useState<'buttons' | 'question' | 'returned'>('buttons');
  return step === 'question' ? (
    <CancelQuestion invitation={invitation} onDismiss={() => setStep('returned')} onRefused={onRefused} />
  ) : (
    <ActionButtons
      invitation={invitation}
      returned={step === 'returned'}
      onAsk={() => setStep('question')}
      onRenewed={onRenewed}
      onRefused={onRefused}
    />
  );
}

/** One pending invitation (spec 0008, Req 4). Accepted, cancelled, another organization's or malformed: "Davet bulunamadı". */
export function InvitationDetailPage({ id }: { id: string }) {
  const { client, session } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const headingRef = useRef<HTMLHeadingElement>(null);
  const actedRef = useRef(false);
  const texts = t.invitations;

  const load = useCallback(
    (conflict: boolean) => {
      let active = true;
      fetchInvitation(client, id).then(
        (answer) => active && setState(answer.kind === 'ok' ? { kind: 'ready', invitation: answer.data, conflict } : answer),
        () => active && setState({ kind: 'error' }),
      );
      return () => {
        active = false;
      };
    },
    [client, id],
  );

  useEffect(() => load(false), [load]);

  // After a button that is gone with its answer, the focus goes to what replaced it; on page open it stays.
  useEffect(() => {
    if (actedRef.current && state.kind !== 'loading') focusIfLost(headingRef.current);
  }, [state]);

  const reload = (conflict: boolean) => {
    actedRef.current = true;
    setState({ kind: 'loading' });
    load(conflict);
  };

  if (state.kind === 'forbidden') {
    return (
      <AppShell title={t.users.pageTitle}>
        <ForbiddenNotice headingRef={headingRef} />
      </AppShell>
    );
  }

  return (
    <AppShell title={t.users.pageTitle}>
      {state.kind !== 'renewed' && (
        <AppLink className="back-link" to={USERS_PATH}>
          {t.users.back}
        </AppLink>
      )}
      {state.kind === 'loading' && (
        <section className="detail-box" aria-busy="true">
          <p role="status" className="visually-hidden">
            {texts.loading}
          </p>
          <div className="skeleton skeleton-value" />
          <div className="skeleton skeleton-line" />
          <div className="skeleton skeleton-line" />
        </section>
      )}
      {state.kind === 'error' && (
        <div role="alert" className="error-box">
          <p className="error-title">{texts.errorTitle}</p>
          <p className="muted">{texts.errorBody}</p>
          <button type="button" className="primary-button" onClick={() => reload(false)}>
            {texts.retry}
          </button>
        </div>
      )}
      {state.kind === 'not-found' && (
        <section className="notice-box">
          <h1 ref={headingRef} tabIndex={-1}>
            {texts.notFoundTitle}
          </h1>
          <p className="notice-body">{texts.notFoundBody}</p>
        </section>
      )}
      {state.kind === 'renewed' && <InvitationReady message={state.message} ready={state.ready} />}
      {state.kind === 'ready' && (
        <section className="detail-box">
          <h1 ref={headingRef} tabIndex={-1}>
            {state.invitation.name}
          </h1>
          {state.conflict && (
            <p role="alert" className="form-alert">
              {texts.conflict}
            </p>
          )}
          <dl className="detail-list">
            <dt>{texts.fields.email}</dt>
            <dd>{state.invitation.email}</dd>
            <dt>{texts.fields.role}</dt>
            <dd>{state.invitation.role}</dd>
            <dt>{texts.fields.organization}</dt>
            <dd>{state.invitation.organizationName}</dd>
            <dt>{texts.fields.status}</dt>
            <dd>{t.users.statuses[state.invitation.status]}</dd>
            <dt>{texts.fields.expiresAt}</dt>
            <dd>{formatMoment(state.invitation.expiresAt)}</dd>
          </dl>
          {can(session?.profile, PERMISSIONS.usersWrite) && (
            <Actions
              invitation={state.invitation}
              onRenewed={(ready) => setState({ kind: 'renewed', message: texts.renewed(state.invitation.name), ready })}
              onRefused={(answer) => {
                actedRef.current = true;
                if (answer.kind === 'forbidden' || answer.kind === 'not-found') setState(answer);
                else reload(true);
              }}
            />
          )}
        </section>
      )}
    </AppShell>
  );
}
