import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { json, problem, renderWithAuth, type Route } from '../test/auth';
import { setPhone } from '../test/setup';
import { USERS_TIMEOUT_MS } from './usersApi';
import { UsersPage } from './UsersPage';

const USERS = [
  { id: '11111111-1111-1111-1111-111111111111', name: 'Selim Boreas', email: 'sahip@boreas.test', role: 'Sahip', status: 'active' },
  { id: '22222222-2222-2222-2222-222222222222', name: 'Derya Akın', email: 'satis@boreas.test', role: 'Satış', status: 'active' },
  { id: '33333333-3333-3333-3333-333333333333', name: 'Emre Yılmaz', email: 'finans@boreas.test', role: 'Finans', status: 'active' },
  { id: '44444444-4444-4444-4444-444444444444', name: 'Gül Ilgaz', email: 'goruntuleyici@boreas.test', role: 'Görüntüleyici', status: 'active' },
];

const render = (users: Route) => renderWithAuth(<UsersPage />, { routes: { '/api/users': users } });

describe('UsersPage (spec 0003)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/ayarlar/kullanicilar'));

  it('liste: başlık, alt başlık, caption ve sunucunun sırası (AC-1)', async () => {
    render(() => json(200, USERS));

    const table = await screen.findByRole('table', { name: '4 kullanıcı' });
    expect(screen.getByRole('heading', { level: 1, name: 'Kullanıcılar' })).toBeInTheDocument();
    expect(
      screen.getByText('Boreas Mühendislik kurumunun kullanıcıları.'),
    ).toBeInTheDocument();
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows.map((row) => within(row).getAllByRole('cell').map((cell) => cell.textContent))).toEqual(
      USERS.map((user) => [user.name, user.email, user.role, 'Etkin']),
    );
    expect(screen.getByText('Ayarlar — Kullanıcılar')).toBeInTheDocument();
  });

  it('caption, th scope, klavye: ad bağlantısı Enter ile ayrıntıyı açar (AC-11)', async () => {
    const user = userEvent.setup();
    render(() => json(200, USERS));
    const table = await screen.findByRole('table', { name: '4 kullanıcı' });

    const headers = within(table).getAllByRole('columnheader');
    expect(headers.map((header) => header.textContent)).toEqual(['AD SOYAD', 'E-POSTA', 'ROL', 'DURUM']);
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

  it('devre dışı kullanıcı: durum yazıyla; satırı kullanıcı sayfasına gider (spec 0009, AC-9)', async () => {
    render(() => json(200, [USERS[0], { ...USERS[1]!, status: 'disabled' }]));

    const table = await screen.findByRole('table', { name: '2 kullanıcı' });
    expect(within(table).getByText('Devre dışı')).toHaveClass('user-status-disabled');
    expect(within(table).getByRole('link', { name: 'Derya Akın' })).toHaveAttribute('href', `/ayarlar/kullanicilar/${USERS[1]!.id}`);
  });

  describe('davetler (spec 0008, AC-10)', () => {
    const INVITED = { id: 'i-1', name: 'Murat Kaya', email: 'murat@boreas.test', role: 'Satış', status: 'invited' };
    const EXPIRED = { id: 'i-2', name: 'Seda Demir', email: 'seda@boreas.test', role: 'Finans', status: 'invite-expired' };

    it('durum yazıyla görünür; davet satırı davet ayrıntısına gider', async () => {
      render(() => json(200, [USERS[0], INVITED, EXPIRED]));

      const table = await screen.findByRole('table', { name: '3 kullanıcı' });
      const states = within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell')[3]!.textContent);
      expect(states).toEqual(['Etkin', 'Davet edildi', 'Davet süresi doldu']);
      expect(within(table).getByRole('link', { name: 'Murat Kaya' })).toHaveAttribute('href', '/ayarlar/davetler/i-1');
      expect(within(table).getByRole('link', { name: 'Selim Boreas' })).toHaveAttribute('href', `/ayarlar/kullanicilar/${USERS[0]!.id}`);
      expect(screen.getByRole('link', { name: 'Kullanıcı davet et' })).toHaveAttribute('href', '/ayarlar/kullanicilar/davet');
    });

    it('iptalden sonra sonuç bir kez söylenir ve odağı alır', async () => {
      window.history.replaceState('invitation-cancelled', '', '/ayarlar/kullanicilar');
      const { unmount } = render(() => json(200, USERS));

      const result = await screen.findByText('Davet iptal edildi.');
      expect(result).toHaveAttribute('role', 'status');
      await waitFor(() => expect(result).toHaveFocus());
      unmount();
      render(() => json(200, USERS));
      await screen.findByRole('table', { name: '4 kullanıcı' });
      expect(screen.queryByText('Davet iptal edildi.')).toBeNull();
    });
  });
});
