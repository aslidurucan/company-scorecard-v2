import { screen, waitFor, within } from '@testing-library/react';
import userEvent, { type UserEvent } from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { App } from '../App';
import { callsTo, deferred, json, problem, profileOf, renderWithAuth, signedIn, type Route } from '../test/auth';
import { bodyOf, draft, draftDetail, listOf, ownersOfSahip, ownersOfSatis, quoteRoutes, refusedFields, rows, sentDetail } from '../test/quotes';
import { QuoteFormPage } from './QuoteFormPage';

const saved = () => json(201, { id: 'q-46', number: 'TKF-2026-046', version: 1 });
const AMOUNT = 'Tutar (₺, KDV hariç)';
const NOTE = 'Kapsam notu (isteğe bağlı)';

function show(id: string | null, routes: Record<string, Route> = {}) {
  const view = renderWithAuth(<QuoteFormPage id={id} />, {
    routes: {
      '/api/quotes/owners': () => json(200, ownersOfSahip),
      '/api/quotes/q-46': () => json(200, draftDetail),
      '/api/customers?q=Meridyen': () => json(200, [{ id: 'c-1', title: 'Meridyen Tarım' }]),
      ...routes,
    },
  });
  return { ...view, user: userEvent.setup() };
}

async function fill(user: UserEvent, amount = '260.000') {
  await user.type(await screen.findByLabelText('Müşteri'), 'Meridyen');
  await user.click(await screen.findByRole('option', { name: 'Meridyen Tarım' }));
  await user.type(screen.getByLabelText('Başlık'), 'Saha Veri Toplama');
  await user.type(screen.getByLabelText(AMOUNT), amount);
  await user.type(screen.getByLabelText('Geçerlilik tarihi'), '2026-12-31');
}
const save = () => screen.getByRole('button', { name: 'Taslağı kaydet' });

describe('QuoteFormPage (spec 0004)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/teklifler/yeni'));

  it('boş form: başlık, alanlar; sorumlu varsayılanı kendisi (Req 4)', async () => {
    show(null);

    expect(await screen.findByLabelText('Başlık')).toHaveValue('');
    expect(screen.getByRole('heading', { level: 1, name: 'Yeni teklif' })).toBeInTheDocument();
    expect(screen.getByText('Teklif taslak olarak açılır; numarası kaydedilince verilir.')).toBeInTheDocument();
    const owner = screen.getByLabelText('Sorumlu');
    expect(owner).toHaveDisplayValue('Selim Boreas');
    expect(within(owner).getAllByRole('option')).toHaveLength(2);
    expect(screen.getByRole('link', { name: 'Vazgeç' })).toHaveAttribute('href', '/teklifler');
  });

  it('Satış sorumlu alanı görmez', async () => {
    show(null, {
      '/api/auth/refresh': () => signedIn('access-1', profileOf('Satış', 'Derya Akın')),
      '/api/quotes/owners': () => json(200, ownersOfSatis),
    });

    await screen.findByLabelText('Başlık');
    expect(screen.queryByLabelText('Sorumlu')).toBeNull();
  });

  it('yalnız klavye ile yeni teklif açılır; gövde API biçiminde (AC-1, AC-15)', async () => {
    const { user, fetchMock } = show(null, { '/api/quotes': saved });
    (await screen.findByLabelText('Müşteri')).focus();
    await user.keyboard('Meridyen');
    await screen.findByRole('listbox');
    await user.keyboard('{Enter}');
    await user.tab();
    await user.keyboard('Saha Veri Toplama');
    await user.tab();
    await user.keyboard('1.250.000,50');
    await user.tab();
    await user.keyboard('2026-12-31');
    await user.tab();
    await user.keyboard('İki saha');
    await user.tab();
    expect(screen.getByLabelText('Sorumlu')).toHaveFocus();
    await user.tab();
    expect(save()).toHaveFocus();
    await user.keyboard('{Enter}');

    await waitFor(() => expect(window.location.pathname).toBe('/teklifler/q-46'));
    expect(callsTo(fetchMock, '/api/quotes').map(([, init]) => bodyOf(init))).toEqual([
      {
        customerId: 'c-1', customerTitle: null, title: 'Saha Veri Toplama', amount: '1250000.50',
        validUntil: '2026-12-31', note: 'İki saha', ownerId: 'u-selim',
      },
    ]);
  });

  // VERIFY round 1, L-2: the form goes away with its button; the opened quote's heading says where the user is.
  it('kaydedince odak açılan teklifin başlığına gider (AC-15)', async () => {
    const user = userEvent.setup();
    renderWithAuth(<App />, {
      routes: {
        ...quoteRoutes(),
        '/api/quotes': (init) => (init?.method === 'POST' ? saved() : json(200, listOf(rows))),
        '/api/quotes/q-46': () => json(200, draftDetail),
      },
    });
    await screen.findByLabelText('Başlık');
    save().focus();
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.getByRole('heading', { level: 2, name: 'Saha Veri Toplama' })).toHaveFocus());
  });

  it('listeden teklif seçince odak satırda kalır', async () => {
    window.history.replaceState(null, '', '/teklifler');
    const user = userEvent.setup();
    renderWithAuth(<App />, { routes: { ...quoteRoutes(), '/api/quotes/q-46': () => json(200, draftDetail) } });
    const row = await screen.findByRole('link', { name: draft.title });

    await user.click(row);

    await screen.findByRole('heading', { level: 2, name: 'Saha Veri Toplama' });
    expect(row).toHaveFocus();
  });

  it('çift tıklama tek istek; kaydederken düğme kapalı (AC-1)', async () => {
    const { user, fetchMock } = show(null, { '/api/quotes': () => deferred<Response>().promise });
    await fill(user);

    await user.dblClick(save());

    expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(callsTo(fetchMock, '/api/quotes')).toHaveLength(1);
    // Leaving now would hide that the draft was opened (review round 1, L-1).
    expect(screen.queryByRole('link', { name: 'Vazgeç' })).toBeNull();
    expect(screen.getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
  });

  it('hatalı alanlar: her hata alanın yanında, odak ilkinde, girilenler durur (AC-2, AC-15)', async () => {
    const { user, fetchMock } = show(null, {
      '/api/quotes': () => refusedFields({ customer: 'required', title: 'required', amount: 'required', validUntil: 'past', note: 'too-long' }),
    });
    await user.type(await screen.findByLabelText(AMOUNT), '1250.50');
    await user.type(screen.getByLabelText('Geçerlilik tarihi'), '2020-01-01');
    await user.click(save());

    await waitFor(() => expect(screen.getByLabelText('Müşteri')).toHaveFocus());
    expect(screen.getByLabelText('Müşteri')).toHaveAccessibleDescription('Bir müşteri seçin ya da yeni müşteri ekleyin.');
    expect(screen.getByLabelText('Başlık')).toHaveAccessibleDescription('Başlık yazın.');
    expect(screen.getByLabelText(AMOUNT)).toHaveAccessibleDescription('Sıfırdan büyük bir tutar yazın. Örnek: 1.250.000,50');
    expect(screen.getByLabelText('Geçerlilik tarihi')).toHaveAccessibleDescription('Bugün ya da sonraki bir tarih seçin.');
    expect(screen.getByLabelText(NOTE)).toHaveAccessibleDescription('Not en çok 2.000 karakter olabilir.');
    for (const label of ['Müşteri', 'Başlık', AMOUNT, 'Geçerlilik tarihi', NOTE]) expect(screen.getByLabelText(label)).toBeInvalid();
    expect(screen.getByLabelText(AMOUNT)).toHaveValue('1250.50');
    expect(screen.getByLabelText('Geçerlilik tarihi')).toHaveValue('2020-01-01');
    // "1250.50" would be a good amount for the API: it is sent as "no amount", never as a guess.
    expect(bodyOf(callsTo(fetchMock, '/api/quotes')[0]![1])).toMatchObject({ amount: null, customerId: null, customerTitle: null });
  });

  it('kaydedilemedi: söyler, girilenler durur, yeniden denenebilir', async () => {
    const answers = [problem(503, 'urn:scorecard:unavailable'), saved()];
    const { user } = show(null, { '/api/quotes': () => answers.shift()! });
    await fill(user);

    await user.click(save());
    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif kaydedilemedi. Yazdıklarınız duruyor; birazdan tekrar deneyin.');
    expect(screen.getByLabelText('Başlık')).toHaveValue('Saha Veri Toplama');
    expect(screen.getByLabelText('Müşteri')).toHaveValue('Meridyen Tarım');

    await user.click(save());
    await waitFor(() => expect(window.location.pathname).toBe('/teklifler/q-46'));
  });

  it('taslak düzenleme: dolu gelir, sürümle kaydedilir (AC-8)', async () => {
    const { user, fetchMock } = show('q-46', { '/api/quotes/q-46/draft': saved });

    expect(await screen.findByRole('heading', { level: 1, name: 'TKF-2026-046 · Taslağı düzenle' })).toBeInTheDocument();
    expect(screen.getByText('Gönderilene kadar bütün alanlar değiştirilebilir.')).toBeInTheDocument();
    expect(screen.getByLabelText('Müşteri')).toHaveValue('Meridyen Tarım');
    expect(screen.getByLabelText(AMOUNT)).toHaveValue('260.000');
    expect(screen.getByLabelText(NOTE)).toHaveValue('İki saha');
    expect(screen.getByLabelText('Sorumlu')).toHaveDisplayValue('Derya Akın');

    await user.clear(screen.getByLabelText(NOTE));
    await user.click(save());

    await waitFor(() => expect(window.location.pathname).toBe('/teklifler/q-46'));
    const [, init] = callsTo(fetchMock, '/api/quotes/q-46/draft')[0]!;
    expect(init?.method).toBe('PUT');
    expect(bodyOf(init)).toEqual({
      version: 3, customerId: 'c-1', customerTitle: null, title: 'Saha Veri Toplama', amount: '260000',
      validUntil: '2026-12-31', note: '', ownerId: 'u-derya',
    });
  });

  it('rolü değişen sorumlu seçeneklerde kalır (plan 0004, Risks 8)', async () => {
    show('q-46', { '/api/quotes/q-46': () => json(200, { ...draftDetail, ownerId: 'u-emre', owner: 'Emre Yılmaz' }) });

    expect(await screen.findByLabelText('Sorumlu')).toHaveDisplayValue('Emre Yılmaz');
  });

  it('düzenlerken çakışma → Güncel hali yükle (AC-12)', async () => {
    const reads = [draftDetail, { ...draftDetail, title: 'Yeni başlık', version: 4 }];
    const { user } = show('q-46', {
      '/api/quotes/q-46': () => json(200, reads.shift()),
      '/api/quotes/q-46/draft': () => problem(409, 'urn:scorecard:quotes:stale'),
    });
    await screen.findByLabelText('Başlık');

    await user.click(save());
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Teklif bu arada değişti.');
    await user.click(within(alert).getByRole('button', { name: 'Güncel hali yükle' }));

    await waitFor(() => expect(screen.getByLabelText('Başlık')).toHaveValue('Yeni başlık'));
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus(); // review round 1, L-2
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('artık taslak değilse teklifin kendisi açılır (Req 6)', async () => {
    window.history.replaceState(null, '', '/teklifler/q-41/duzenle');
    show('q-41', { '/api/quotes/q-41': () => json(200, sentDetail) });

    await waitFor(() => expect(window.location.pathname).toBe('/teklifler/q-41'));
  });

  it('bulunamadı, yetki yok, yüklenemedi', async () => {
    const missing = show('q-46', { '/api/quotes/q-46': () => problem(404, 'urn:scorecard:not-found') });
    expect(await screen.findByRole('heading', { name: 'Teklif bulunamadı' })).toBeInTheDocument();
    missing.unmount();

    const denied = show(null, { '/api/quotes/owners': () => problem(403, 'urn:scorecard:authz:forbidden') });
    expect(await screen.findByRole('heading', { name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
    denied.unmount();

    const answers = [problem(500, 'x'), json(200, ownersOfSahip)];
    const { user } = show(null, { '/api/quotes/owners': () => answers.shift()! });
    expect(await screen.findByRole('alert')).toHaveTextContent('Form yüklenemedi');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByLabelText('Başlık')).toBeInTheDocument();
  });
});
