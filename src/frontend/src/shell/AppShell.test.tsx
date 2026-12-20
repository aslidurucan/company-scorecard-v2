import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { setPhone } from '../test/setup';
import { AppShell } from './AppShell';

const soon = ['Teklif Hattı', 'İşler ve Gelir', 'Giderler', 'Hedefler', 'Ayarlar'];

describe('AppShell', () => {
  it('menü: Karne seçili, beş öğe Yakında ve link değil (AC-3)', () => {
    render(<AppShell title="Karne — 2026 Q4">içerik</AppShell>);

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    const current = screen.getByRole('link', { name: 'Karne' });
    expect(nav).toContainElement(current);
    expect(current).toHaveAttribute('aria-current', 'page');
    for (const label of soon) {
      const item = screen.getByText(label);
      expect(item).toHaveAttribute('aria-disabled', 'true');
      expect(item).toHaveTextContent('Yakında');
      expect(item.closest('a')).toBeNull();
      expect(screen.queryByRole('link', { name: new RegExp(label) })).toBeNull();
    }
  });

  it('masaüstü: menü yan çubukta, Menüyü aç düğmesi yok', () => {
    render(<AppShell title="Karne">içerik</AppShell>);

    expect(screen.getByRole('navigation', { name: 'Ana menü' })).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Menüyü aç' })).toBeNull();
  });

  it('≤480 px: menü üst çubukta, Menüyü aç düğmesi (AC-7)', async () => {
    setPhone(true);
    const user = userEvent.setup();
    render(<AppShell title="Karne — 2026 Q4">içerik</AppShell>);

    const toggle = screen.getByRole('button', { name: 'Menüyü aç' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByRole('navigation', { name: 'Ana menü' })).toBeNull();
    expect(screen.getByText('Karne — 2026 Q4')).toBeInTheDocument();

    await user.click(toggle);

    expect(screen.getByRole('button', { name: 'Menüyü kapat' })).toHaveAttribute('aria-expanded', 'true');
    expect(screen.getByRole('link', { name: 'Karne' })).toBeVisible();
  });

  it('Tab sırası: Karne bağlantısı ilk odak, Yakında öğeleri odak almaz (AC-8)', async () => {
    const user = userEvent.setup();
    render(
      <AppShell title="Karne">
        <button type="button">sonraki</button>
      </AppShell>,
    );

    await user.tab();
    expect(screen.getByRole('link', { name: 'Karne' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('button', { name: 'sonraki' })).toHaveFocus();
  });

  it('Tab sırası telefonda: önce Menüyü aç düğmesi (AC-8)', async () => {
    setPhone(true);
    const user = userEvent.setup();
    render(<AppShell title="Karne">içerik</AppShell>);

    await user.tab();
    expect(screen.getByRole('button', { name: 'Menüyü aç' })).toHaveFocus();
  });
});
