import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from '../App';
import { callsTo, deferred, headerOf, json, problem, profileOf, renderWithAuth, signedIn, type RoleName } from '../test/auth';
import { draftDetail, listOf, quoteRoutes, rows } from '../test/quotes';
import { setPhone } from '../test/setup';
import { AppShell } from './AppShell';

const soon = ['Giderler', 'Hedefler'];

/** Spec 0003, Req 7: the menu each role sees, in order. */
const MENUS: Record<RoleName, string[]> = {
  Sahip: ['Karne', 'Teklif Hattı', 'İşler ve Gelir', 'Giderler', 'Hedefler', 'Ayarlar'],
  Satış: ['Karne', 'Teklif Hattı', 'İşler ve Gelir'],
  Finans: ['Karne', 'Teklif Hattı', 'İşler ve Gelir', 'Giderler'],
  Görüntüleyici: ['Karne'],
};

const menuLabels = (nav: HTMLElement) =>
  within(nav)
    .getAllByRole('listitem')
    .map((item) => (item.textContent ?? '').replace('Yakında', ''));
const userLine = 'Selim Boreas · Sahip · Boreas Mühendislik';
const scorecard = () => json(200, { period: '2026 Q4', hasData: false, organizationName: 'Boreas Mühendislik' });

/** The shell with a signed-in session (Selim Boreas, Sahip, Boreas Mühendislik). */
async function renderShell(ui: Parameters<typeof renderWithAuth>[0]) {
  const view = renderWithAuth(ui);
  await screen.findByText(userLine);
  return view;
}

/** The phone is turned while the page is open: the viewport changes and the browser says so. */
function turn(phone: boolean) {
  setPhone(phone);
  act(() => {
    for (const { value } of vi.mocked(window.matchMedia).mock.results) {
      for (const [, listener] of vi.mocked((value as MediaQueryList).addEventListener).mock.calls) {
        (listener as () => void)();
      }
    }
  });
}

describe('AppShell', () => {
  beforeEach(() => window.history.replaceState(null, '', '/'));

  // Spec 0001 AC-3 said "five items Yakında, none a link". Spec 0003 Req 7 makes Ayarlar a working link for
  // Sahip, so for Sahip it is now four items Yakında plus the Ayarlar link — a changed behavior, not a weaker test.
  // Spec 0004 AC-14 does the same for Teklif Hattı: three items Yakında, two more links.
  // Spec 0006 AC-16 does the same for İşler ve Gelir: two items Yakında, three more links.
  it('menü: Karne seçili, iki öğe Yakında ve link değil, diğerleri bağlantı (0001 AC-3, 0003 Req 7, 0004 AC-14, 0006 AC-16)', async () => {
    await renderShell(<AppShell title="Karne — 2026 Q4">içerik</AppShell>);

    const nav = screen.getByRole('navigation', { name: 'Ana menü' });
    const current = screen.getByRole('link', { name: 'Karne' });
    expect(nav).toContainElement(current);
    expect(current).toHaveAttribute('aria-current', 'page');
    const settings = within(nav).getByRole('link', { name: 'Ayarlar' });
    expect(settings).toHaveAttribute('href', '/ayarlar/kullanicilar');
    expect(settings).not.toHaveAttribute('aria-current');
    const quotes = within(nav).getByRole('link', { name: 'Teklif Hattı' });
    expect(quotes).toHaveAttribute('href', '/teklifler');
    expect(quotes).not.toHaveTextContent('Yakında');
    const jobs = within(nav).getByRole('link', { name: 'İşler ve Gelir' });
    expect(jobs).toHaveAttribute('href', '/isler');
    expect(jobs).not.toHaveTextContent('Yakında');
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

  // Spec 0003 Req 7: Sahip's Ayarlar is a link, so it takes focus between Karne and Çıkış (changed behavior).
  it('Tab sırası: Karne bağlantısı ilk odak, sonra Teklif Hattı ve İşler ve Gelir, Yakında öğeleri odak almaz, sonra Ayarlar (AC-8)', async () => {
    const user = userEvent.setup();
    await renderShell(
      <AppShell title="Karne">
        <button type="button">sonraki</button>
      </AppShell>,
    );

    await user.tab();
    expect(screen.getByRole('link', { name: 'Karne' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'Teklif Hattı' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'İşler ve Gelir' })).toHaveFocus(); // spec 0006 AC-16: a link now
    await user.tab();
    expect(screen.getByRole('link', { name: 'Ayarlar' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('button', { name: 'Çıkış' })).toHaveFocus(); // spec 0002: the top bar
    await user.tab();
    expect(screen.getByRole('button', { name: 'sonraki' })).toHaveFocus();
  });

  describe('menü: 4 rol (spec 0003, AC-8)', () => {
    for (const role of Object.keys(MENUS) as RoleName[]) {
      it(`${role}: masaüstü ve telefon aynı liste`, async () => {
        const auth = { routes: { '/api/auth/refresh': () => signedIn('access-1', profileOf(role)) } };
        const desktop = renderWithAuth(<AppShell title="Karne">içerik</AppShell>, auth);
        await screen.findByText(`Selim Boreas · ${role} · Boreas Mühendislik`);
        expect(menuLabels(screen.getByRole('navigation', { name: 'Ana menü' }))).toEqual(MENUS[role]);
        expect(screen.queryByRole('link', { name: 'Ayarlar' }) !== null).toBe(role === 'Sahip');
        desktop.unmount();

        setPhone(true);
        const user = userEvent.setup();
        renderWithAuth(<AppShell title="Karne">içerik</AppShell>, auth);
        await screen.findByText(`Selim Boreas · ${role} · Boreas Mühendislik`);
        await user.click(screen.getByRole('button', { name: 'Menüyü aç' }));
        expect(menuLabels(screen.getByRole('navigation', { name: 'Ana menü' }))).toEqual(MENUS[role]);
      });
    }
  });

  it('aria-current yola göre: Ayarlar altında Ayarlar seçili (plan L-3)', async () => {
    window.history.replaceState(null, '', '/ayarlar/kullanicilar/123');
    await renderShell(<AppShell title="Ayarlar — Kullanıcılar">içerik</AppShell>);

    expect(screen.getByRole('link', { name: 'Ayarlar' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('link', { name: 'Karne' })).not.toHaveAttribute('aria-current');
  });

  it('aria-current: bir teklifin adresinde Teklif Hattı seçili (spec 0004, AC-14)', async () => {
    window.history.replaceState(null, '', '/teklifler/123');
    await renderShell(<AppShell title="Teklif Hattı">içerik</AppShell>);

    expect(screen.getByRole('link', { name: 'Teklif Hattı' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('link', { name: 'Karne' })).not.toHaveAttribute('aria-current');
  });

  it('Ayarlar tıklanınca sayfa yenilenmeden yol değişir (plan L-3)', async () => {
    const user = userEvent.setup();
    const before = window.history.length;
    await renderShell(<AppShell title="Karne">içerik</AppShell>);

    await user.click(screen.getByRole('link', { name: 'Ayarlar' }));

    expect(window.location.pathname).toBe('/ayarlar/kullanicilar');
    expect(window.history.length).toBe(before + 1); // a history entry, not a reload
    expect(screen.getByRole('link', { name: 'Ayarlar' })).toHaveAttribute('aria-current', 'page');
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

  // Spec 0004, VERIFY round 1, M-1: the two layouts are one tree, so the page inside is not started again.
  it('ekran dönünce sayfadaki alan, değeri ve odağı durur; düzen değişir', async () => {
    setPhone(true);
    const user = userEvent.setup();
    await renderShell(
      <AppShell title="Karne">
        <input aria-label="alan" />
      </AppShell>,
    );
    const field = screen.getByLabelText('alan');
    await user.type(field, 'yazılan');

    turn(false);
    expect(screen.queryByRole('button', { name: 'Menüyü aç' })).toBeNull();
    expect(screen.getByRole('navigation', { name: 'Ana menü' })).toBeVisible();
    expect(screen.getByLabelText('alan')).toBe(field);
    expect(field).toHaveValue('yazılan');
    expect(field).toHaveFocus();

    turn(true);
    expect(screen.getByRole('button', { name: 'Menüyü aç' })).toBeVisible();
    expect(screen.getByLabelText('alan')).toBe(field);
    expect(field).toHaveFocus();
  });

  it('teklif kaydedilirken ekran dönerse yazılanlar durur ve kayıttan sonra teklif açılır (0004 M-1)', async () => {
    window.history.replaceState(null, '', '/teklifler/yeni');
    setPhone(true);
    const user = userEvent.setup();
    const answer = deferred<Response>();
    const { fetchMock } = renderWithAuth(<App />, {
      routes: {
        ...quoteRoutes(),
        '/api/quotes/q-46': () => json(200, draftDetail),
        '/api/quotes': (init) => (init?.method === 'POST' ? answer.promise : json(200, listOf(rows))),
      },
    });
    await user.type(await screen.findByLabelText('Başlık'), 'Saha Veri Toplama');
    await user.click(screen.getByRole('button', { name: 'Taslağı kaydet' }));

    turn(false);
    expect(screen.getByLabelText('Başlık')).toHaveValue('Saha Veri Toplama');
    expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();

    answer.resolve(json(201, { id: 'q-46', number: 'TKF-2026-046', version: 1 }));
    await waitFor(() => expect(window.location.pathname).toBe('/teklifler/q-46'));
    expect(callsTo(fetchMock, '/api/quotes').filter(([, init]) => init?.method === 'POST')).toHaveLength(1);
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
