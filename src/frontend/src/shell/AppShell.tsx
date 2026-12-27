import { useId, useState, type ReactNode } from 'react';
import { AppLink } from '../AppLink';
import { HOME_PATH, JOBS_PATH, QUOTES_PATH, USERS_PATH, usePath } from '../navigation';
import { useAuth } from '../auth/AuthProvider';
import { can, PERMISSIONS, type PermissionCode } from '../auth/permissions';
import { t } from '../strings.tr';
import { useIsPhone } from './useIsPhone';

function Brand() {
  return (
    <span className="brand">
      {t.brand.first} <span className="brand-accent">{t.brand.second}</span>
    </span>
  );
}

interface MenuItem {
  label: string;
  permission: PermissionCode;
  /** Built screens are links; the rest show "Yakında". */
  path?: string;
  /** The item is current on this path and below it. */
  section?: string;
}

/** Spec 0003, Req 7: the menu in matrix order, each item only for a role that may use it. */
const MENU: MenuItem[] = [
  { label: t.nav.scorecard, permission: PERMISSIONS.scorecardRead, path: HOME_PATH },
  { label: t.nav.quotes, permission: PERMISSIONS.quotesRead, path: QUOTES_PATH, section: QUOTES_PATH },
  { label: t.nav.jobs, permission: PERMISSIONS.jobsRead, path: JOBS_PATH, section: JOBS_PATH },
  { label: t.nav.expenses, permission: PERMISSIONS.expensesRead },
  { label: t.nav.targets, permission: PERMISSIONS.targetsWrite },
  { label: t.nav.settings, permission: PERMISSIONS.usersRead, path: USERS_PATH, section: '/ayarlar' },
];

const isCurrent = (item: MenuItem, path: string) =>
  item.section ? path === item.section || path.startsWith(item.section + '/') : path === item.path;

function MenuItems({ onNavigate }: { onNavigate?: () => void }) {
  const { session } = useAuth();
  const path = usePath();
  const items = MENU.filter((item) => can(session?.profile, item.permission));
  return (
    <ul className="nav-list">
      {items.map((item) => (
        <li key={item.label}>
          {item.path ? (
            <AppLink
              className={isCurrent(item, path) ? 'nav-item nav-item-current' : 'nav-item'}
              to={item.path}
              aria-current={isCurrent(item, path) ? 'page' : undefined}
              onNavigate={onNavigate}
            >
              {item.label}
            </AppLink>
          ) : (
            <span className="nav-item nav-item-soon" aria-disabled="true">
              {item.label}
              <span className="badge">{t.nav.comingSoon}</span>
            </span>
          )}
        </li>
      ))}
    </ul>
  );
}

/** "Ad Soyad · Rol · Kurum" and "Çıkış" (spec 0002, AC-8 and AC-10). A failed logout keeps the session. */
function SessionBar() {
  const { client, session } = useAuth();
  const [pending, setPending] = useState(false);
  const [failed, setFailed] = useState(false);
  if (!session) return null;

  const logout = async () => {
    setPending(true);
    setFailed(false);
    try {
      await client.logout(); // success: the provider returns the app to the sign-in screen
    } catch {
      setFailed(true);
      setPending(false);
    }
  };

  const { name, role, organizationName } = session.profile;
  return (
    <div className="session-bar">
      <span className="session-user">{t.session.userLine(name, role, organizationName)}</span>
      <button type="button" className="logout-button" disabled={pending} onClick={() => void logout()}>
        {pending ? t.session.loggingOut : t.session.logout}
      </button>
      {failed && (
        <p role="alert" className="session-alert">
          {t.session.logoutFailed}
        </p>
      )}
    </div>
  );
}

interface AppShellProps {
  title: string;
  children: ReactNode;
}

/**
 * Side menu on desktop; on a phone the menu moves into the top bar (mockup: "Karne — boş durum").
 * Both layouts are one tree with the page in the same place: turning the phone must not start the page again
 * and lose what was typed (spec 0004, VERIFY round 1, M-1).
 */
export function AppShell({ title, children }: AppShellProps) {
  const isPhone = useIsPhone();
  const [menuOpen, setMenuOpen] = useState(false);
  const menuId = useId();

  return (
    <div className={isPhone ? 'shell shell-phone' : 'shell'}>
      {!isPhone && (
        <nav aria-label={t.nav.label} className="nav nav-side">
          <div className="nav-brand">
            <Brand />
          </div>
          <MenuItems />
          <div className="nav-footer">{t.footer}</div>
        </nav>
      )}
      <div className="main-column">
        {isPhone ? (
          <header className="phone-bar">
            <div className="phone-bar-row">
              <Brand />
              <button
                type="button"
                className="icon-button"
                aria-expanded={menuOpen}
                aria-controls={menuId}
                onClick={() => setMenuOpen((open) => !open)}
              >
                {menuOpen ? t.nav.closeMenu : t.nav.openMenu}
              </button>
            </div>
            <div className="phone-session">
              <SessionBar />
            </div>
          </header>
        ) : (
          <header className="top-bar">
            <p className="page-title">{title}</p>
            <SessionBar />
          </header>
        )}
        {isPhone && menuOpen && (
          <nav id={menuId} aria-label={t.nav.label} className="nav nav-phone">
            <MenuItems onNavigate={() => setMenuOpen(false)} />
          </nav>
        )}
        <main className="content">
          {isPhone && <p className="page-title">{title}</p>}
          {children}
        </main>
      </div>
    </div>
  );
}
