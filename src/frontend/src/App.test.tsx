import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { App } from './App';
import { navigate } from './navigation';
import { callsTo, deferred, json, problem, profileOf, renderWithAuth, signedIn, unauthorized } from './test/auth';

const scorecard = () => json(200, { period: '2026 Q4', hasData: false, organizationName: 'Boreas Mühendislik' });

describe('App', () => {
  beforeEach(() => window.history.replaceState(null, '', '/'));

  it('oturumsuz → giriş', async () => {
    renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => unauthorized() } });

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/giris');
    expect(screen.queryByText('Çeyreğin durumu')).toBeNull();
  });

  it('oturumlu → Karne (giriş ekranı açılsa da)', async () => {
    window.history.replaceState(null, '', '/giris');
    renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => signedIn(), '/api/scorecard': scorecard } });

    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
    expect(screen.queryByRole('heading', { name: 'Giriş yap' })).toBeNull();
  });

  it('girişte → Karne', async () => {
    window.history.replaceState(null, '', '/giris');
    const user = userEvent.setup();
    renderWithAuth(<App />, {
      routes: { '/api/auth/refresh': () => unauthorized(), '/api/auth/login': () => signedIn(), '/api/scorecard': scorecard },
    });

    await user.type(await screen.findByLabelText('E-posta'), 'sahip@boreas.test');
    await user.type(screen.getByLabelText('Parola'), 'dogru-parola-123');
    await user.keyboard('{Enter}');

    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
  });

  it('oturum sona erdi → giriş', async () => {
    const refreshes = [signedIn('access-1'), unauthorized()];
    renderWithAuth(<App />, {
      routes: { '/api/auth/refresh': () => refreshes.shift()!, '/api/scorecard': () => unauthorized() },
    });

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/giris');
  });

  describe('yetki (spec 0003)', () => {
    for (const role of ['Satış', 'Finans', 'Görüntüleyici'] as const) {
      it(`izin yok → yetki yok ekranı (${role}, adres elle açıldı; AC-4)`, async () => {
        window.history.replaceState(null, '', '/ayarlar/kullanicilar');
        const { fetchMock } = renderWithAuth(<App />, {
          routes: { '/api/auth/refresh': () => signedIn('access-1', profileOf(role)) },
        });

        expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
        expect(
          screen.getByText('Rolünüz bu sayfaya erişim vermiyor. Erişim gerekiyorsa kurumunuzun sahibiyle görüşün.'),
        ).toBeInTheDocument();
        expect(fetchMock.mock.calls.some(([input]) => String(input).startsWith('/api/users'))).toBe(false);
      });
    }

    it('ayrıntı adresi de izin yoksa yetki yok', async () => {
      window.history.replaceState(null, '', '/ayarlar/kullanicilar/22222222-2222-2222-2222-222222222222');
      renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => signedIn('access-1', profileOf('Görüntüleyici')) } });

      expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
    });

    describe('çözülemeyen kimlik (%FF; review round 1, M-2)', () => {
      beforeEach(() => window.history.replaceState(null, '', '/ayarlar/kullanicilar/%FF'));

      it('Sahip → Kullanıcı bulunamadı', async () => {
        const { fetchMock } = renderWithAuth(<App />, {
          routes: { '/api/users/%25FF': () => problem(404, 'urn:scorecard:not-found') },
        });

        expect(await screen.findByRole('heading', { level: 1, name: 'Kullanıcı bulunamadı' })).toBeInTheDocument();
        expect(callsTo(fetchMock, '/api/users/%25FF')).toHaveLength(1);
      });

      it('izin yok → yetki yok', async () => {
        renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => signedIn('access-1', profileOf('Satış')) } });

        expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
      });

      it('oturumsuz → giriş', async () => {
        renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => unauthorized() } });

        expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
        expect(window.location.pathname).toBe('/giris');
      });
    });

    it("403 → yetki yok ekranı; Karne'ye dön Karne'yi açar", async () => {
      window.history.replaceState(null, '', '/ayarlar/kullanicilar');
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: { '/api/users': () => problem(403, 'urn:scorecard:authz:forbidden'), '/api/scorecard': scorecard },
      });

      expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
      await user.click(screen.getByRole('link', { name: "Karne'ye dön" }));

      expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
      expect(window.location.pathname).toBe('/');
    });

    it('Sahip: Ayarlar → liste → ayrıntı, sayfa yenilenmeden', async () => {
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: {
          '/api/scorecard': scorecard,
          '/api/users': () => json(200, [{ id: 'u-1', name: 'Derya Akın', email: 'satis@boreas.test', role: 'Satış' }]),
          '/api/users/u-1': () =>
            json(200, { id: 'u-1', name: 'Derya Akın', email: 'satis@boreas.test', role: 'Satış', organizationName: 'Boreas Mühendislik' }),
        },
      });
      await screen.findByText('Karne — 2026 Q4');

      await user.click(screen.getByRole('link', { name: 'Ayarlar' }));
      await user.click(await screen.findByRole('link', { name: 'Derya Akın' }));

      expect(await screen.findByRole('heading', { level: 1, name: 'Derya Akın' })).toBeInTheDocument();
      expect(window.location.pathname).toBe('/ayarlar/kullanicilar/u-1');
    });

    it('bir ayrıntıdan diğerine geçince önceki kullanıcı görünmez (review round 1, I-1)', async () => {
      window.history.replaceState(null, '', '/ayarlar/kullanicilar/u-1');
      const second = deferred<Response>();
      const detail = (id: string, name: string) =>
        json(200, { id, name, email: 'x@boreas.test', role: 'Satış', organizationName: 'Boreas Mühendislik' });
      renderWithAuth(<App />, {
        routes: { '/api/users/u-1': () => detail('u-1', 'Derya Akın'), '/api/users/u-2': () => second.promise },
      });
      await screen.findByRole('heading', { level: 1, name: 'Derya Akın' });

      act(() => navigate('/ayarlar/kullanicilar/u-2'));

      expect(screen.queryByRole('heading', { level: 1, name: 'Derya Akın' })).toBeNull();
      second.resolve(detail('u-2', 'Ece Tan'));
      expect(await screen.findByRole('heading', { level: 1, name: 'Ece Tan' })).toBeInTheDocument();
    });

    it('bilinmeyen yol → Karne', async () => {
      window.history.replaceState(null, '', '/yok-boyle-bir-sayfa');
      renderWithAuth(<App />, { routes: { '/api/scorecard': scorecard } });

      expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
      expect(window.location.pathname).toBe('/');
    });

    it('girişten sonra her zaman Karne, korunan bir sayfa istense de (spec 0002 Req 8)', async () => {
      window.history.replaceState(null, '', '/ayarlar/kullanicilar');
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: { '/api/auth/refresh': () => unauthorized(), '/api/auth/login': () => signedIn(), '/api/scorecard': scorecard },
      });

      await user.type(await screen.findByLabelText('E-posta'), 'sahip@boreas.test');
      await user.type(screen.getByLabelText('Parola'), 'dogru-parola-123');
      await user.keyboard('{Enter}');

      expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
      expect(window.location.pathname).toBe('/');
    });
  });
});
