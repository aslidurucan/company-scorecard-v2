import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { callsTo, deferred, json, problem, renderWithAuth, type Route } from '../test/auth';
import {
  abandonedDetail,
  bodyOf,
  draftDetail,
  draftToClose,
  lostDetail,
  refusedFields,
  revisedToClose,
  sentDetail,
  sentToClose,
  vegaDetail,
  wonDetail,
} from '../test/quotes';
import { QuoteDetail } from './QuoteDetail';
import type { QuoteDetail as Quote } from './quotesApi';

const SEND = 'Gönderildi olarak işaretle';

function show(quote: Quote, routes: Record<string, Route> = {}) {
  const onChanged = vi.fn();
  const view = renderWithAuth(<QuoteDetail id={quote.id} onChanged={onChanged} />, {
    routes: { [`/api/quotes/${quote.id}`]: () => json(200, quote), ...routes },
  });
  return { ...view, onChanged };
}
const panel = () => screen.findByRole('region', { name: 'Teklif ayrıntısı' });
const buttons = (region: HTMLElement) =>
  [...within(region).queryAllByRole('link'), ...within(region).queryAllByRole('button')].map((element) => element.textContent);

describe('sonuçlandırma (spec 0006)', () => {
  const WIN_HINT = 'Kazanıldı demek için önce son sürümü gönderildi olarak işaretleyin.';

  it.each([
    ['TASLAK', draftToClose, ['Vazgeçildi'], false],
    ['GÖNDERİLDİ', sentToClose, ['Kazanıldı', 'Kaybedildi', 'Vazgeçildi'], false],
    ['REVİZYONDA', revisedToClose, ['Kaybedildi', 'Vazgeçildi'], true],
    ['Finans', { ...sentToClose, actions: [], outcomes: [] }, [], false],
  ] as const)('sonuç düğmeleri: %s (AC-17)', async (_, quote, expected, hint) => {
    show(quote as Quote);

    const offered = buttons(await panel()).filter((label) => ['Kazanıldı', 'Kaybedildi', 'Vazgeçildi'].includes(label ?? ''));
    expect(offered).toEqual(expected);
    expect(screen.queryByRole('heading', { name: 'Sonuçlandır' }) !== null).toBe(expected.length > 0);
    expect(screen.queryByText(WIN_HINT) !== null).toBe(hint);
  });

  it('Kazanıldı dağıtım sayfasına gider', async () => {
    show(sentToClose);

    expect(within(await panel()).getByRole('link', { name: 'Kazanıldı' })).toHaveAttribute('href', '/teklifler/q-41/kazan');
  });

  it.each([
    ['kazanılan', wonDetail, ['Vega Lojistik', '₺395.000,50 (KDV hariç)', 'Kazanıldı', '01.12.2026', 'Derya Akın'], ['İŞ-003 işini aç']],
    ['kaybedilen', lostDetail, ['Vega Lojistik', '₺395.000,50 (KDV hariç)', 'Kaybedildi', '01.12.2026', 'Fiyat', 'Rakip yüzde on düşüktü', 'Derya Akın'], []],
    ['vazgeçilen', abandonedDetail, ['Vega Lojistik', '₺395.000,50 (KDV hariç)', 'Vazgeçildi', '01.12.2026', 'Derya Akın'], []],
  ])('%s: sonuç bilgisi görünür, hiçbir işlem yok (AC-17)', async (_, quote, values, links) => {
    show(quote);

    const region = await panel();
    expect(within(region).getAllByRole('definition').map((value) => value.textContent)).toEqual(values);
    expect(within(region).getByText('Sonuçlandı')).toBeInTheDocument();
    expect(within(region).queryByText('Geçerlilik')).toBeNull();
    expect(buttons(region)).toEqual(links);
  });

  it('kazanılan teklif işine bağlanır', async () => {
    show(wonDetail);

    expect(within(await panel()).getByRole('link', { name: 'İŞ-003 işini aç' })).toHaveAttribute('href', '/isler/j-3');
  });

  it('kaybedildi: yalnız klavye; ayrıntı kapanmış haliyle kalır, liste tazelenir (AC-18)', async () => {
    const user = userEvent.setup();
    const reads = [sentToClose, lostDetail];
    const { fetchMock, onChanged } = show(sentToClose, {
      '/api/quotes/q-41': () => json(200, reads.shift()),
      '/api/quotes/q-41/lose': () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 7 }),
    });
    within(await panel()).getByRole('button', { name: 'Kaybedildi' }).focus();
    await user.keyboard('{Enter}');

    expect(screen.getByRole('heading', { level: 3, name: 'Teklif kaybedildi' })).toHaveFocus();
    expect(screen.queryByRole('heading', { name: 'Sonuçlandır' })).toBeNull();
    await user.tab();
    await user.selectOptions(screen.getByLabelText('Kayıp nedeni'), 'Fiyat');
    await user.tab();
    await user.keyboard('Rakip yüzde on düşüktü');
    await user.tab();
    expect(screen.getByRole('button', { name: 'Kaybedildi olarak kapat' })).toHaveFocus();
    await user.keyboard('{Enter}');

    expect(await screen.findByText('Sonuçlandı')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Teklif kaybedildi' })).toBeNull();
    expect(screen.getByRole('heading', { level: 2 })).toHaveFocus();
    expect(callsTo(fetchMock, '/api/quotes/q-41/lose').map(([, init]) => bodyOf(init))).toEqual([
      { version: 6, reason: 'FIYAT', note: 'Rakip yüzde on düşüktü' },
    ]);
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it('Geri dön formu kapatır, odak ayrıntıda kalır', async () => {
    const user = userEvent.setup();
    show(draftToClose);
    await user.click(within(await panel()).getByRole('button', { name: 'Vazgeçildi' }));
    await user.click(screen.getByRole('button', { name: 'Geri dön' }));

    expect(screen.queryByRole('region', { name: 'Tekliften vazgeçildi' })).toBeNull();
    expect(screen.getByRole('heading', { level: 2 })).toHaveFocus();
    expect(screen.getByRole('button', { name: 'Vazgeçildi' })).toBeEnabled();
  });

  it.each([
    ['503', () => problem(503, 'x'), () => screen.getByRole('button', { name: 'Kaybedildi olarak kapat' })],
    ['409', () => problem(409, 'urn:scorecard:quotes:stale'), () => screen.getByRole('alert')],
    ['404', () => problem(404, 'x'), () => screen.getByRole('heading', { name: 'Teklif bulunamadı' })],
    ['403', () => problem(403, 'x'), () => screen.getByText('Teklif yüklenemedi')],
  ])('kayıp kaydı %s: odak kaybolmaz (AC-18)', async (_, answer, target) => {
    const user = userEvent.setup();
    const slow = deferred<Response>();
    show(sentToClose, { '/api/quotes/q-41/lose': () => slow.promise });
    await user.click(within(await panel()).getByRole('button', { name: 'Kaybedildi' }));
    screen.getByRole('button', { name: 'Kaybedildi olarak kapat' }).focus();
    await user.keyboard('{Enter}');
    await waitFor(() => expect(document.body).toHaveFocus());

    slow.resolve(answer());
    await waitFor(() => expect(target()).toHaveFocus());
  });

  it('kayıt sürerken odağını taşıyan kullanıcının odağı yerinde kalır (AC-18)', async () => {
    const user = userEvent.setup();
    const slow = deferred<Response>();
    show(sentToClose, { '/api/quotes/q-41/lose': () => slow.promise });
    await user.click(within(await panel()).getByRole('button', { name: 'Kaybedildi' }));
    await user.click(screen.getByRole('button', { name: 'Kaybedildi olarak kapat' }));
    const note = screen.getByLabelText('Not (isteğe bağlı)');
    note.focus();

    slow.resolve(problem(503, 'x'));
    await screen.findByRole('alert');
    expect(note).toHaveFocus();
  });

  it('çakışma: uyarı; Güncel hali yükle son hali getirir (AC-14)', async () => {
    const user = userEvent.setup();
    const reads = [sentToClose, { ...revisedToClose, version: 7 }];
    const { onChanged } = show(sentToClose, {
      '/api/quotes/q-41': () => json(200, reads.shift()),
      '/api/quotes/q-41/abandon': () => problem(409, 'urn:scorecard:quotes:stale'),
    });
    await user.click(within(await panel()).getByRole('button', { name: 'Vazgeçildi' }));
    await user.click(screen.getByRole('button', { name: 'Vazgeçildi olarak kapat' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Teklif bu arada değişti.');
    expect(onChanged).not.toHaveBeenCalled();
    await user.click(within(alert).getByRole('button', { name: 'Güncel hali yükle' }));
    expect(await screen.findByText(WIN_HINT)).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Tekliften vazgeçildi' })).toBeNull();
  });
});

describe('QuoteDetail (spec 0004)', () => {
  it('ayrıntı ve revizyon geçmişi: en yeni önce, hepsi görünür (AC-14)', async () => {
    show(vegaDetail);

    const region = await panel();
    expect(region).toHaveTextContent('TKF-2026-041 · R2');
    expect(within(region).getAllByRole('definition').map((value) => value.textContent)).toEqual([
      'Vega Lojistik', '₺395.000,50 (KDV hariç)', 'Revizyonda', '28.12.2026', 'Derya Akın',
    ]);
    const history = screen.getByRole('region', { name: 'Revizyon geçmişi' });
    expect(within(history).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'R2₺395.000,50 · Ödeme 3 taksite bölündü28.11.2026 · geçerlilik 28.12.2026',
      'R1₺420.000 · Kapsamdan saha eğitimi çıktı21.11.2026 · geçerlilik 21.12.2026',
      'R0₺450.000 · Kapsam notu yok12.11.2026 · geçerlilik 12.12.2026',
    ]);
  });

  it.each([
    ['TASLAK', draftDetail, ['Düzenle', SEND], true],
    ['GÖNDERİLDİ', sentDetail, ['Revizyon ekle'], false],
    ['REVİZYONDA', vegaDetail, ['Revizyon ekle', SEND], true],
    ['Finans', { ...vegaDetail, actions: [] }, [], false],
  ] as const)('düğmeler: %s', async (_, quote, expected, hint) => {
    show(quote as Quote);

    expect(buttons(await panel())).toEqual(expected);
    expect(screen.queryByText('Bu işlem yalnız durumu değiştirir, müşteriye e-posta gitmez.') !== null).toBe(hint);
  });

  it('süresi dolmuş: geçerlilik yanında yazar', async () => {
    show({ ...sentDetail, expired: true });

    expect(await panel()).toHaveTextContent('28.12.2026 — süresi doldu');
  });

  it('gönder: yalnız klavye; tek istek, güncel hal okunur, odak ayrıntıda (AC-15)', async () => {
    const user = userEvent.setup();
    const reads = [vegaDetail, sentDetail];
    const { fetchMock, onChanged } = show(vegaDetail, {
      '/api/quotes/q-41': () => json(200, reads.shift()),
      '/api/quotes/q-41/send': () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 6 }),
    });
    await panel();

    await user.tab();
    await user.tab();
    expect(screen.getByRole('button', { name: SEND })).toHaveFocus();
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('button', { name: SEND })).toBeNull());
    expect(await panel()).toHaveTextContent('Gönderildi');
    expect(screen.getByRole('heading', { level: 2 })).toHaveFocus();
    expect(callsTo(fetchMock, '/api/quotes/q-41/send').map(([, init]) => bodyOf(init))).toEqual([{ version: 5 }]);
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it('gönderirken düğme kapalı, çift tıklama tek istek', async () => {
    const user = userEvent.setup();
    const { fetchMock } = show(vegaDetail, { '/api/quotes/q-41/send': () => deferred<Response>().promise });

    await user.dblClick(within(await panel()).getByRole('button', { name: SEND }));

    expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(callsTo(fetchMock, '/api/quotes/q-41/send')).toHaveLength(1);
  });

  it.each([
    ['taslak', draftDetail, 'Geçerlilik tarihi geçmiş. Önce taslağı düzenleyip tarihi güncelleyin.'],
    ['revizyonda', vegaDetail, 'Geçerlilik tarihi geçmiş. Önce yeni bir revizyonla tarihi güncelleyin.'],
  ])('süresi dolmuş gönderilemez, ne yapılacağı yazar (%s; Req 5)', async (_, quote, message) => {
    const user = userEvent.setup();
    show(quote, { [`/api/quotes/${quote.id}/send`]: () => refusedFields({ validUntil: 'past' }) });

    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    expect(await screen.findByRole('alert')).toHaveTextContent(message);
  });

  it('gönderme ulaşılamazsa söyler, düğme yeniden açılır', async () => {
    const user = userEvent.setup();
    show(vegaDetail, { '/api/quotes/q-41/send': () => problem(503, 'urn:scorecard:unavailable') });

    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif işaretlenemedi. Birazdan tekrar deneyin.');
    expect(screen.getByRole('button', { name: SEND })).toBeEnabled();
  });

  it.each(['urn:scorecard:quotes:stale', 'urn:scorecard:quotes:invalid-state'])('çakışma → Güncel hali yükle (%s; AC-12)', async (type) => {
    const user = userEvent.setup();
    const reads = [vegaDetail, sentDetail];
    const { onChanged } = show(vegaDetail, {
      '/api/quotes/q-41': () => json(200, reads.shift()),
      '/api/quotes/q-41/send': () => problem(409, type),
    });

    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Teklif bu arada değişti. Değişikliğiniz kaydedilmedi; güncel hali yükleyip tekrar deneyin.');

    await user.click(within(alert).getByRole('button', { name: 'Güncel hali yükle' }));
    await waitFor(() => expect(screen.queryByRole('button', { name: SEND })).toBeNull());
    expect(screen.queryByRole('alert')).toBeNull();
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it('güncel hal okunurken düğmeler kapalı; eski tutarla revizyon formu açılamaz (AC-12; review round 1, M-1)', async () => {
    const user = userEvent.setup();
    const second = deferred<Response>();
    const reads = [json(200, vegaDetail), second.promise];
    show(vegaDetail, {
      '/api/quotes/q-41': () => reads.shift()!,
      '/api/quotes/q-41/send': () => problem(409, 'urn:scorecard:quotes:stale'),
    });
    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    await user.click(await screen.findByRole('button', { name: 'Güncel hali yükle' }));

    expect(screen.getByRole('button', { name: SEND })).toBeDisabled();
    expect(screen.getByRole('status')).toHaveTextContent('Teklif yükleniyor…');
    await user.click(screen.getByRole('button', { name: 'Revizyon ekle' }));
    expect(screen.queryByRole('region', { name: 'Revizyon ekle' })).toBeNull();

    second.resolve(json(200, { ...vegaDetail, version: 6, revisions: [{ ...vegaDetail.revisions[0]!, number: 3, amount: '410000.00' }, ...vegaDetail.revisions] }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Revizyon ekle' })).toBeEnabled());
    expect(screen.queryByRole('status')).toBeNull();
    await user.click(screen.getByRole('button', { name: 'Revizyon ekle' }));
    expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('410.000');
  });

  it('gönderirken ekrandan ayrılınca da liste tazelenir (review round 1, L-1)', async () => {
    const user = userEvent.setup();
    const answer = deferred<Response>();
    const { onChanged, unmount } = show(vegaDetail, { '/api/quotes/q-41/send': () => answer.promise });
    await user.click(within(await panel()).getByRole('button', { name: SEND }));

    unmount();
    answer.resolve(json(200, { id: 'q-41', number: 'TKF-2026-041', version: 6 }));

    await waitFor(() => expect(onChanged).toHaveBeenCalledTimes(1));
  });

  it('hata → Tekrar dene', async () => {
    const user = userEvent.setup();
    const answers = [problem(500, 'x'), json(200, vegaDetail)];
    show(vegaDetail, { '/api/quotes/q-41': () => answers.shift()! });

    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif yüklenemedi');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await panel()).toBeInTheDocument();
  });
});
