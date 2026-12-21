import { useCallback, useEffect, useState } from 'react';
import { navigate, USERS_PATH } from '../navigation';
import { useAuth } from '../auth/AuthProvider';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { fetchUsers, type UserSummary } from './usersApi';

type State = { kind: 'loading' } | { kind: 'ready'; users: UserSummary[] } | { kind: 'forbidden' } | { kind: 'error' };

const SKELETON_ROWS = 4;

/** Ayarlar → Kullanıcılar (spec 0003, Req 6). There is no empty state: an organization always has an owner. */
export function UsersPage() {
  const { client, session } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });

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
      <div className="page-heading">
        <h1>{t.users.heading}</h1>
        <p className="muted">{t.users.subtitle(session?.profile.organizationName ?? '')}</p>
      </div>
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
              </tr>
            </thead>
            <tbody>
              {state.kind === 'ready'
                ? state.users.map((user) => (
                    <tr key={user.id}>
                      <td>
                        <a
                          className="row-link"
                          href={`${USERS_PATH}/${encodeURIComponent(user.id)}`}
                          onClick={(event) => {
                            event.preventDefault();
                            navigate(`${USERS_PATH}/${encodeURIComponent(user.id)}`);
                          }}
                        >
                          {user.name}
                        </a>
                      </td>
                      <td className="cell-muted">{user.email}</td>
                      <td>{user.role}</td>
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
                    </tr>
                  ))}
            </tbody>
          </table>
        </div>
      )}
    </AppShell>
  );
}
