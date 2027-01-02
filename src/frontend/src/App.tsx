import { useLayoutEffect } from 'react';
import { useAuth } from './auth/AuthProvider';
import { LoginPage } from './auth/LoginPage';
import { can, PERMISSIONS } from './auth/permissions';
import { AcceptInvitationPage } from './invitations/AcceptInvitationPage';
import { InvitationDetailPage } from './invitations/InvitationDetailPage';
import { InviteFormPage } from './invitations/InviteFormPage';
import { JobDetailPage } from './jobs/JobDetailPage';
import { JobsPage } from './jobs/JobsPage';
import {
  ACCEPT_PATH,
  HOME_PATH,
  INVITATIONS_PATH,
  INVITE_PATH,
  JOBS_PATH,
  LOGIN_PATH,
  NEW_QUOTE_PATH,
  QUOTES_PATH,
  redirect,
  RESET_PASSWORD_PATH,
  useHash,
  USERS_PATH,
  usePath,
} from './navigation';
import { ResetPasswordPage } from './passwordResets/ResetPasswordPage';
import { QuoteFormPage } from './quotes/QuoteFormPage';
import { QuotesPage } from './quotes/QuotesPage';
import { WinQuotePage } from './quotes/WinQuotePage';
import { ScorecardPage } from './scorecard/ScorecardPage';
import { t } from './strings.tr';
import { ForbiddenPage } from './shell/ForbiddenPage';
import { UserDetailPage } from './users/UserDetailPage';
import { UsersPage } from './users/UsersPage';

type Route =
  | { kind: 'scorecard' }
  | { kind: 'users' }
  | { kind: 'user'; id: string }
  | { kind: 'invite' }
  | { kind: 'invitation'; id: string }
  | { kind: 'accept' }
  | { kind: 'reset-password' }
  | { kind: 'quotes'; id: string | null }
  | { kind: 'quote-form'; id: string | null }
  | { kind: 'quote-win'; id: string }
  | { kind: 'jobs' }
  | { kind: 'job'; id: string }
  | { kind: 'unknown' };

function match(path: string): Route {
  if (path === HOME_PATH) return { kind: 'scorecard' };
  if (path === ACCEPT_PATH) return { kind: 'accept' };
  if (path === RESET_PASSWORD_PATH) return { kind: 'reset-password' };
  if (path === USERS_PATH) return { kind: 'users' };
  if (path === INVITE_PATH) return { kind: 'invite' };
  if (path.startsWith(INVITATIONS_PATH + '/')) {
    const id = path.slice(INVITATIONS_PATH.length + 1);
    if (id.length > 0 && !id.includes('/')) return { kind: 'invitation', id: decode(id) };
  }
  if (path.startsWith(USERS_PATH + '/')) {
    const id = path.slice(USERS_PATH.length + 1);
    if (id.length > 0 && !id.includes('/')) return { kind: 'user', id: decode(id) };
  }
  if (path === QUOTES_PATH) return { kind: 'quotes', id: null };
  if (path === NEW_QUOTE_PATH) return { kind: 'quote-form', id: null };
  if (path.startsWith(QUOTES_PATH + '/')) {
    const [id = '', action, ...rest] = path.slice(QUOTES_PATH.length + 1).split('/');
    if (id && action === undefined) return { kind: 'quotes', id: decode(id) };
    if (id && action === 'duzenle' && rest.length === 0) return { kind: 'quote-form', id: decode(id) };
    if (id && action === 'kazan' && rest.length === 0) return { kind: 'quote-win', id: decode(id) };
  }
  if (path === JOBS_PATH) return { kind: 'jobs' };
  if (path.startsWith(JOBS_PATH + '/')) {
    const id = path.slice(JOBS_PATH.length + 1);
    if (id.length > 0 && !id.includes('/')) return { kind: 'job', id: decode(id) };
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
 * /davet and /parola-yenile are outside this: they are the same with and without a session (specs 0008 and 0011).
 */
export function App() {
  const { status, session } = useAuth();
  const path = usePath();
  const hash = useHash();
  const route = match(path);
  const byLink = route.kind === 'accept' || route.kind === 'reset-password';
  const target =
    byLink ? null : status === 'signed-out' ? LOGIN_PATH : status === 'signed-in' && route.kind === 'unknown' ? HOME_PATH : null;

  // Layout effect: the URL changes in the same commit as the screen, never a frame later.
  useLayoutEffect(() => {
    if (target) redirect(target);
  }, [target, path]);

  // Whoever has the link needs no session, and one that is open changes nothing here; another link starts afresh.
  if (route.kind === 'accept') return <AcceptInvitationPage key={hash} token={hash} />;
  if (route.kind === 'reset-password') return <ResetPasswordPage key={hash} token={hash} />;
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
    case 'invite':
      return can(profile, PERMISSIONS.usersWrite) ? <InviteFormPage /> : <ForbiddenPage title={t.users.pageTitle} />;
    case 'invitation':
      return can(profile, PERMISSIONS.usersRead) ? (
        <InvitationDetailPage key={route.id} id={route.id} />
      ) : (
        <ForbiddenPage title={t.users.pageTitle} />
      );
    case 'quotes': // no key: choosing a quote keeps the list's filter and rows
      return can(profile, PERMISSIONS.quotesRead) ? <QuotesPage selectedId={route.id} /> : <ForbiddenPage title={t.quotes.pageTitle} />;
    case 'quote-form':
      return can(profile, PERMISSIONS.quotesWrite) ? (
        <QuoteFormPage key={route.id} id={route.id} />
      ) : (
        <ForbiddenPage title={t.quotes.pageTitle} />
      );
    case 'quote-win':
      return can(profile, PERMISSIONS.quotesWrite) ? (
        <WinQuotePage key={route.id} id={route.id} />
      ) : (
        <ForbiddenPage title={t.quotes.pageTitle} />
      );
    case 'jobs':
      return can(profile, PERMISSIONS.jobsRead) ? <JobsPage /> : <ForbiddenPage title={t.jobs.pageTitle} />;
    case 'job':
      return can(profile, PERMISSIONS.jobsRead) ? (
        <JobDetailPage key={route.id} id={route.id} />
      ) : (
        <ForbiddenPage title={t.jobs.pageTitle} />
      );
    default:
      return can(profile, PERMISSIONS.scorecardRead) ? <ScorecardPage /> : <ForbiddenPage title={t.scorecard.title} />;
  }
}
