import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { callsTo, deferred, json, problem, renderWithAuth, type Route } from '../test/auth';
import { bodyOf, refusedFields, sentToClose } from '../test/quotes';
import { OutcomeForm } from './OutcomeForm';

const LOSE = '/api/quotes/q-41/lose';
const ABANDON = '/api/quotes/q-41/abandon';
const saved = () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 7 });

async function show(outcome: 'lose' | 'abandon', routes: Record<string, Route> = {}) {
  const onAnswer = vi.fn();
  const onSaved = vi.fn();
  const view = renderWithAuth(<OutcomeForm quote={sentToClose} outcome={outcome} onAnswer={onAnswer} onSaved={onSaved} onCancel={vi.fn()} />, { routes });
  await screen.findByRole('heading', { level: 3 });
  return { ...view, onAnswer, onSaved };
}

describe('OutcomeForm (spec 0006)', () => {
  it('kayıp formu: nedenler, geri alınamaz uyarısı (AC-17)', async () => {
    await show('lose');

    expect(screen.getAllByRole('option').map((option) => option.textContent)).toEqual(['Seçin', 'Fiyat', 'Rakip', 'Zamanlama', 'Diğer']);
    expect(screen.getByText('Bu sonuç geri alınamaz.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kaybedildi olarak kapat' })).toBeEnabled();
  });

  it('neden seçilmedi: hata alana bağlı, odak ilk hatalı alanda, yazılan not durur (AC-2, AC-18)', async () => {
    const user = userEvent.setup();
    const { fetchMock, onAnswer } = await show('lose', { [LOSE]: () => refusedFields({ reason: 'required' }) });

    await user.type(screen.getByLabelText('Not (isteğe bağlı)'), 'Bütçe kalmadı');
    await user.click(screen.getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    const reason = screen.getByLabelText('Kayıp nedeni');
    await waitFor(() => expect(reason).toHaveFocus());
    expect(reason).toHaveAccessibleDescription('Bir kayıp nedeni seçin.');
    expect(reason).toBeInvalid();
    expect(screen.getByLabelText('Not (isteğe bağlı)')).toHaveValue('Bütçe kalmadı');
    expect(callsTo(fetchMock, LOSE).map(([, init]) => bodyOf(init))).toEqual([{ version: 6, reason: null, note: 'Bütçe kalmadı' }]);
    expect(onAnswer).not.toHaveBeenCalled();
  });

  it('uzun not reddedilir, ne yapılacağı yazar (AC-2)', async () => {
    const user = userEvent.setup();
    await show('abandon', { [ABANDON]: () => refusedFields({ note: 'too-long' }) });

    await user.click(screen.getByRole('button', { name: 'Vazgeçildi olarak kapat' }));

    await waitFor(() => expect(screen.getByLabelText('Not (isteğe bağlı)')).toHaveFocus());
    expect(screen.getByLabelText('Not (isteğe bağlı)')).toHaveAccessibleDescription('Not en çok 500 karakter olabilir.');
  });

  it('vazgeçme: neden sorulmaz, notsuz kapanır; yalnız klavye (AC-2, AC-18)', async () => {
    const user = userEvent.setup();
    const { fetchMock, onAnswer, onSaved } = await show('abandon', { [ABANDON]: saved });
    expect(screen.queryByLabelText('Kayıp nedeni')).toBeNull();
    expect(screen.getByText('Kazanma oranına girmez.')).toBeInTheDocument();

    expect(screen.getByRole('heading', { name: 'Tekliften vazgeçildi' })).toHaveFocus();
    await user.tab();
    await user.tab();
    await user.keyboard('{Enter}');

    await waitFor(() => expect(onSaved).toHaveBeenCalledTimes(1));
    expect(onAnswer).toHaveBeenCalledWith(expect.objectContaining({ kind: 'ok' }));
    expect(callsTo(fetchMock, ABANDON).map(([, init]) => bodyOf(init))).toEqual([{ version: 6, note: '' }]);
  });

  it('kaydediliyor: düğme kapalı, çift tıklama tek istek', async () => {
    const user = userEvent.setup();
    const { fetchMock } = await show('abandon', { [ABANDON]: () => deferred<Response>().promise });

    await user.dblClick(screen.getByRole('button', { name: 'Vazgeçildi olarak kapat' }));

    expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(callsTo(fetchMock, ABANDON)).toHaveLength(1);
  });

  it('kaydedilemedi: duyurulur, seçimler durur', async () => {
    const user = userEvent.setup();
    await show('lose', { [LOSE]: () => problem(503, 'urn:scorecard:unavailable') });

    await user.selectOptions(screen.getByLabelText('Kayıp nedeni'), 'Rakip');
    await user.click(screen.getByRole('button', { name: 'Kaybedildi olarak kapat' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Sonuç kaydedilemedi. Seçimleriniz duruyor; birazdan tekrar deneyin.');
    expect(screen.getByLabelText('Kayıp nedeni')).toHaveDisplayValue('Rakip');
    expect(screen.getByRole('button', { name: 'Kaybedildi olarak kapat' })).toBeEnabled();
  });
});
