import { useId, useState, type ReactNode } from 'react';
import { useAuth } from '../auth/AuthProvider';
import { t } from '../strings.tr';
import { useIsPhone } from './useIsPhone';

function Brand() {
  return (
    <span className="brand">
      {t.brand.first} <span className="brand-accent">{t.brand.second}</span>
    </span>
  );
}

function MenuItems() {
  return (
    <ul className="nav-list">
      <li>
        <a className="nav-item nav-item-current" href="/" aria-current="page">
          {t.nav.scorecard}
        </a>
      </li>
      {t.nav.soon.map((label) => (
        <li key={label}>
          <span className="nav-item nav-item-soon" aria-disabled="true">
            {label}
            <span className="badge">{t.nav.comingSoon}</span>
          </span>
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

/** Side menu on desktop; on a phone the menu moves into the top bar (mockup: "Karne — boş durum"). */
export function AppShell({ title, children }: AppShellProps) {
  const isPhone = useIsPhone();
  const [menuOpen, setMenuOpen] = useState(false);
  const menuId = useId();

  if (isPhone) {
    return (
      <div className="shell shell-phone">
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
        {menuOpen && (
          <nav id={menuId} aria-label={t.nav.label} className="nav nav-phone">
            <MenuItems />
          </nav>
        )}
        <main className="content">
          <p className="page-title">{title}</p>
          {children}
        </main>
      </div>
    );
  }

  return (
    <div className="shell">
      <nav aria-label={t.nav.label} className="nav nav-side">
        <div className="nav-brand">
          <Brand />
        </div>
        <MenuItems />
        <div className="nav-footer">{t.footer}</div>
      </nav>
      <div className="main-column">
        <header className="top-bar">
          <p className="page-title">{title}</p>
          <SessionBar />
        </header>
        <main className="content">{children}</main>
      </div>
    </div>
  );
}
