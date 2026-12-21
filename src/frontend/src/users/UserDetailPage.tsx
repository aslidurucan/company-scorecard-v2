import { useCallback, useEffect, useState } from 'react';
import { navigate, USERS_PATH } from '../navigation';
import { useAuth } from '../auth/AuthProvider';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { fetchUser, type UserDetail } from './usersApi';

type State =
  | { kind: 'loading' }
  | { kind: 'ready'; user: UserDetail }
  | { kind: 'not-found' }
  | { kind: 'forbidden' }
  | { kind: 'error' };

function BackLink() {
  return (
    <a
      className="back-link"
      href={USERS_PATH}
      onClick={(event) => {
        event.preventDefault();
        navigate(USERS_PATH);
      }}
    >
      {t.users.back}
    </a>
  );
}

/**
 * One user (spec 0003, Req 6). Another organization's, a missing and a malformed id all come back as the same
 * 404: "Kullanıcı bulunamadı" (Req 2).
 */
export function UserDetailPage({ id }: { id: string }) {
  const { client } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });

  const fetchIntoState = useCallback(() => {
    let active = true;
    fetchUser(client, id).then(
      (answer) => active && setState(answer.kind === 'ok' ? { kind: 'ready', user: answer.data } : answer),
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [client, id]);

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
          <p className="error-title">{t.users.detailErrorTitle}</p>
          <p className="muted">{t.users.errorBody}</p>
          <button type="button" className="primary-button" onClick={retry}>
            {t.users.retry}
          </button>
        </div>
      )}
      {state.kind === 'not-found' && (
        <section className="notice-box">
          <h1>{t.users.notFoundTitle}</h1>
          <p className="notice-body">{t.users.notFoundBody}</p>
        </section>
      )}
      {state.kind === 'ready' && (
        <section className="detail-box">
          <h1>{state.user.name}</h1>
          <dl className="detail-list">
            <dt>{t.users.fields.email}</dt>
            <dd>{state.user.email}</dd>
            <dt>{t.users.fields.role}</dt>
            <dd>{state.user.role}</dd>
            <dt>{t.users.fields.organization}</dt>
            <dd>{state.user.organizationName}</dd>
          </dl>
        </section>
      )}
    </AppShell>
  );
}
