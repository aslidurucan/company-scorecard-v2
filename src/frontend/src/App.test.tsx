import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { navigate } from './navigation';
import { callsTo, deferred, json, problem, profileOf, renderWithAuth, signedIn, unauthorized } from './test/auth';
import { jobsOf, panel, panelDetail } from './test/jobs';
import { draftDetail, listOf, quoteRoutes, rows, sentToClose, twoMonths, vega, vegaDetail } from './test/quotes';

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

  describe('Teklif Hattı (spec 0004)', () => {
    const quoteCalls = (fetchMock: { mock: { calls: unknown[][] } }) =>
      fetchMock.mock.calls.filter(([input]) => /^\/api\/(quotes|customers)/.test(String(input)));

    for (const [role, path] of [
      ['Finans', '/teklifler/yeni'],
      ['Finans', '/teklifler/q-41/duzenle'],
      ['Görüntüleyici', '/teklifler'],
      ['Görüntüleyici', '/teklifler/q-41'],
      ['Görüntüleyici', '/teklifler/yeni'],
    ] as const) {
      it(`${role} ${path} açamaz → yetki yok, istek gitmez (AC-6)`, async () => {
        window.history.replaceState(null, '', path);
        const { fetchMock } = renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => signedIn('access-1', profileOf(role)) } });

        expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
        expect(quoteCalls(fetchMock)).toHaveLength(0);
      });
    }

    it('teklif seçmek adresi değiştirir; filtre ve satırlar kalır, liste yeniden istenmez (AC-14)', async () => {
      window.history.replaceState(null, '', '/teklifler');
      const user = userEvent.setup();
      const { fetchMock } = renderWithAuth(<App />, {
        routes: {
          ...quoteRoutes(),
          '/api/quotes?status=REVIZYONDA': () => json(200, listOf([vega], { total: '1355000.00', count: 3 })),
          '/api/quotes/q-41': () => json(200, vegaDetail),
        },
      });
      await user.selectOptions(await screen.findByLabelText('Durum'), 'Revizyonda');
      await user.click(await screen.findByRole('link', { name: vega.title }));

      expect(await screen.findByRole('region', { name: 'Teklif ayrıntısı' })).toBeInTheDocument();
      expect(window.location.pathname).toBe('/teklifler/q-41');
      expect(screen.getByLabelText('Durum')).toHaveValue('REVIZYONDA');
      expect(callsTo(fetchMock, '/api/quotes?status=REVIZYONDA')).toHaveLength(1);
      expect(callsTo(fetchMock, '/api/quotes')).toHaveLength(1);
    });

    it('teklif adresi ve düzenleme adresi doğrudan açılır (AC-14)', async () => {
      window.history.replaceState(null, '', '/teklifler/q-41');
      const routes = { ...quoteRoutes(), '/api/quotes/q-41': () => json(200, vegaDetail), '/api/quotes/q-46': () => json(200, draftDetail) };
      renderWithAuth(<App />, { routes });
      expect(await screen.findByRole('heading', { level: 2, name: vega.title })).toBeInTheDocument();

      act(() => navigate('/teklifler/q-46/duzenle'));
      expect(await screen.findByRole('heading', { level: 1, name: 'TKF-2026-046 · Taslağı düzenle' })).toBeInTheDocument();
    });

    it('yeni teklif: menü → liste → form → listede seçili açılır (AC-1)', async () => {
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: {
          ...quoteRoutes(),
          '/api/scorecard': scorecard,
          '/api/customers?q=Meridyen': () => json(200, [{ id: 'c-1', title: 'Meridyen Tarım' }]),
          '/api/quotes': (init) => (init?.method === 'POST' ? json(201, { id: 'q-46', number: 'TKF-2026-046', version: 1 }) : json(200, listOf(rows))),
          '/api/quotes/q-46': () => json(200, draftDetail),
        },
      });
      await user.click(await screen.findByRole('link', { name: 'Teklif Hattı' }));
      await user.click(await screen.findByRole('link', { name: '+ Yeni teklif' }));
      await user.type(await screen.findByLabelText('Müşteri'), 'Meridyen');
      await user.click(await screen.findByRole('option', { name: 'Meridyen Tarım' }));
      await user.type(screen.getByLabelText('Başlık'), 'Saha Veri Toplama');
      await user.type(screen.getByLabelText('Tutar (₺, KDV hariç)'), '260.000');
      await user.type(screen.getByLabelText('Geçerlilik tarihi'), '2026-12-31');
      await user.click(screen.getByRole('button', { name: 'Taslağı kaydet' }));

      expect(await screen.findByRole('region', { name: 'Teklif ayrıntısı' })).toHaveTextContent('TKF-2026-046 · R0');
      expect(window.location.pathname).toBe('/teklifler/q-46');
      expect(await screen.findByRole('link', { name: 'Saha Veri Toplama' })).toHaveAttribute('aria-current', 'true');
    });
  });

  describe('işler ve kazanma (spec 0006)', () => {
    for (const [role, path] of [
      ['Finans', '/teklifler/q-41/kazan'],
      ['Görüntüleyici', '/teklifler/q-41/kazan'],
      ['Görüntüleyici', '/isler'],
      ['Görüntüleyici', '/isler/j-3'],
    ] as const) {
      it(`${role} ${path} açamaz → yetki yok, istek gitmez (AC-11)`, async () => {
        window.history.replaceState(null, '', path);
        const { fetchMock } = renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => signedIn('access-1', profileOf(role)) } });

        expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
        expect(fetchMock.mock.calls.some(([input]) => /^\/api\/(quotes|jobs)/.test(String(input)))).toBe(false);
      });
    }

    it('menü → işler → ayrıntı → kaynak teklif adresi (AC-16)', async () => {
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: { '/api/scorecard': scorecard, '/api/jobs': () => json(200, jobsOf([panel])), '/api/jobs/j-3': () => json(200, panelDetail) },
      });
      await user.click(await screen.findByRole('link', { name: 'İşler ve Gelir' }));
      expect(screen.getByRole('link', { name: 'İşler ve Gelir' })).toHaveAttribute('aria-current', 'page');
      await user.click(await screen.findByRole('link', { name: panel.title }));

      expect(await screen.findByRole('heading', { level: 1, name: 'İŞ-003 · Kontrol Paneli Yenileme' })).toBeInTheDocument();
      expect(window.location.pathname).toBe('/isler/j-3');
      expect(screen.getByRole('link', { name: 'TKF-2026-036 · R1' })).toHaveAttribute('href', '/teklifler/q-36');
    });

    it('iş adresi doğrudan açılır (AC-16)', async () => {
      window.history.replaceState(null, '', '/isler/j-3');
      renderWithAuth(<App />, { routes: { '/api/jobs/j-3': () => json(200, panelDetail) } });

      expect(await screen.findByRole('heading', { level: 1, name: 'İŞ-003 · Kontrol Paneli Yenileme' })).toBeInTheDocument();
    });

    it('klavyeyle kazanma sayfasına gidip dönünce odak kaybolmaz (AC-18)', async () => {
      window.history.replaceState(null, '', '/teklifler/q-41');
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: { ...quoteRoutes(), '/api/quotes/q-41': () => json(200, sentToClose), '/api/quotes/q-41/win/preview': () => json(200, twoMonths) },
      });
      (await screen.findByRole('link', { name: 'Kazanıldı' })).focus();
      await user.keyboard('{Enter}');
      expect(await screen.findByRole('heading', { level: 1, name: 'Teklif kazanıldı: işi aç' })).toHaveFocus();

      (await screen.findByRole('link', { name: 'Geri dön' })).focus();
      await user.keyboard('{Enter}');
      const title = await screen.findByRole('heading', { level: 2, name: sentToClose.title });
      await waitFor(() => expect(title).toHaveFocus());
    });

    it('teklif → Kazanıldı → plan → açılan iş; odak işin başlığında (AC-3)', async () => {
      window.history.replaceState(null, '', '/teklifler/q-41');
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: {
          ...quoteRoutes(),
          '/api/quotes/q-41': () => json(200, sentToClose),
          '/api/quotes/q-41/win/preview': () => json(200, twoMonths),
          '/api/quotes/q-41/win': () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 7, job: { id: 'j-3', number: 'İŞ-003' } }),
          '/api/jobs/j-3': () => json(200, panelDetail),
        },
      });
      await user.click(await screen.findByRole('link', { name: 'Kazanıldı' }));
      expect(window.location.pathname).toBe('/teklifler/q-41/kazan');
      await screen.findByText('Ocak 2027', { selector: 'td' }, { timeout: 4_000 }); // the preview waits 300 ms first
      await user.click(screen.getByRole('button', { name: 'Kazanıldı olarak kapat ve işi aç' }));

      expect(await screen.findByRole('heading', { level: 1, name: 'İŞ-003 · Kontrol Paneli Yenileme' })).toHaveFocus();
      expect(window.location.pathname).toBe('/isler/j-3');
    });
  });

  describe('davetler (spec 0008)', () => {
    const preview = { organizationName: 'Kuzey Enerji', name: 'Murat Kaya', email: 'murat@kuzey.test', role: 'Satış' };

    for (const path of ['/ayarlar/kullanicilar/davet', '/ayarlar/davetler/i-1']) {
      it(`Sahip dışındakiler ${path} açamaz → yetki yok, istek gitmez (AC-10)`, async () => {
        for (const role of ['Satış', 'Finans', 'Görüntüleyici'] as const) {
          window.history.replaceState(null, '', path);
          const { fetchMock, unmount } = renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => signedIn('access-1', profileOf(role)) } });

          expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
          expect(fetchMock.mock.calls.some(([input]) => String(input).startsWith('/api/invitations'))).toBe(false);
          unmount();
        }
      });
    }

    it('liste → davet et → bağlantı; davet ayrıntısı adresle açılır', async () => {
      window.history.replaceState(null, '', '/ayarlar/kullanicilar');
      const user = userEvent.setup();
      renderWithAuth(<App />, {
        routes: {
          '/api/users': () => json(200, []),
          '/api/invitations': () => json(201, { id: 'i-1', token: 'gizli', expiresAt: '2026-12-27T09:00:00Z' }),
          '/api/invitations/i-1': () =>
            json(200, { ...preview, id: 'i-1', status: 'invited', expiresAt: '2026-12-27T09:00:00Z' }),
        },
      });
      await user.click(await screen.findByRole('link', { name: 'Kullanıcı davet et' }));
      expect(window.location.pathname).toBe('/ayarlar/kullanicilar/davet');
      await user.type(await screen.findByLabelText('Ad soyad'), 'Murat Kaya');
      await user.type(screen.getByLabelText('E-posta'), 'murat@kuzey.test');
      await user.keyboard('{Enter}');
      expect(await screen.findByRole('heading', { level: 1, name: 'Davet hazır' })).toBeInTheDocument();

      act(() => navigate('/ayarlar/davetler/i-1'));
      expect(await screen.findByRole('heading', { level: 1, name: 'Murat Kaya' })).toBeInTheDocument();
    });

    it('/davet oturumsuz ve oturumluyken aynı ekran; başka bağlantı yapıştırılınca yeniden başlar', async () => {
      const links: string[] = [];
      vi.stubGlobal('fetch', vi.fn((_: string, init: RequestInit) => {
        links.push((JSON.parse(init.body as string) as { token: string }).token);
        return Promise.resolve(json(200, preview));
      }));
      for (const refresh of [unauthorized, signedIn]) {
        window.history.replaceState(null, '', '/davet#bir');
        const { unmount } = renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => refresh() } });

        expect(await screen.findByRole('heading', { level: 1, name: 'Hesabınızı etkinleştirin' })).toBeInTheDocument();
        await waitFor(() => expect(window.location.pathname + window.location.hash).toBe('/davet#bir'));
        unmount();
      }

      renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => unauthorized() } });
      await screen.findByRole('heading', { level: 1, name: 'Hesabınızı etkinleştirin' });
      await userEvent.setup().type(screen.getByLabelText('Parola'), 'yarim');
      act(() => {
        window.location.hash = 'iki';
      });
      await waitFor(() => expect(links).toEqual(['bir', 'bir', 'bir', 'iki']));
      expect(await screen.findByLabelText('Parola')).toHaveValue('');
    });
  });

  it('/parola-yenile oturumsuz ve oturumluyken aynı ekran; başka bağlantı yapıştırılınca yeniden başlar (spec 0011)', async () => {
    const links: string[] = [];
    vi.stubGlobal('fetch', vi.fn((_: string, init: RequestInit) => {
      links.push((JSON.parse(init.body as string) as { token: string }).token);
      return Promise.resolve(json(200, { organizationName: 'Kuzey Enerji', name: 'Murat Kaya', email: 'murat@kuzey.test' }));
    }));
    for (const refresh of [signedIn, unauthorized]) {
      window.history.replaceState(null, '', '/parola-yenile#bir');
      const { unmount } = renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => refresh() } });
      expect(await screen.findByRole('heading', { level: 1, name: 'Parolanızı yenileyin' })).toBeInTheDocument();
      await waitFor(() => expect(window.location.pathname + window.location.hash).toBe('/parola-yenile#bir'));
      unmount();
    }

    renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => unauthorized() } });
    await userEvent.setup().type(await screen.findByLabelText('Yeni parola'), 'yarim');
    act(() => {
      window.location.hash = 'iki';
    });
    await waitFor(() => expect(links).toEqual(['bir', 'bir', 'bir', 'iki']));
    expect(await screen.findByLabelText('Yeni parola')).toHaveValue('');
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
          '/api/users': () => json(200, [{ id: 'u-1', name: 'Derya Akın', email: 'satis@boreas.test', role: 'Satış', status: 'active' }]),
          '/api/users/u-1': () =>
            json(200, {
              id: 'u-1',
              name: 'Derya Akın',
              email: 'satis@boreas.test',
              role: 'Satış',
              organizationName: 'Boreas Mühendislik',
              status: 'active',
              version: 0,
              roleCode: 'satis',
              isSelf: false, passwordReset: null,
            }),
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
        json(200, {
          id,
          name,
          email: 'x@boreas.test',
          role: 'Satış',
          organizationName: 'Boreas Mühendislik',
          status: 'active',
          version: 0,
          roleCode: 'satis',
          isSelf: false, passwordReset: null,
        });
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
