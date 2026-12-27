import { configure, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { addMonths, formatMonth } from '../months';
import { callsTo, json, problem, renderWithAuth, type Route } from '../test/auth';
import { bodyOf, refusedFields, sentToClose } from '../test/quotes';
import type { PlanPreview } from './quotesApi';
import { WinQuotePage } from './WinQuotePage';

const PREVIEW = '/api/quotes/q-41/win/preview';
const WIN = '/api/quotes/q-41/win';
const SUBMIT = 'Kazanıldı olarak kapat ve işi aç';
const now = sentToClose.thisMonth;
const next = addMonths(now, 1);

const planOf = (amounts: string[], rest: Partial<PlanPreview> = {}): PlanPreview => ({
  lines: amounts.map((amount, i) => ({ period: addMonths(now, i), amount })), total: '395000.50', difference: '0.00', direction: null, ...rest,
});
const equal = planOf(['197500.25', '197500.25']);

/** The page in "Elle", its previews answered in turn; the last answer repeats. */
async function showManual(answers: (() => Response)[], routes: Record<string, Route> = {}) {
  const user = userEvent.setup();
  const queue = [() => json(200, equal), ...answers];
  const view = renderWithAuth(<WinQuotePage id="q-41" />, {
    routes: {
      '/api/quotes/q-41': () => json(200, sentToClose),
      [PREVIEW]: () => (queue.length > 1 ? queue.shift()! : queue[0]!)(),
      ...routes,
    },
  });
  await screen.findByText(formatMonth(next), { selector: 'td' });
  await user.click(screen.getByRole('radio', { name: /Elle/ }));
  return { ...view, user, sent: (url: string) => callsTo(view.fetchMock, url).map(([, init]) => bodyOf(init)) };
}
const rows = () => within(screen.getByRole('region', { name: 'Gelir planı' })).getAllByRole('textbox').length;
const fresh = () => waitFor(() => expect(screen.getByRole('region', { name: 'Gelir planı' })).toHaveAttribute('aria-busy', 'false'));

// A preview waits 300 ms and then for its answer: on a busy machine that is more than the default second.
configure({ asyncUtilTimeout: 5_000 });
vi.setConfig({ testTimeout: 20_000 });

describe('PlanEditor: elle dağıtım (spec 0006)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/teklifler/q-41/kazan'));

  it('görünen planın satırlarıyla başlar; alanlar satırıyla adlandırılır (Req 5, AC-18)', async () => {
    const { sent } = await showManual([() => json(200, equal)]);

    expect(screen.getByLabelText('1. satır, ay')).toHaveValue(now);
    expect(screen.getByLabelText('2. satır, ay')).toHaveValue(next);
    expect(screen.getByLabelText('1. satır, tutar')).toHaveValue('197.500,25');
    expect(screen.getByRole('button', { name: '2. satırı sil' })).toHaveTextContent('Sil');
    await fresh();
    expect(sent(PREVIEW).at(-1)).toEqual({
      version: 6, distribution: 'ELLE', firstMonth: null, count: null,
      lines: [{ month: now, amount: '197500.25' }, { month: next, amount: '197500.25' }],
    });
  });

  it.each([
    ['short', 'eksik', '383000.50', '₺383.000,50'],
    ['over', 'fazla', '407000.50', '₺407.000,50'],
  ] as const)('toplam tutmuyor (%s): fark ve yönü duyurulur, kayıt gitmez, odak farkta (AC-6, AC-18)', async (direction, word, total, shownTotal) => {
    const { user, sent } = await showManual([() => json(200, planOf(['1.00', '1.00'], { total, difference: '12000.00', direction }))]);

    const message = await screen.findByText(`Toplam sözleşme tutarından ₺12.000 ${word}. Tutarları düzeltin; toplam ₺395.000,50 olmalı.`);
    expect(message.closest('[role="status"]')).not.toBeNull();
    expect(screen.getByRole('row', { name: `Toplam ${shownTotal}` })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: SUBMIT }));
    expect(message).toHaveFocus();
    expect(sent(WIN)).toEqual([]);
  });

  it('`1250.50` tahmin edilmez: tutar gitmez, hata alanın yanında, yazılan durur (AC-6)', async () => {
    const { user, sent } = await showManual([() => json(200, equal), () => refusedFields({ 'lines.0.amount': 'required' })]);
    await fresh();
    const amount = screen.getByLabelText('1. satır, tutar');
    await user.clear(amount);
    await user.type(amount, '1250.50');
    await user.click(screen.getByRole('button', { name: SUBMIT }));

    await waitFor(() => expect(amount).toHaveAccessibleDescription('Sıfırdan büyük bir tutar yazın. Örnek: 1.250.000,50'));
    await waitFor(() => expect(amount).toHaveFocus());
    expect(amount).toHaveValue('1250.50');
    expect(sent(PREVIEW).at(-1)).toMatchObject({ lines: [{ month: now, amount: null }, { month: next, amount: '197500.25' }] });
    expect(sent(WIN)).toEqual([]);
  });

  it.each([
    ['duplicate', 'Bu ay planda zaten var. Başka bir ay seçin.'],
    ['out-of-range', 'İlk ay en çok 24 ay sonra, son ay da ilk aydan en çok 59 ay sonra olabilir.'],
    ['past', 'Bu ay ya da sonraki bir ay seçin.'],
  ])('ay hatası: %s', async (reason, message) => {
    await showManual([() => refusedFields({ 'lines.1.month': reason })]);

    await waitFor(() => expect(screen.getByLabelText('2. satır, ay')).toHaveAccessibleDescription(message));
    expect(screen.getByLabelText('1. satır, ay')).toBeValid();
  });

  it('ay ekle ve sil: odak kaybolmaz; yeni boş satır yazılmadan hata almaz; son satır silinemez (AC-18)', async () => {
    const { user, sent } = await showManual([() => refusedFields({ 'lines.2.amount': 'required' })]);

    await user.click(screen.getByRole('button', { name: '+ Ay ekle' }));
    expect(rows()).toBe(3);
    const added = screen.getByLabelText('3. satır, ay');
    expect(added).toHaveFocus();
    expect(added).toHaveValue(addMonths(now, 2));
    await waitFor(() => expect(sent(PREVIEW)).toHaveLength(2));
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.getByLabelText('3. satır, tutar')).toBeValid();

    await user.click(screen.getByRole('button', { name: '1. satırı sil' }));
    expect(screen.getByLabelText('1. satır, ay')).toHaveFocus();
    expect(screen.getByLabelText('1. satır, ay')).toHaveValue(next);
    await user.click(screen.getByRole('button', { name: '2. satırı sil' }));
    expect(screen.getByLabelText('1. satır, ay')).toHaveFocus();
    expect(screen.getByRole('button', { name: '1. satırı sil' })).toBeDisabled();
  });

  it('en çok 60 satır', async () => {
    const { user } = await showManual([() => json(200, equal)]);
    const add = screen.getByRole('button', { name: '+ Ay ekle' });
    for (let i = 2; i < 60; i++) await user.click(add);

    expect(rows()).toBe(60);
    expect(add).toBeDisabled();
  }, 60_000);

  it('ay dönünce yeniden yükleme: geçmiş satır ilerler, tutarlar ve sonraki aylar kalır (AC-14, Req 10)', async () => {
    const later = addMonths(now, 3);
    const reads = [sentToClose, { ...sentToClose, thisMonth: next, version: 8 }];
    const { user, sent } = await showManual([() => json(200, equal)], {
      '/api/quotes/q-41': () => json(200, reads.shift()),
      [WIN]: () => problem(409, 'urn:scorecard:quotes:stale'),
    });
    await user.selectOptions(screen.getByLabelText('2. satır, ay'), later);
    await fresh();
    await user.click(screen.getByRole('button', { name: SUBMIT }));
    await user.click(await screen.findByRole('button', { name: 'Güncel hali yükle' }));

    await waitFor(() => expect(screen.getByLabelText('1. satır, ay')).toHaveValue(next));
    expect(screen.getByLabelText('2. satır, ay')).toHaveValue(later);
    expect(screen.getByRole('radio', { name: /Elle/ })).toBeChecked();
    await waitFor(() =>
      expect(sent(PREVIEW).at(-1)).toMatchObject({
        version: 8, distribution: 'ELLE', lines: [{ month: next, amount: '197500.25' }, { month: later, amount: '197500.25' }],
      }),
    );
  });

  it('yalnız klavyeyle tamamlanır (AC-18)', async () => {
    const { user, sent } = await showManual([() => json(200, equal)], {
      [WIN]: () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 7, job: { id: 'j-3', number: 'İŞ-003' } }),
    });
    screen.getByRole('radio', { name: /Elle/ }).focus();
    await user.tab(); // Kaydet
    await user.tab(); // Geri dön
    await user.tab(); // 1. satır, ay
    await user.tab();
    expect(screen.getByLabelText('1. satır, tutar')).toHaveFocus();
    await user.keyboard('{Control>}a{/Control}100000');
    await user.tab(); // Sil
    await user.tab();
    await user.tab();
    expect(screen.getByLabelText('2. satır, tutar')).toHaveFocus();
    await user.keyboard('{Control>}a{/Control}295000,50');
    await fresh();
    await user.keyboard('{Enter}');

    await waitFor(() => expect(window.location.pathname).toBe('/isler/j-3'));
    expect(sent(WIN)).toEqual([
      { version: 6, distribution: 'ELLE', firstMonth: null, count: null, lines: [{ month: now, amount: '100000' }, { month: next, amount: '295000.50' }] },
    ]);
  });
});
