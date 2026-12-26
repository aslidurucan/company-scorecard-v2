import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { callsTo, deferred, json, problem, renderWithAuth, type Route } from '../test/auth';
import { CustomerPicker, type CustomerChoice } from './CustomerPicker';

const vega = { id: 'c-2', title: 'Vega Lojistik' };
const liman = { id: 'c-3', title: 'Vega Liman İşletmesi' };

function show(routes: Record<string, Route>) {
  const chosen = vi.fn<(choice: CustomerChoice | null) => void>();
  const submitted = vi.fn();
  function Host() {
    const [value, setValue] = useState<CustomerChoice | null>(null);
    return (
      <form
        onSubmit={(event) => {
          event.preventDefault();
          submitted();
        }}
      >
        <CustomerPicker
          value={value}
          onChange={(choice) => {
            chosen(choice);
            setValue(choice);
          }}
        />
        <button type="submit">kaydet</button>
      </form>
    );
  }
  const view = renderWithAuth(<Host />, { routes });
  return { ...view, chosen, submitted, input: screen.getByRole('combobox', { name: 'Müşteri' }), user: userEvent.setup() };
}
const optionTexts = async () => (await screen.findAllByRole('option')).map((option) => option.textContent);

describe('CustomerPicker (spec 0004, Req 3; AC-4)', () => {
  it('ok tuşları ve Enter seçer; form gönderilmez (AC-15)', async () => {
    const { input, user, chosen, submitted, fetchMock } = show({ '/api/customers?q=Vega': () => json(200, [vega, liman]) });

    await user.type(input, 'Vega');
    expect(await optionTexts()).toEqual(['Vega Lojistik', 'Vega Liman İşletmesi', '+ “Vega” adıyla yeni müşteri ekle']);
    expect(input).toHaveAttribute('aria-expanded', 'true');
    expect(callsTo(fetchMock, '/api/customers?q=Vega')).toHaveLength(1); // one search, not one per key

    await user.keyboard('{ArrowUp}');
    expect(screen.getAllByRole('option')[2]).toHaveAttribute('aria-selected', 'true');
    await user.keyboard('{ArrowDown}{ArrowDown}');
    const active = screen.getByRole('option', { selected: true });
    expect(active).toHaveTextContent('Vega Liman İşletmesi');
    expect(input).toHaveAttribute('aria-activedescendant', active.id);
    await user.keyboard('{Enter}');

    expect(chosen).toHaveBeenLastCalledWith(liman);
    expect(input).toHaveValue('Vega Liman İşletmesi');
    expect(input).toHaveAttribute('aria-expanded', 'false');
    expect(submitted).not.toHaveBeenCalled();
  });

  it('yeni müşteri: seçilince söyler; metin değişince seçim düşer', async () => {
    const { input, user, chosen } = show({ '/api/customers?q=Yeni+Ltd': () => json(200, []) });

    await user.type(input, ' Yeni Ltd');
    await user.click(await screen.findByRole('option', { name: '+ “Yeni Ltd” adıyla yeni müşteri ekle' }));
    expect(chosen).toHaveBeenLastCalledWith({ id: null, title: 'Yeni Ltd' });
    expect(screen.getByText('Yeni müşteri, teklifle birlikte kaydedilir.')).toBeInTheDocument();
    expect(input).toHaveFocus();

    await user.type(input, 'x');
    expect(chosen).toHaveBeenLastCalledWith(null);
  });

  it('aynı unvan (Türkçe harf ve boşluk farkıyla) varken yeni müşteri önerilmez', async () => {
    const { input, user } = show({ '/api/customers?q=inci++g%C4%B1da': () => json(200, [{ id: 'c-9', title: 'İnci Gıda' }]) });

    await user.type(input, 'inci  gıda');
    expect(await optionTexts()).toEqual(['İnci Gıda']);
  });

  it('Esc kapatır; geç gelen arama yanıtı listeyi açmaz', async () => {
    const slow = deferred<Response>();
    const { input, user, submitted } = show({ '/api/customers?q=Ve': () => json(200, [vega]), '/api/customers?q=Vega': () => slow.promise });
    await user.type(input, 'Ve');
    await screen.findAllByRole('option');
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('listbox')).toBeNull();

    await user.type(input, 'ga');
    await new Promise((resolve) => setTimeout(resolve, 250)); // the search is on its way
    await user.keyboard('{Enter}');
    expect(submitted).not.toHaveBeenCalled();
    await user.tab();
    slow.resolve(json(200, [vega]));
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.queryByRole('listbox')).toBeNull();
  });

  it('arama yapılamazsa söyler, unvanla eklenebilir', async () => {
    const { input, user } = show({ '/api/customers?q=Vega': () => problem(503, 'urn:scorecard:unavailable') });

    await user.type(input, 'Vega');
    expect(await optionTexts()).toEqual(['+ “Vega” adıyla yeni müşteri ekle']);
    expect(screen.getByText('Müşteriler aranamadı. Tekrar yazın ya da unvanla ekleyin.')).toBeInTheDocument();
  });
});
