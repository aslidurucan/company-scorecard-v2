import { act, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { json, problem, renderWithAuth, type Route } from '../test/auth';
import { setPhone } from '../test/setup';
import { USERS_TIMEOUT_MS } from './usersApi';
import { UsersPage } from './UsersPage';

const USERS = [
  { id: '11111111-1111-1111-1111-111111111111', name: 'Selim Boreas', email: 'sahip@boreas.test', role: 'Sahip' },
  { id: '22222222-2222-2222-2222-222222222222', name: 'Derya Akın', email: 'satis@boreas.test', role: 'Satış' },
  { id: '33333333-3333-3333-3333-333333333333', name: 'Emre Yılmaz', email: 'finans@boreas.test', role: 'Finans' },
  { id: '44444444-4444-4444-4444-444444444444', name: 'Gül Ilgaz', email: 'goruntuleyici@boreas.test', role: 'Görüntüleyici' },
];

const render = (users: Route) => renderWithAuth(<UsersPage />, { routes: { '/api/users': users } });

describe('UsersPage (spec 0003)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/ayarlar/kullanicilar'));

  it('liste: başlık, alt başlık, caption ve sunucunun sırası (AC-1)', async () => {
    render(() => json(200, USERS));

    const table = await screen.findByRole('table', { name: '4 kullanıcı' });
    expect(screen.getByRole('heading', { level: 1, name: 'Kullanıcılar' })).toBeInTheDocument();
    expect(
      screen.getByText('Boreas Mühendislik kurumunun kullanıcıları. Davet ve rol değişikliği yakında.'),
    ).toBeInTheDocument();
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows.map((row) => within(row).getAllByRole('cell').map((cell) => cell.textContent))).toEqual(
      USERS.map((user) => [user.name, user.email, user.role]),
    );
    expect(screen.getByText('Ayarlar — Kullanıcılar')).toBeInTheDocument();
  });

  it('caption, th scope, klavye: ad bağlantısı Enter ile ayrıntıyı açar (AC-11)', async () => {
    const user = userEvent.setup();
    render(() => json(200, USERS));
    const table = await screen.findByRole('table', { name: '4 kullanıcı' });

    const headers = within(table).getAllByRole('columnheader');
    expect(headers.map((header) => header.textContent)).toEqual(['AD SOYAD', 'E-POSTA', 'ROL']);
    headers.forEach((header) => expect(header).toHaveAttribute('scope', 'col'));

    const link = within(table).getByRole('link', { name: 'Derya Akın' });
    link.focus();
    await user.keyboard('{Enter}');
    expect(window.location.pathname).toBe('/ayarlar/kullanicilar/22222222-2222-2222-2222-222222222222');
  });

  it('yükleniyor: tablo satırlarının yerinde iskelet (AC-10)', async () => {
    let answer!: (response: Response) => void;
    render(() => new Promise<Response>((resolve) => (answer = resolve)));

    expect(await screen.findByRole('status')).toHaveTextContent('Kullanıcılar yükleniyor…');
    expect(screen.getAllByTestId('skeleton-row')).toHaveLength(4);
    expect(screen.queryByRole('table', { name: /kullanıcı$/ })).toBeNull();

    await act(async () => answer(json(200, USERS)));
    expect(await screen.findByRole('table', { name: '4 kullanıcı' })).toBeInTheDocument();
  });

  it('hata → Tekrar dene (AC-10, AC-11 role=alert)', async () => {
    const user = userEvent.setup();
    const answers = [problem(500, 'urn:x'), json(200, USERS)];
    render(() => answers.shift()!);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Kullanıcılar yüklenemedi');
    expect(alert).toHaveTextContent('Bağlantıda bir sorun oluştu. Birazdan tekrar deneyin.');

    await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('table', { name: '4 kullanıcı' })).toBeInTheDocument();
  });

  it('hata: 10 sn zaman aşımı', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      render((init) => new Promise<Response>((_, reject) =>
        init?.signal?.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')))));
      await screen.findByRole('status');
      await act(async () => vi.advanceTimersByTime(USERS_TIMEOUT_MS));
      expect(await screen.findByRole('alert')).toHaveTextContent('Kullanıcılar yüklenemedi');
    } finally {
      vi.useRealTimers();
    }
  });

  it('403 → yetki yok (AC-4)', async () => {
    render(() => problem(403, 'urn:scorecard:authz:forbidden'));

    expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: "Karne'ye dön" })).toHaveAttribute('href', '/');
    expect(screen.queryByRole('table')).toBeNull();
  });

  it('390 px: tablo kendi kutusunda kayar (AC-11)', async () => {
    setPhone(true);
    render(() => json(200, USERS));

    const table = await screen.findByRole('table', { name: '4 kullanıcı' });
    expect(table.parentElement).toHaveClass('table-box'); // .table-box { overflow-x: auto } (styles.css)
  });
});
