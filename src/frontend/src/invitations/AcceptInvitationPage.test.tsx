import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { API_TIMEOUT_MS } from '../api';
import { callsTo, deferred, headerOf, json, problem, renderWithAuth, unauthorized, type Route } from '../test/auth';
import { AcceptInvitationPage } from './AcceptInvitationPage';

const PREVIEW = { organizationName: 'Boreas Mühendislik', name: 'Murat Kaya', email: 'murat@boreas.test', role: 'Satış' };
const GOOD = 'on-iki-harf-parola';
const invalid = () => problem(404, 'urn:scorecard:invitations:invalid');
const unusable = () => problem(409, 'urn:scorecard:invitations:unusable');
const limited = () => problem(429, 'urn:scorecard:invitations:rate-limited');
const accepted = () => new Response(null, { status: 204 });

/** The page's own requests go to the global fetch; the session's to the client's. */
function render({ preview = () => json(200, PREVIEW), accept = accepted, session = {} }: { preview?: Route; accept?: Route; session?: Record<string, Route> } = {}) {
  const requests = vi.fn((path: string, init: RequestInit) =>
    Promise.resolve(path === '/api/invitations/preview' ? preview(init) : accept(init)),
  );
  vi.stubGlobal('fetch', requests);
  const user = userEvent.setup();
  const view = renderWithAuth(<AcceptInvitationPage token="gizli-kod" />, { routes: { '/api/auth/refresh': () => unauthorized(), ...session } });
  return { user, requests, accepts: () => requests.mock.calls.filter(([path]) => path === '/api/invitations/accept'), ...view };
}

async function typePasswords(user: ReturnType<typeof userEvent.setup>, password: string, repeat = password) {
  const first = await screen.findByLabelText('Parola');
  await user.clear(first);
  await user.type(first, password);
  const second = screen.getByLabelText('Parola (tekrar)');
  await user.clear(second);
  await user.type(second, repeat);
  await user.keyboard('{Enter}');
}

describe('AcceptInvitationPage (spec 0008)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/davet#gizli-kod'));

  it('yükleniyor → form: kurum, ad, e-posta, rol; istek oturum taşımaz, bağlantı gövdede', async () => {
    const answer = deferred<Response>();
    const { requests } = render({ preview: () => answer.promise });
    expect(screen.getByRole('status')).toHaveTextContent('Davet yükleniyor…');
    await act(async () => answer.resolve(json(200, PREVIEW)));

    expect(await screen.findByRole('heading', { level: 1, name: 'Hesabınızı etkinleştirin' })).toBeInTheDocument();
    expect(screen.getByText('Boreas Mühendislik sizi Şirket Karnesi’ne davet etti.')).toBeInTheDocument();
    expect(screen.getAllByRole('definition').map((value) => value.textContent)).toEqual(['Murat Kaya', 'murat@boreas.test', 'Satış']);
    expect(screen.getByLabelText('Parola')).toHaveAccessibleDescription('12–128 karakter');
    const [path, init] = requests.mock.calls[0]!;
    expect(path).not.toContain('gizli-kod');
    expect(JSON.parse(init.body as string)).toEqual({ token: 'gizli-kod' });
    expect(headerOf(init, 'Authorization')).toBeNull();
    expect(init.credentials).toBe('omit');
  });

  it('yalnız klavye: parola → Hesabınız hazır, odak başlıkta → giriş ekranı (AC-11)', async () => {
    const { user, accepts, fetchMock } = render();
    await screen.findByLabelText('Parola');
    await user.tab();
    await waitFor(() => expect(screen.getByLabelText('Parola')).toHaveFocus());
    await user.keyboard(`${GOOD}{Tab}${GOOD}{Tab}{Enter}`);

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Hesabınız hazır' })).toHaveFocus());
    expect(JSON.parse(accepts()[0]![1].body as string)).toEqual({ token: 'gizli-kod', password: GOOD });
    await user.keyboard('{Tab}{Enter}');
    await waitFor(() => expect(window.location.pathname + window.location.hash).toBe('/giris'));
    expect(callsTo(fetchMock, '/api/auth/logout')).toHaveLength(0);
  });

  it.each([
    ['', '', 'Parola', 'Parola yazın.'],
    ['p'.repeat(11), 'p'.repeat(11), 'Parola', 'Parola en az 12 karakter olmalı.'],
    ['p'.repeat(129), 'p'.repeat(129), 'Parola', 'Parola en çok 128 karakter olabilir.'],
    [GOOD, `${GOOD}x`, 'Parola (tekrar)', 'Parolalar aynı değil.'],
  ])('alan hatası: %s / %s → %s "%s"; istek gitmez', async (password, repeat, label, text) => {
    const { user, accepts } = render();
    const first = await screen.findByLabelText('Parola');
    await user.click(first);
    if (password) await user.paste(password);
    await user.click(screen.getByLabelText('Parola (tekrar)'));
    if (repeat) await user.paste(repeat);
    await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }));

    const field = screen.getByLabelText(label);
    expect(field).toBeInvalid();
    await waitFor(() => expect(field).toHaveFocus());
    expect(field.getAttribute('aria-describedby')!.split(' ').map((id) => document.getElementById(id)?.textContent)).toContain(text);
    expect(accepts()).toHaveLength(0);
  });

  it('sunucunun parola hatası da alanın yanında', async () => {
    const { user } = render({ accept: () => json(400, { type: 'urn:scorecard:validation', title: 'x', status: 400, errors: { password: 'too-short' } }) });
    await typePasswords(user, GOOD);

    expect(await screen.findByText('Parola en az 12 karakter olmalı.')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText('Parola')).toHaveFocus());
  });

  it('etkinleştiriliyor: çift tıklama tek istek', async () => {
    const answer = deferred<Response>();
    const { user, accepts } = render({ accept: () => answer.promise });
    await typePasswords(user, GOOD);
    const button = screen.getByRole('button', { name: 'Etkinleştiriliyor…' });
    expect(button).toBeDisabled();
    await user.click(button);
    expect(accepts()).toHaveLength(1);
    await act(async () => answer.resolve(accepted()));
    expect(await screen.findByRole('heading', { name: 'Hesabınız hazır' })).toBeInTheDocument();
  });

  it.each([
    ['geçersiz', invalid, 'Bu davet geçerli değil', 'Kurumunuzun sahibinden yeni bir bağlantı isteyin.'],
    ['kullanılamayan', unusable, 'Bu davet kullanılamıyor', 'Kurumunuzun sahibiyle görüşün.'],
  ])('%s davet, etkinleştirirken: form gider, odak başlıkta', async (_, accept, title, body) => {
    const { user } = render({ accept });
    await typePasswords(user, GOOD);

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: title })).toHaveFocus());
    expect(screen.getByText(body)).toBeInTheDocument();
    expect(screen.queryByLabelText('Parola')).toBeNull();
  });

  it('geçersiz davet, açarken', async () => {
    render({ preview: invalid });
    expect(await screen.findByRole('heading', { level: 1, name: 'Bu davet geçerli değil' })).toBeInTheDocument();
  });

  it('çok fazla deneme ve bağlantı hatası, etkinleştirirken: duyurulur, girilenler durur, yeniden denenir', async () => {
    const answers = [limited(), problem(503, 'urn:x'), accepted()];
    const { user } = render({ accept: () => answers.shift()! });
    await typePasswords(user, GOOD);
    expect(await screen.findByRole('alert')).toHaveTextContent('Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.');
    expect(screen.getByLabelText('Parola')).toHaveValue(GOOD);

    await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Hesap etkinleştirilemedi. Bağlantıda bir sorun oluştu.'));
    await user.click(screen.getByRole('button', { name: 'Hesabı etkinleştir' }));
    expect(await screen.findByRole('heading', { name: 'Hesabınız hazır' })).toBeInTheDocument();
  });

  it('gönderilmeyen denemede önceki bağlantı hatası kalkar', async () => {
    const { user } = render({ accept: () => problem(503, 'urn:x') });
    await typePasswords(user, GOOD);
    await screen.findByText('Hesap etkinleştirilemedi.');
    await user.type(screen.getByLabelText('Parola (tekrar)'), 'x{Enter}');

    expect(await screen.findByText('Parolalar aynı değil.')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('çok fazla deneme ve bağlantı hatası, açarken: Tekrar dene; vekil sunucunun 404 sayfası geçersiz davet sayılmaz', async () => {
    const answers = [limited(), new Response('<html>', { status: 404 }), json(200, PREVIEW)];
    const { user } = render({ preview: () => answers.shift()! });
    expect(await screen.findByRole('alert')).toHaveTextContent('Çok fazla deneme.');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Davet yüklenemedi.'));
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByLabelText('Parola')).toBeInTheDocument();
  });

  it('10 sn yanıt yoksa bağlantı hatası', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    render({
      preview: (init) => new Promise<Response>((_, reject) => init!.signal!.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')))),
    });
    await act(async () => vi.advanceTimersByTime(API_TIMEOUT_MS));
    expect(await screen.findByRole('alert')).toHaveTextContent('Davet yüklenemedi.');
  });

  it('başka biri girişliyse "Giriş yap" önce onu çıkarır; çıkaramazsa söyler (plan, Risks 5)', async () => {
    const logouts = [problem(503, 'urn:x'), accepted()];
    const { user, client } = render({ session: { '/api/auth/refresh': () => json(200, { accessToken: 'a', profile: { name: 'Başka', role: 'Sahip', organizationName: 'Kuzey', permissions: [] } }), '/api/auth/logout': () => logouts.shift()! } });
    await typePasswords(user, GOOD);
    await user.click(await screen.findByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Giriş ekranı açılamadı.');
    expect(window.location.pathname).toBe('/davet');
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));
    await waitFor(() => expect(window.location.pathname).toBe('/giris'));
    expect(client.current).toBeNull();
  });
});
