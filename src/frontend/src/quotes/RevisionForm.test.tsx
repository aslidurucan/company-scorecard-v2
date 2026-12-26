import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { callsTo, json, problem, renderWithAuth, type Route } from '../test/auth';
import { bodyOf, refusedFields, sentDetail, vegaDetail } from '../test/quotes';
import { QuoteDetail } from './QuoteDetail';

const PATH = '/api/quotes/q-41/revisions';

async function openForm(routes: Record<string, Route> = {}) {
  const user = userEvent.setup();
  const view = renderWithAuth(<QuoteDetail id="q-41" onChanged={() => undefined} />, {
    routes: { '/api/quotes/q-41': () => json(200, sentDetail), ...routes },
  });
  await user.click(await screen.findByRole('button', { name: 'Revizyon ekle' }));
  return { ...view, user, form: within(screen.getByRole('region', { name: 'Revizyon ekle' })) };
}

describe('RevisionForm (spec 0004, Req 7)', () => {
  it('son sürümle dolu, not boş; numara bir sonraki; ayrıntıdaki düğmeler gizli', async () => {
    const { form } = await openForm();

    expect(form.getByRole('heading', { name: 'Yeni sürüm: R3' })).toHaveFocus();
    expect(form.getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('395.000,50');
    expect(form.getByLabelText('Geçerlilik tarihi')).toHaveValue('2026-12-28');
    expect(form.getByLabelText('Bu sürümde ne değişti?')).toHaveValue('');
    expect(screen.queryByRole('button', { name: 'Revizyon ekle' })).toBeNull();
  });

  it('yalnız klavye ile kaydedilir; sonra güncel hal görünür (AC-9, AC-15)', async () => {
    const reads = [sentDetail, { ...vegaDetail, version: 7 }];
    const { user, fetchMock } = await openForm({
      '/api/quotes/q-41': () => json(200, reads.shift()),
      [PATH]: () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 7 }),
    });

    await user.tab();
    await user.clear(screen.getByLabelText('Tutar (₺, KDV hariç)'));
    await user.keyboard('380.000');
    await user.tab();
    expect(screen.getByLabelText('Geçerlilik tarihi')).toHaveFocus();
    await user.tab();
    await user.keyboard('Eğitim çıktı');
    await user.tab();
    expect(screen.getByRole('button', { name: 'Revizyonu kaydet' })).toHaveFocus();
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('region', { name: 'Revizyon ekle' })).toBeNull());
    expect(await screen.findByText('Revizyonda')).toBeInTheDocument();
    expect(callsTo(fetchMock, PATH).map(([, init]) => bodyOf(init))).toEqual([
      { version: 6, amount: '380000', validUntil: '2026-12-28', note: 'Eğitim çıktı' },
    ]);
  });

  it('notsuz revizyon: hata alanın yanında, odak orada, girilenler durur (AC-9, AC-15)', async () => {
    const { user, form } = await openForm({ [PATH]: () => refusedFields({ note: 'required' }) });
    const amount = form.getByLabelText('Tutar (₺, KDV hariç)');
    await user.clear(amount);
    await user.type(amount, '380.000');

    await user.click(form.getByRole('button', { name: 'Revizyonu kaydet' }));

    const note = form.getByLabelText('Bu sürümde ne değişti?');
    await waitFor(() => expect(note).toHaveFocus());
    expect(note).toBeInvalid();
    expect(note).toHaveAccessibleDescription('Bu sürümde ne değiştiğini yazın.');
    expect(amount).toHaveValue('380.000');
  });

  it('Vazgeç formu kapatır, istek gitmez', async () => {
    const { user, form, fetchMock } = await openForm();

    await user.click(form.getByRole('button', { name: 'Vazgeç' }));

    expect(screen.queryByRole('region', { name: 'Revizyon ekle' })).toBeNull();
    expect(screen.getByRole('heading', { level: 2 })).toHaveFocus();
    expect(callsTo(fetchMock, PATH)).toHaveLength(0);
  });

  it('çakışma ve kaydedilemedi: yazılanlar durur (AC-12, AC-14)', async () => {
    const answers = [problem(503, 'urn:scorecard:unavailable'), problem(409, 'urn:scorecard:quotes:stale')];
    const { user, form } = await openForm({ [PATH]: () => answers.shift()! });
    await user.type(form.getByLabelText('Bu sürümde ne değişti?'), 'Ödeme bölündü');
    const save = form.getByRole('button', { name: 'Revizyonu kaydet' });

    await user.click(save);
    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif kaydedilemedi. Yazdıklarınız duruyor; birazdan tekrar deneyin.');
    await user.click(save);
    expect(await screen.findByText(/Teklif bu arada değişti/)).toBeInTheDocument();
    expect(form.getByLabelText('Bu sürümde ne değişti?')).toHaveValue('Ödeme bölündü');
  });
});
