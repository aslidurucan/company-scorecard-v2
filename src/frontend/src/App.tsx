import { useLayoutEffect } from 'react';
import { useAuth } from './auth/AuthProvider';
import { LoginPage } from './auth/LoginPage';
import { can, PERMISSIONS } from './auth/permissions';
import { HOME_PATH, LOGIN_PATH, redirect, USERS_PATH, usePath } from './navigation';
import { ScorecardPage } from './scorecard/ScorecardPage';
import { t } from './strings.tr';
import { ForbiddenPage } from './shell/ForbiddenPage';
import { UserDetailPage } from './users/UserDetailPage';
import { UsersPage } from './users/UsersPage';

type Route = { kind: 'scorecard' } | { kind: 'users' } | { kind: 'user'; id: string } | { kind: 'unknown' };

function match(path: string): Route {
  if (path === HOME_PATH) return { kind: 'scorecard' };
  if (path === USERS_PATH) return { kind: 'users' };
  if (path.startsWith(USERS_PATH + '/')) {
    const id = path.slice(USERS_PATH.length + 1);
    if (id.length > 0 && !id.includes('/')) return { kind: 'user', id: decode(id) };
  }
  return { kind: 'unknown' };
}

/** An undecodable id ("%FF") stays as typed: the server answers it with the same 404 as any malformed id. */
function decode(id: string): string {
  try {
    return decodeURIComponent(id);
  } catch {
    return id;
  }
}

/**
 * Routing. No session → /giris (spec 0002, Req 8). With a session: /giris and unknown paths → Karne, so
 * after sign-in Karne always opens; a page the role cannot see → "yetki yok" (spec 0003, Req 7).
 */
export function App() {
  const { status, session } = useAuth();
  const path = usePath();
  const route = match(path);
  const target =
    status === 'signed-out' ? LOGIN_PATH : status === 'signed-in' && route.kind === 'unknown' ? HOME_PATH : null;

  // Layout effect: the URL changes in the same commit as the screen, never a frame later.
  useLayoutEffect(() => {
    if (target) redirect(target);
  }, [target, path]);

  if (status === 'checking') return null;
  if (status !== 'signed-in') return <LoginPage />;

  const profile = session?.profile;
  switch (route.kind) {
    case 'users':
      return can(profile, PERMISSIONS.usersRead) ? <UsersPage /> : <ForbiddenPage title={t.users.pageTitle} />;
    case 'user':
      return can(profile, PERMISSIONS.usersRead) ? (
        <UserDetailPage key={route.id} id={route.id} />
      ) : (
        <ForbiddenPage title={t.users.pageTitle} />
      );
    default:
      return can(profile, PERMISSIONS.scorecardRead) ? <ScorecardPage /> : <ForbiddenPage title={t.scorecard.title} />;
  }
}
