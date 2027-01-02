import { useCallback, useEffect, useRef, useState } from 'react';
import { AppLink } from '../AppLink';
import { INVITATION_CANCELLED, INVITE_PATH, invitationPath, USERS_PATH } from '../navigation';
import { useAuth } from '../auth/AuthProvider';
import { can, PERMISSIONS } from '../auth/permissions';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { fetchUsers, type UserRow } from './usersApi';

type State = { kind: 'loading' } | { kind: 'ready'; users: UserRow[] } | { kind: 'forbidden' } | { kind: 'error' };

const SKELETON_ROWS = 4;

/** Ayarlar → Kullanıcılar (spec 0003, Req 6) with the pending invitations (spec 0008, Req 2). There is no empty state: an organization always has an owner. */
export function UsersPage() {
  const { client, session } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [cancelled] = useState(() => window.history.state === INVITATION_CANCELLED);
  const cancelledRef = useRef<HTMLParagraphElement>(null);

  const fetchIntoState = useCallback(() => {
    let active = true;
    fetchUsers(client).then(
      (answer) =>
        active && setState(answer.kind === 'ok' ? { kind: 'ready', users: answer.data } : { kind: 'forbidden' }),
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [client]);

  useEffect(() => fetchIntoState(), [fetchIntoState]);

  // Said once, and focused: the button that cancelled went away with its page. A reload does not repeat it.
  useEffect(() => {
    if (!cancelled) return;
    window.history.replaceState(null, '');
    cancelledRef.current?.focus();
  }, [cancelled]);

  const retry = () => {
    setState({ kind: 'loading' });
    fetchIntoState();
  };

  if (state.kind === 'forbidden') {
    return (
      <AppShell title={t.users.pageTitle}>
        <ForbiddenNotice />
      </AppShell>
    );
  }

  return (
    <AppShell title={t.users.pageTitle}>
      <div className="heading-row users-heading">
        <div className="page-heading">
          <h1>{t.users.heading}</h1>
          <p className="muted">{t.users.subtitle(session?.profile.organizationName ?? '')}</p>
        </div>
        {can(session?.profile, PERMISSIONS.usersWrite) && (
          <AppLink className="primary-link" to={INVITE_PATH}>
            {t.users.invite}
          </AppLink>
        )}
      </div>
      {cancelled && (
        <p ref={cancelledRef} tabIndex={-1} role="status" className="form-done">
          {t.users.inviteCancelled}
        </p>
      )}
      {state.kind === 'error' ? (
        <div role="alert" className="error-box">
          <p className="error-title">{t.users.errorTitle}</p>
          <p className="muted">{t.users.errorBody}</p>
          <button type="button" className="primary-button" onClick={retry}>
            {t.users.retry}
          </button>
        </div>
      ) : (
        <div className="table-box" aria-busy={state.kind === 'loading'}>
          {state.kind === 'loading' && (
            <p role="status" className="visually-hidden">
              {t.users.loading}
            </p>
          )}
          <table className="data-table">
            {state.kind === 'ready' && <caption>{t.users.caption(state.users.length)}</caption>}
            <thead>
              <tr>
                <th scope="col">{t.users.columns.name}</th>
                <th scope="col">{t.users.columns.email}</th>
                <th scope="col">{t.users.columns.role}</th>
                <th scope="col">{t.users.columns.status}</th>
              </tr>
            </thead>
            <tbody>
              {state.kind === 'ready'
                ? state.users.map((user) => (
                    <tr key={user.id}>
                      <td>
                        <AppLink className="row-link" to={user.status === 'active' || user.status === 'disabled' ? `${USERS_PATH}/${encodeURIComponent(user.id)}` : invitationPath(user.id)}>
                          {user.name}
                        </AppLink>
                      </td>
                      <td className="cell-muted">{user.email}</td>
                      <td>{user.role}</td>
                      <td>
                        <span className={`user-status user-status-${user.status}`}>{t.users.statuses[user.status]}</span>
                      </td>
                    </tr>
                  ))
                : Array.from({ length: SKELETON_ROWS }, (_, index) => (
                    <tr key={index} data-testid="skeleton-row">
                      <td>
                        <div className="skeleton skeleton-cell" />
                      </td>
                      <td>
                        <div className="skeleton skeleton-cell skeleton-cell-wide" />
                      </td>
                      <td>
                        <div className="skeleton skeleton-cell skeleton-cell-short" />
                      </td>
                      <td>
                        <div className="skeleton skeleton-cell skeleton-cell-short" />
                      </td>
                    </tr>
                  ))}
            </tbody>
          </table>
        </div>
      )}
    </AppShell>
  );
}
