import { useCallback, useEffect, useRef, useState } from 'react';
import { AppLink } from '../AppLink';
import { focusIfLost, USERS_PATH } from '../navigation';
import { useAuth } from '../auth/AuthProvider';
import { can, PERMISSIONS } from '../auth/permissions';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { formatMoment } from '../invitations/invitationsApi';
import { PasswordResetReady } from './PasswordResetAction';
import { UserActions } from './UserActions';
import { fetchUser, type PasswordResetReadyData, type UserDetail } from './usersApi';

type State =
  | { kind: 'loading' }
  /** saved: what the last change did; conflict: the user changed while this page was open (spec 0009, Req 5). */
  | { kind: 'ready'; user: UserDetail; saved?: string; conflict?: boolean }
  /** The link that was just made, shown this once (spec 0011, Req 1). */
  | { kind: 'link-ready'; name: string; ready: PasswordResetReadyData }
  | { kind: 'not-found' }
  | { kind: 'forbidden' }
  /** conflict: what the reload after a conflict was to say; trying again still says it. */
  | { kind: 'error'; conflict: boolean };

function BackLink() {
  return (
    <AppLink className="back-link" to={USERS_PATH}>
      {t.users.back}
    </AppLink>
  );
}

/**
 * One user (spec 0003, Req 6). Another organization's, a missing and a malformed id all come back as the same
 * 404: "Kullanıcı bulunamadı" (Req 2). Role and access change here too (spec 0009), and a
 * password reset link is made here (spec 0011).
 */
export function UserDetailPage({ id }: { id: string }) {
  const { client, session } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const headingRef = useRef<HTMLHeadingElement>(null);
  const noticeRef = useRef<HTMLParagraphElement>(null);
  const actedRef = useRef(false);

  const fetchIntoState = useCallback(
    (conflict: boolean) => {
      let active = true;
      fetchUser(client, id).then(
        (answer) => active && setState(answer.kind === 'ok' ? { kind: 'ready', user: answer.data, conflict } : answer),
        () => active && setState({ kind: 'error', conflict }),
      );
      return () => {
        active = false;
      };
    },
    [client, id],
  );

  useEffect(() => fetchIntoState(false), [fetchIntoState]);

  // The button that made the change is gone with its answer: the focus goes to what the answer says. On page open it stays.
  useEffect(() => {
    if (actedRef.current && state.kind !== 'loading') focusIfLost(noticeRef.current ?? headingRef.current);
  }, [state]);

  const reload = (conflict: boolean) => {
    actedRef.current = true;
    setState({ kind: 'loading' });
    fetchIntoState(conflict);
  };

  if (state.kind === 'forbidden') {
    return (
      <AppShell title={t.users.pageTitle}>
        <ForbiddenNotice headingRef={headingRef} />
      </AppShell>
    );
  }

  if (state.kind === 'link-ready') {
    return (
      <AppShell title={t.users.pageTitle}>
        <PasswordResetReady name={state.name} ready={state.ready} onBack={() => reload(false)} />
      </AppShell>
    );
  }

  return (
    <AppShell title={t.users.pageTitle}>
      <BackLink />
      {state.kind === 'loading' && (
        <section className="detail-box" aria-busy="true">
          <p role="status" className="visually-hidden">
            {t.users.detailLoading}
          </p>
          <div className="skeleton skeleton-value" />
          <div className="skeleton skeleton-line" />
          <div className="skeleton skeleton-line" />
        </section>
      )}
      {state.kind === 'error' && (
        <div role="alert" className="error-box">
          <p ref={noticeRef} tabIndex={-1} className="error-title">
            {t.users.detailErrorTitle}
          </p>
          <p className="muted">{t.users.errorBody}</p>
          <button type="button" className="primary-button" onClick={() => reload(state.conflict)}>
            {t.users.retry}
          </button>
        </div>
      )}
      {state.kind === 'not-found' && (
        <section className="notice-box">
          <h1 ref={headingRef} tabIndex={-1}>
            {t.users.notFoundTitle}
          </h1>
          <p className="notice-body">{t.users.notFoundBody}</p>
        </section>
      )}
      {state.kind === 'ready' && (
        <section className="detail-box">
          <h1 ref={headingRef} tabIndex={-1}>
            {state.user.name}
          </h1>
          {state.saved && (
            <p ref={noticeRef} tabIndex={-1} role="status" className="form-done">
              {state.saved}
            </p>
          )}
          {state.conflict && (
            <p ref={noticeRef} tabIndex={-1} role="alert" className="form-alert form-alert-limited">
              <strong>{t.users.actions.conflictTitle}</strong> {t.users.actions.conflictBody}
            </p>
          )}
          <dl className="detail-list">
            <dt>{t.users.fields.email}</dt>
            <dd>{state.user.email}</dd>
            <dt>{t.users.fields.role}</dt>
            <dd>{state.user.role}</dd>
            <dt>{t.users.fields.organization}</dt>
            <dd>{state.user.organizationName}</dd>
            <dt>{t.users.fields.status}</dt>
            <dd>{t.users.statuses[state.user.status]}</dd>
            {state.user.passwordReset && (
              <>
                <dt>{t.users.fields.passwordReset}</dt>
                <dd>{t.users.passwordReset.pending(formatMoment(state.user.passwordReset.expiresAt))}</dd>
              </>
            )}
          </dl>
          {can(session?.profile, PERMISSIONS.usersWrite) && (
            <UserActions
              // Another link does not change the version, but a question asked about the old one is over.
              key={`${state.user.id} ${state.user.version} ${state.user.passwordReset?.id}`}
              user={state.user}
              onSaved={(user, saved) => {
                actedRef.current = true;
                setState({ kind: 'ready', user, saved });
              }}
              onLinkReady={(ready) => setState({ kind: 'link-ready', name: state.user.name, ready })}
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
