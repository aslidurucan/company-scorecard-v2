import { configure, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { callsTo, deferred, json, problem, renderWithAuth, type Route } from '../test/auth';
import { bodyOf, refusedFields, revisedToClose, sentToClose, twoMonths, wonDetail } from '../test/quotes';
import { WinQuotePage } from './WinQuotePage';

const QUOTE = '/api/quotes/q-41';
const PREVIEW = '/api/quotes/q-41/win/preview';
const WIN = '/api/quotes/q-41/win';
/** The server's month, whatever the computer's clock says (Req 10). */
const NOW = sentToClose.thisMonth;
const SUBMIT = 'Kazanıldı olarak kapat ve işi aç';
const FAILED = 'İş açılamadı. Seçimleriniz duruyor; birazdan tekrar deneyin.';
const threeMonths = {
  lines: ['2026-12', '2027-01', '2027-02'].map((period, i) => ({ period, amount: i === 2 ? '131666.84' : '131666.83' })),
  total: '395000.50', difference: '0.00', direction: null,
};
const won = () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 7, job: { id: 'j-3', number: 'İŞ-003' } });

const show = (routes: Record<string, Route> = {}) =>
  renderWithAuth(<WinQuotePage id="q-41" />, {
    routes: { [QUOTE]: () => json(200, sentToClose), [PREVIEW]: () => json(200, twoMonths), [WIN]: won, ...routes },
  });
const plan = () => screen.getByRole('region', { name: 'Gelir planı' });
const planRows = () => within(plan()).getAllByRole('row').slice(1).map((row) => row.textContent);
const planShown = () => waitFor(() => expect(plan()).toHaveAttribute('aria-busy', 'false'));
const submit = () => screen.getByRole('button', { name: SUBMIT });
const bodies = (fetchMock: ReturnType<typeof show>['fetchMock'], url: string) => callsTo(fetchMock, url).map(([, init]) => bodyOf(init));

// A preview waits 300 ms and then for its answer: on a busy machine that is more than the default second.
configure({ asyncUtilTimeout: 5_000 });
vi.setConfig({ testTimeout: 20_000 });

/** The whole value at once: typed key by key, a slow machine would preview what is half typed. */
const setCount = (value: string) => fireEvent.change(screen.getByLabelText('Taksit sayısı'), { target: { value } });
/** The preview answered by the count it asks for. */
const byCount = (answers: Record<string, () => Response | Promise<Response>>): Route => (init) => answers[(bodyOf(init) as { count: string }).count]!();

describe('WinQuotePage (spec 0006)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/teklifler/q-41/kazan'));

  it('açılış: 2 taksit, bu ay; plan sunucudan (AC-17)', async () => {
    const { fetchMock } = show();

    expect(await screen.findByText('TKF-2026-041 · R2 · Depo Otomasyon Sistemi · Vega Lojistik')).toBeInTheDocument();
    await planShown();
    expect(planRows()).toEqual(['Aralık 2026₺197.500,25', 'Ocak 2027₺197.500,25', 'Toplam₺395.000,50']);
    expect(screen.getByRole('radio', { name: /Eşit taksit/ })).toBeChecked();
    expect(screen.getByLabelText('Taksit sayısı')).toHaveValue('2');
    expect(screen.getByLabelText('İlk ay')).toHaveValue(NOW);
    expect(within(screen.getByLabelText('İlk ay')).getAllByRole('option').at(-1)).toHaveTextContent('Aralık 2028');
    expect(screen.getByText('Yuvarlama farkı son taksite eklenir.')).toBeInTheDocument();
    expect(screen.getByText('₺395.000,50 (KDV hariç)')).toBeInTheDocument();
    expect(bodies(fetchMock, PREVIEW)).toEqual([{ version: 6, distribution: 'ESIT_TAKSIT', firstMonth: NOW, count: '2', lines: null }]);
  });

  it('ay sunucudan gelir; yeniden yükleyince geçmiş ay ilerler (Req 10)', async () => {
    const user = userEvent.setup();
    const reads = [{ ...sentToClose, thisMonth: '2031-05' }, { ...sentToClose, thisMonth: '2031-06', version: 8 }];
    show({ [QUOTE]: () => json(200, reads.shift()), [WIN]: () => problem(409, 'urn:scorecard:quotes:stale') });

    expect(await screen.findByLabelText('İlk ay')).toHaveDisplayValue('Mayıs 2031');
    expect(within(screen.getByLabelText('İlk ay')).getAllByRole('option')).toHaveLength(25);
    await planShown();
    await user.click(submit());
    await user.click(await screen.findByRole('button', { name: 'Güncel hali yükle' }));

    await waitFor(() => expect(screen.getByLabelText('İlk ay')).toHaveDisplayValue('Haziran 2031'));
    expect(within(screen.getByLabelText('İlk ay')).queryByRole('option', { name: 'Mayıs 2031' })).toBeNull();
  });

  it.each([
    ['400', () => refusedFields({ count: 'out-of-range' }), '2 ile 60 arasında bir sayı yazın.'],
    ['503', () => problem(503, 'urn:scorecard:unavailable'), 'Plan hesaplanamadı. Birazdan tekrar deneyin.'],
  ])('önizleme %s: plan artık beklenmiyor, bölge meşgul değil (AC-18)', async (_, answer, message) => {
    const slow = deferred<Response>();
    show({ [PREVIEW]: () => slow.promise });
    await screen.findByRole('button', { name: SUBMIT });
    expect(plan()).toHaveAttribute('aria-busy', 'true');

    slow.resolve(answer());
    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(plan()).toHaveAttribute('aria-busy', 'false');

    setCount('5');
    expect(plan()).toHaveAttribute('aria-busy', 'true');
  });

  it('kaydet: ekrandaki plan gider, iş ayrıntısına gider; çift tıklama tek istek (AC-3, AC-4, AC-8)', async () => {
    const user = userEvent.setup();
    const answer = deferred<Response>();
    const { fetchMock } = show({ [WIN]: () => answer.promise });
    await screen.findByRole('button', { name: SUBMIT });
    await planShown();

    await user.dblClick(submit());
    answer.resolve(won());

    await waitFor(() => expect(window.location.pathname).toBe('/isler/j-3'));
    expect(callsTo(fetchMock, WIN)).toHaveLength(1);
    expect(bodies(fetchMock, WIN)).toEqual(bodies(fetchMock, PREVIEW));
  });

  it.each([
    ['503: Kaydet düğmesinde', () => problem(503, 'urn:scorecard:unavailable'), () => submit()],
    ['409: uyarıda', () => problem(409, 'urn:scorecard:quotes:stale'), () => screen.getByRole('alert')],
  ])('kapalı düğme odağı bırakır; yanıttan sonra odak %s (AC-18)', async (_, answer, target) => {
    const user = userEvent.setup();
    const slow = deferred<Response>();
    show({ [WIN]: () => slow.promise });
    await screen.findByRole('button', { name: SUBMIT });
    await planShown();
    submit().focus();
    await user.keyboard('{Enter}');
    await waitFor(() => expect(document.body).toHaveFocus());

    slow.resolve(answer());
    await screen.findByRole('alert');
    await waitFor(() => expect(target()).toHaveFocus());
  });

  it('kaydediliyor: düğme kapalı', async () => {
    const user = userEvent.setup();
    show({ [WIN]: () => deferred<Response>().promise });
    await screen.findByRole('button', { name: SUBMIT });
    await planShown();

    await user.click(submit());

    expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
  });

  it('tek seferlik: ay alanı, taksit sayısı yok', async () => {
    const user = userEvent.setup();
    const { fetchMock } = show();
    await user.click(await screen.findByRole('radio', { name: /Tek seferlik/ }));

    await waitFor(() => expect(bodies(fetchMock, PREVIEW)).toEqual([{ version: 6, distribution: 'TEK_SEFERLIK', firstMonth: NOW, count: null, lines: null }]));
    expect(screen.getByLabelText('Ay')).toBeInTheDocument();
    expect(screen.queryByLabelText('Taksit sayısı')).toBeNull();
    expect(screen.queryByText('Yuvarlama farkı son taksite eklenir.')).toBeNull();
  });

  it('eski önizlemeyle kaydetmez: ilk basış planı getirir ve odağı taşır, ikincisi kaydeder (AC-8)', async () => {
    const user = userEvent.setup();
    const { fetchMock } = show({ [PREVIEW]: byCount({ 2: () => json(200, twoMonths), 3: () => json(200, threeMonths) }) });
    await screen.findByRole('button', { name: SUBMIT });
    await planShown();

    setCount('3');
    fireEvent.click(submit()); // before the pause is over

    await waitFor(() => expect(plan()).toHaveFocus());
    expect(planRows()).toHaveLength(4);
    expect(screen.getByText('Plan güncellendi. Kontrol edip yeniden kaydedin.')).toBeInTheDocument();
    expect(callsTo(fetchMock, WIN)).toHaveLength(0);
    expect(callsTo(fetchMock, PREVIEW)).toHaveLength(2);

    await user.click(submit());
    await waitFor(() => expect(window.location.pathname).toBe('/isler/j-3'));
    expect(bodies(fetchMock, WIN)).toEqual([bodies(fetchMock, PREVIEW)[1]]);
  });

  it('yalnız son önizlemenin yanıtı sayılır; yazarken tek istek gider', async () => {
    const slow = deferred<Response>();
    const { fetchMock } = show({ [PREVIEW]: byCount({ 2: () => slow.promise, 3: () => json(200, threeMonths) }) });
    await waitFor(() => expect(callsTo(fetchMock, PREVIEW)).toHaveLength(1));

    setCount('1');
    setCount('3');
    await planShown();
    slow.resolve(json(200, twoMonths));
    await new Promise((resolve) => setTimeout(resolve, 20));

    expect(planRows()).toHaveLength(4);
    expect(callsTo(fetchMock, PREVIEW)).toHaveLength(2);
  });

  it('önizleme 400 ve 409 kendi metnini gösterir; kayıt gitmez (AC-8, AC-18)', async () => {
    const { fetchMock } = show({
      [PREVIEW]: byCount({
        2: () => json(200, twoMonths),
        61: () => refusedFields({ count: 'out-of-range' }),
        4: () => problem(409, 'urn:scorecard:quotes:stale'),
      }),
    });
    await screen.findByRole('button', { name: SUBMIT });
    await planShown();

    const count = screen.getByLabelText('Taksit sayısı');
    setCount('61');
    fireEvent.click(submit());
    await waitFor(() => expect(count).toHaveAccessibleDescription('2 ile 60 arasında bir sayı yazın.'));
    await waitFor(() => expect(count).toHaveFocus());
    expect(planRows()).toEqual(['Toplam—']);

    setCount('4');
    submit().focus();
    fireEvent.click(submit());
    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif bu arada değişti.');
    await waitFor(() => expect(screen.getByRole('alert')).toHaveFocus()); // the button was never disabled here
    expect(callsTo(fetchMock, WIN)).toHaveLength(0);
  });

  it('bölünemeyen tutar: daha az taksit ister', async () => {
    show({ [PREVIEW]: () => refusedFields({ count: 'too-small' }) });

    expect(await screen.findByText('Tutar bu kadar taksite bölünemiyor. Daha az taksit yazın.')).toBeInTheDocument();
    expect(screen.getByLabelText('Taksit sayısı')).toBeInvalid();
    expect(screen.getByLabelText('Taksit sayısı')).not.toHaveFocus(); // the user pressed nothing yet
  });

  it('yazarken boş kalan sayı hata değildir', async () => {
    const { fetchMock } = show({ [PREVIEW]: byCount({ 2: () => json(200, twoMonths), '': () => refusedFields({ count: 'required' }) }) });
    await screen.findByLabelText('Taksit sayısı');
    setCount('');

    await waitFor(() => expect(bodies(fetchMock, PREVIEW).at(-1)).toMatchObject({ count: '' }));
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.getByLabelText('Taksit sayısı')).toBeValid();
  });

  it('basışta önizleme alınamazsa kaydedilemedi metni; seçimler durur', async () => {
    const user = userEvent.setup();
    const { fetchMock } = show({ [PREVIEW]: () => problem(503, 'urn:scorecard:unavailable') });
    expect(await screen.findByText('Plan hesaplanamadı. Birazdan tekrar deneyin.')).toBeInTheDocument();

    await user.click(submit());

    expect(await screen.findByRole('alert')).toHaveTextContent(FAILED);
    expect(screen.getByLabelText('Taksit sayısı')).toHaveValue('2');
    expect(callsTo(fetchMock, WIN)).toHaveLength(0);
  });

  it('kaydedilemedi: duyurulur, düğme yeniden açılır', async () => {
    const user = userEvent.setup();
    show({ [WIN]: () => problem(503, 'urn:scorecard:unavailable') });
    await screen.findByRole('button', { name: SUBMIT });
    await planShown();

    await user.click(submit());

    expect(await screen.findByRole('alert')).toHaveTextContent(FAILED);
    expect(submit()).toBeEnabled();
  });

  it('çakışma dağıtımı korur: Güncel hali yükle tutarı yeniler (AC-14)', async () => {
    const user = userEvent.setup();
    const newer = { ...sentToClose, version: 8, revisions: [{ ...sentToClose.revisions[0]!, number: 3, amount: '410000.00' }, ...sentToClose.revisions] };
    const reads = [sentToClose, newer];
    const { fetchMock } = show({
      [QUOTE]: () => json(200, reads.shift()),
      [PREVIEW]: () => json(200, threeMonths),
      [WIN]: () => problem(409, 'urn:scorecard:quotes:stale'),
    });
    const count = await screen.findByLabelText('Taksit sayısı');
    await user.clear(count);
    await user.type(count, '3');
    await planShown();
    await user.click(submit());

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Teklif bu arada değişti. Değişikliğiniz kaydedilmedi; güncel hali yükleyip tekrar deneyin.');
    await user.click(within(alert).getByRole('button', { name: 'Güncel hali yükle' }));

    expect(await screen.findByText('₺410.000 (KDV hariç)')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
    expect(screen.getByLabelText('Taksit sayısı')).toHaveValue('3');
    await waitFor(() => expect(bodies(fetchMock, PREVIEW).at(-1)).toMatchObject({ version: 8, count: '3' }));
  });

  it('süresi dolmuş: uyarır, engellemez (Req 1)', async () => {
    show({ [QUOTE]: () => json(200, { ...sentToClose, expired: true }) });

    expect(
      await screen.findByText('Teklifin geçerliliği 28.12.2026 tarihinde doldu. Müşteri bu tutarı yine de onayladıysa devam edin.'),
    ).toBeInTheDocument();
    expect(submit()).toBeEnabled();
  });

  it.each([
    ['revizyonda', revisedToClose],
    ['zaten kazanılmış', wonDetail],
  ])('kazanılamaz: %s teklif (AC-17)', async (_, quote) => {
    show({ [QUOTE]: () => json(200, quote) });

    expect(await screen.findByRole('heading', { level: 2, name: 'Bu teklif kazanıldı olarak kapatılamaz.' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Teklifi aç' })).toHaveAttribute('href', '/teklifler/q-41');
    expect(screen.queryByRole('button', { name: SUBMIT })).toBeNull();
  });

  it.each([
    ['durum uymuyor', 409, 'urn:scorecard:quotes:invalid-state', 'Bu teklif kazanıldı olarak kapatılamaz.'],
    ['bulunamadı', 404, 'x', 'Teklif bulunamadı'],
    ['yetki yok', 403, 'x', 'Bu sayfayı görme yetkiniz yok'],
  ])('kayıtta %s: kendi ekranı, odak başlığında (AC-17, AC-18)', async (_, status, type, heading) => {
    const user = userEvent.setup();
    show({ [WIN]: () => problem(status, type) });
    await screen.findByRole('button', { name: SUBMIT });
    await planShown();

    await user.click(submit());

    const title = await screen.findByRole('heading', { name: heading });
    await waitFor(() => expect(title).toHaveFocus());
  });

  it('yazarken önizleme formu kaldırırsa odak yeni başlığa; menüdeki odak yerinde kalır (AC-18)', async () => {
    const answers = () => byCount({ 2: () => json(200, twoMonths), 3: () => problem(404, 'x') });
    const first = show({ [PREVIEW]: answers() });
    (await screen.findByLabelText('Taksit sayısı')).focus();
    await planShown();
    setCount('3');
    const title = await screen.findByRole('heading', { name: 'Teklif bulunamadı' });
    await waitFor(() => expect(title).toHaveFocus());
    first.unmount();

    show({ [PREVIEW]: answers() });
    await screen.findByLabelText('Taksit sayısı');
    await planShown();
    const back = screen.getByRole('link', { name: '← Teklif Hattı' });
    back.focus();
    setCount('3');
    await screen.findByRole('heading', { name: 'Teklif bulunamadı' });
    expect(back).toHaveFocus();
  });

  it.each([
    [404, 'Teklif bulunamadı'],
    [403, 'Bu sayfayı görme yetkiniz yok'],
  ])('teklif %s, önizleme %s → kendi ekranı (AC-17)', async (status, heading) => {
    const first = show({ [QUOTE]: () => problem(status, 'x') });
    expect(await screen.findByRole('heading', { name: heading })).toBeInTheDocument();
    first.unmount();

    show({ [PREVIEW]: () => problem(status, 'x') });
    expect(await screen.findByRole('heading', { name: heading })).toBeInTheDocument();
  });

  it('yükleniyor, hata → Tekrar dene', async () => {
    const user = userEvent.setup();
    const slow = deferred<Response>();
    const answers = [slow.promise, json(200, sentToClose)];
    show({ [QUOTE]: () => answers.shift()! });
    expect(await screen.findByRole('status')).toHaveTextContent('Teklif yükleniyor…');

    slow.resolve(problem(500, 'x'));
    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif yüklenemedi');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('button', { name: SUBMIT })).toBeInTheDocument();
  });
});
