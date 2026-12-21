import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { App } from '../App';
import { callsTo, headerOf, json, problem, renderWithAuth } from '../test/auth';
import { setPhone } from '../test/setup';
import { AppShell } from './AppShell';

const soon = ['Teklif Hattı', 'İşler ve Gelir', 'Giderler', 'Hedefler', 'Ayarlar'];
const userLine = 'Selim Boreas · Sahip · Boreas Mühendislik';
const scorecard = () => json(200, { period: '2026 Q4', hasData: false, organizationName: 'Boreas Mühendislik' });

/** The shell with a signed-in session (Selim Boreas, Sahip, Boreas Mühendislik). */
async function renderShell(ui: Parameters<typeof renderWithAuth>[0]) {
  const view = renderWithAuth(ui);
  await screen.findByText(userLine);
  return view;
}

describe('AppShell', () => {
  it('menü: Karne seçili, beş öğe Yakında ve link değil (AC-3)', async () => {
    await renderShell(<AppShell title="Karne — 2026 Q4">içerik</AppShell>);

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

  it('masaüstü: menü yan çubukta, Menüyü aç düğmesi yok', async () => {
    await renderShell(<AppShell title="Karne">içerik</AppShell>);

    expect(screen.getByRole('navigation', { name: 'Ana menü' })).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Menüyü aç' })).toBeNull();
  });

  it('≤480 px: menü üst çubukta, Menüyü aç düğmesi (AC-7)', async () => {
    setPhone(true);
    const user = userEvent.setup();
    await renderShell(<AppShell title="Karne — 2026 Q4">içerik</AppShell>);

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
    await renderShell(
      <AppShell title="Karne">
        <button type="button">sonraki</button>
      </AppShell>,
    );

    await user.tab();
    expect(screen.getByRole('link', { name: 'Karne' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('button', { name: 'Çıkış' })).toHaveFocus(); // spec 0002: the top bar
    await user.tab();
    expect(screen.getByRole('button', { name: 'sonraki' })).toHaveFocus();
  });

  it('Tab sırası telefonda: önce Menüyü aç düğmesi (AC-8)', async () => {
    setPhone(true);
    const user = userEvent.setup();
    await renderShell(<AppShell title="Karne">içerik</AppShell>);

    await user.tab();
    expect(screen.getByRole('button', { name: 'Menüyü aç' })).toHaveFocus();
  });

  it('üst çubuk: Ad · Rol · Kurum ve Çıkış (spec 0002)', async () => {
    await renderShell(<AppShell title="Karne">içerik</AppShell>);

    expect(screen.getByRole('banner')).toHaveTextContent(userLine);
    expect(screen.getByRole('button', { name: 'Çıkış' })).toBeInTheDocument();
  });

  it('telefonda kullanıcı satırı ve Çıkış menü çubuğunda', async () => {
    setPhone(true);
    await renderShell(<AppShell title="Karne">içerik</AppShell>);

    const banner = screen.getByRole('banner');
    expect(within(banner).getByText(userLine)).toBeVisible();
    expect(within(banner).getByRole('button', { name: 'Çıkış' })).toBeVisible();
    expect(within(banner).getByRole('button', { name: 'Menüyü aç' })).toBeVisible();
  });

  it('Çıkış → giriş ekranı', async () => {
    window.history.replaceState(null, '', '/');
    const user = userEvent.setup();
    const { fetchMock } = renderWithAuth(<App />, { routes: { '/api/scorecard': scorecard } });
    await screen.findByText(userLine);

    await user.click(screen.getByRole('button', { name: 'Çıkış' }));

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/giris');
    expect(screen.queryByText(userLine)).toBeNull();
    const [, init] = callsTo(fetchMock, '/api/auth/logout')[0]!;
    expect(headerOf(init, 'X-Requested-With')).toBe('scorecard');
  });

  it('çıkış 503 → ulaşılamıyor, oturumda kalır', async () => {
    window.history.replaceState(null, '', '/');
    const user = userEvent.setup();
    renderWithAuth(<App />, {
      routes: { '/api/scorecard': scorecard, '/api/auth/logout': () => problem(503, 'urn:scorecard:unavailable') },
    });
    await screen.findByText(userLine);

    await user.click(screen.getByRole('button', { name: 'Çıkış' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Çıkış şu anda yapılamıyor. Lütfen biraz sonra tekrar deneyin.');
    expect(screen.getByText(userLine)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Çıkış' })).toBeEnabled();
    expect(window.location.pathname).toBe('/');
  });
});
