import { useId, useState, type ReactNode } from 'react';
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
        </header>
        <main className="content">{children}</main>
      </div>
    </div>
  );
}
