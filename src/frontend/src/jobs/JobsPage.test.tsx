import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { json, problem, renderWithAuth, type Route } from '../test/auth';
import { hat, jobsOf, pano, panel } from '../test/jobs';
import { JobsPage } from './JobsPage';

const show = (route: Route, routes: Record<string, Route> = {}) => renderWithAuth(<JobsPage />, { routes: { '/api/jobs': route, ...routes } });

describe('JobsPage (spec 0006)', () => {
  it('liste: alanlar ve sıra; görülemeyen sorumlu yazılmaz (AC-11, AC-16)', async () => {
    show(() => json(200, jobsOf([panel, pano, hat])));

    const table = await screen.findByRole('table', { name: '3 iş' });
    expect(within(table).getAllByRole('columnheader').map((header) => header.textContent)).toEqual(['İŞ', 'MÜŞTERİ', 'SÖZLEŞME TUTARI', 'DAĞITIM', 'DURUM']);
    for (const header of within(table).getAllByRole('columnheader')) expect(header).toHaveAttribute('scope', 'col');
    const cells = within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell').map((cell) => cell.textContent));
    expect(cells).toEqual([
      ['Kontrol Paneli YenilemeİŞ-003 · Derya Akın', 'Liman İşletmesi', '₺285.000', '5 eşit taksit', 'AKTİF'],
      ['Pano BakımıİŞ-002', 'Kuzey Enerji', '₺300.000,50', 'Tek seferlik', 'AKTİF'],
      ['Hat Devreye AlmaİŞ-001 · Selim Boreas', 'Doruk Gıda', '₺640.000', 'Elle, 4 ay', 'AKTİF'],
    ]);
    expect(screen.getByRole('link', { name: panel.title })).toHaveAttribute('href', '/isler/j-3');
    expect(screen.getByText('Tüm tutarlar KDV hariç')).toBeInTheDocument();
  });

  it('Daha fazla göster sonrakileri ekler; hata satırları silmez (AC-16)', async () => {
    const user = userEvent.setup();
    const pages = [problem(500, 'x'), json(200, jobsOf([hat], { count: 3 }))];
    show(() => json(200, jobsOf([panel, pano], { count: 3, next: '2' })), { '/api/jobs?before=2': () => pages.shift()! });

    await user.click(await screen.findByRole('button', { name: 'Daha fazla göster' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Sonraki işler yüklenemedi.');
    expect(screen.getAllByRole('row')).toHaveLength(3);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Daha fazla göster' })).toHaveFocus());
    await user.click(screen.getByRole('button', { name: 'Daha fazla göster' }));
    expect(await screen.findByRole('link', { name: hat.title })).toBeInTheDocument();
    expect(screen.getAllByRole('row')).toHaveLength(4);
    expect(screen.queryByRole('button', { name: 'Daha fazla göster' })).toBeNull();
    await waitFor(() => expect(screen.getByRole('link', { name: hat.title })).toHaveFocus()); // the first new row (AC-18)
  });

  it('yükleniyor (AC-17)', async () => {
    show(() => new Promise<Response>(() => undefined));

    expect(await screen.findByRole('status')).toHaveTextContent('İşler yükleniyor…');
    expect(screen.getAllByTestId('skeleton-row').length).toBeGreaterThan(0);
  });

  it('boş (AC-17)', async () => {
    show(() => json(200, jobsOf([])));

    expect(await screen.findByRole('heading', { level: 2, name: 'Henüz iş yok' })).toBeInTheDocument();
    expect(screen.getByText('Bir teklif kazanıldığında işi burada açılır.')).toBeInTheDocument();
    expect(screen.queryByRole('table')).toBeNull();
  });

  it('hata → Tekrar dene (AC-17)', async () => {
    const user = userEvent.setup();
    const answers = [problem(503, 'x'), json(200, jobsOf([panel]))];
    show(() => answers.shift()!);

    expect(await screen.findByRole('alert')).toHaveTextContent('İşler yüklenemedi');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('link', { name: panel.title })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  });

  it('403 → yetki yok (AC-17)', async () => {
    show(() => problem(403, 'x'));

    expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
  });
});
