import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { API_TIMEOUT_MS } from '../api';
import { callsTo, deferred, headerOf, json, problem, renderWithAuth, signedIn, unauthorized, type Route } from '../test/auth';
import { ResetPasswordPage } from './ResetPasswordPage';

const PREVIEW = { organizationName: 'Boreas Mühendislik', name: 'Derya Akın', email: 'satis@boreas.test' };
const GOOD = 'on-iki-harf-parola';
const FAILED = 'Parola kaydedilemedi. Bağlantıda bir sorun oluştu. Birazdan tekrar deneyin.';
const invalid = () => problem(404, 'urn:scorecard:password-resets:invalid');
const limited = () => problem(429, 'urn:scorecard:password-resets:rate-limited');
const saved = () => new Response(null, { status: 204 });
const silent: Route = (init) =>
  new Promise<Response>((_, reject) => init!.signal!.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError'))));

/** The page's own requests go to the global fetch; the session's to the client's. */
function render({ preview = () => json(200, PREVIEW), complete = saved, session = {} }: { preview?: Route; complete?: Route; session?: Record<string, Route> } = {}) {
  const requests = vi.fn((path: string, init: RequestInit) =>
    Promise.resolve(path === '/api/password-resets/preview' ? preview(init) : complete(init)),
  );
  vi.stubGlobal('fetch', requests);
  const user = userEvent.setup({ advanceTimers: (ms) => vi.isFakeTimers() && vi.advanceTimersByTime(ms) });
  const view = renderWithAuth(<ResetPasswordPage token="gizli-kod" />, { routes: { '/api/auth/refresh': () => unauthorized(), ...session } });
  return { user, requests, saves: () => requests.mock.calls.filter(([path]) => path === '/api/password-resets/complete'), ...view };
}

async function typePasswords(user: ReturnType<typeof userEvent.setup>, password = GOOD, repeat = password) {
  await user.click(await screen.findByLabelText('Yeni parola'));
  await user.paste(password);
  await user.click(screen.getByLabelText('Yeni parola (tekrar)'));
  await user.paste(repeat);
  await user.keyboard('{Enter}');
}

describe('ResetPasswordPage (spec 0011)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/parola-yenile#gizli-kod'));

  it('yükleniyor → form: ad, e-posta, kurum; istek oturum taşımaz, bağlantı gövdede', async () => {
    const answer = deferred<Response>();
    const { requests } = render({ preview: () => answer.promise });
    expect(screen.getByRole('status')).toHaveTextContent('Bağlantı kontrol ediliyor…');
    await act(async () => answer.resolve(json(200, PREVIEW)));

    expect(await screen.findByRole('heading', { level: 1, name: 'Parolanızı yenileyin' })).toBeInTheDocument();
    expect(screen.getByText('Yeni parolanızı kaydedince bütün cihazlardaki oturumlarınız kapanır.')).toBeInTheDocument();
    expect(screen.getAllByRole('term').map((term) => term.textContent)).toEqual(['Ad soyad', 'E-posta', 'Kurum']);
    expect(screen.getAllByRole('definition').map((value) => value.textContent)).toEqual(['Derya Akın', 'satis@boreas.test', 'Boreas Mühendislik']);
    expect(screen.getByLabelText('Yeni parola')).toHaveAccessibleDescription('12–128 karakter');
    const [path, init] = requests.mock.calls[0]!;
    expect(path).not.toContain('gizli-kod');
    expect(JSON.parse(init.body as string)).toEqual({ token: 'gizli-kod' });
    expect(headerOf(init, 'Authorization')).toBeNull();
    expect(init.credentials).toBe('omit');
  });

  it('yalnız klavye: parola → Parolanız yenilendi, odak başlıkta → giriş ekranı', async () => {
    const { user, saves } = render();
    await screen.findByLabelText('Yeni parola');
    await user.tab();
    expect(screen.getByLabelText('Yeni parola')).toHaveFocus();
    await user.keyboard(`${GOOD}{Tab}${GOOD}{Tab}{Enter}`);

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Parolanız yenilendi' })).toHaveFocus());
    expect(screen.getByText('Artık yeni parolanızla girebilirsiniz.')).toBeInTheDocument();
    expect(JSON.parse(saves()[0]![1].body as string)).toEqual({ token: 'gizli-kod', password: GOOD });
    await user.keyboard('{Tab}{Enter}');
    await waitFor(() => expect(window.location.pathname + window.location.hash).toBe('/giris'));
  });

  it('bu tarayıcıda biri girişliyse "Giriş yap" önce onu çıkarır', async () => {
    const { user, fetchMock } = render({ session: { '/api/auth/refresh': () => signedIn() } });
    await typePasswords(user);
    await user.click(await screen.findByRole('button', { name: 'Giriş yap' }));
    await waitFor(() => expect(window.location.pathname).toBe('/giris'));
    expect(callsTo(fetchMock, '/api/auth/logout')).toHaveLength(1);
  });

  it.each([
    ['p'.repeat(11), 'p'.repeat(11), 'Yeni parola', 'Parola en az 12 karakter olmalı.'],
    ['p'.repeat(129), 'p'.repeat(129), 'Yeni parola', 'Parola en çok 128 karakter olabilir.'],
    [GOOD, `${GOOD}x`, 'Yeni parola (tekrar)', 'Parolalar aynı değil.'],
  ])('alan hatası: %s / %s → %s "%s"; istek gitmez (AC-7)', async (password, repeat, label, text) => {
    const { user, saves } = render();
    await typePasswords(user, password, repeat);

    const field = screen.getByLabelText(label);
    expect(field).toBeInvalid();
    await waitFor(() => expect(field).toHaveFocus());
    expect(field.getAttribute('aria-describedby')!.split(' ').map((id) => document.getElementById(id)?.textContent)).toContain(text);
    expect(saves()).toHaveLength(0);
  });

  it.each([12, 128])('%i karakter gönderilir (AC-7)', async (length) => {
    const { user, saves } = render();
    await typePasswords(user, 'p'.repeat(length));
    expect(await screen.findByRole('heading', { name: 'Parolanız yenilendi' })).toBeInTheDocument();
    expect(saves()).toHaveLength(1);
  });

  it('kaydediliyor: çift tıklama tek istek', async () => {
    const answer = deferred<Response>();
    const { user, saves } = render({ complete: () => answer.promise });
    await typePasswords(user);
    const button = screen.getByRole('button', { name: 'Kaydediliyor…' });
    expect(button).toBeDisabled();
    await user.dblClick(button);
    expect(saves()).toHaveLength(1);
    await act(async () => answer.resolve(saved()));
    expect(await screen.findByRole('heading', { name: 'Parolanız yenilendi' })).toBeInTheDocument();
  });

  it('geçersiz bağlantı, açarken: form ve "Giriş yap" yok', async () => {
    render({ preview: invalid });
    expect(await screen.findByRole('heading', { level: 1, name: 'Bu bağlantı geçerli değil' })).toBeInTheDocument();
    expect(
      screen.getByText('Kurumunuzun sahibinden yeni bir bağlantı isteyin. Kurumun tek sahibi sizseniz ürünü size kuran kişiyle görüşün.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button')).toBeNull();
  });

  it('geçersiz bağlantı, kaydederken: odak başlıkta; "yenilenmiş olabilir" denmez', async () => {
    const { user } = render({ complete: invalid });
    await typePasswords(user);
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Bu bağlantı geçerli değil' })).toHaveFocus());
    expect(screen.queryByLabelText('Yeni parola')).toBeNull();
  });

  it('çok fazla deneme: duyurulur, girilenler durur, yeniden denenir', async () => {
    const answers = [limited(), saved()];
    const { user } = render({ complete: () => answers.shift()! });
    await typePasswords(user);
    expect(await screen.findByRole('alert')).toHaveTextContent('Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.');
    expect(screen.getByLabelText('Yeni parola')).toHaveValue(GOOD);
    await user.click(screen.getByRole('button', { name: 'Parolayı kaydet' }));
    expect(await screen.findByRole('heading', { name: 'Parolanız yenilendi' })).toBeInTheDocument();
  });

  it('belirsiz sonuç: yanıt alınamadı, araya sınır girdi, bağlantı artık geçersiz → "yenilenmiş olabilir" ve Giriş yap', async () => {
    const answers: Route[] = [() => Promise.reject(new TypeError('Failed to fetch')), limited, invalid];
    const { user } = render({ complete: (init) => answers.shift()!(init) });
    await typePasswords(user);
    expect(await screen.findByRole('alert')).toHaveTextContent(FAILED);
    await user.click(screen.getByRole('button', { name: 'Parolayı kaydet' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Çok fazla deneme.'));
    await user.click(screen.getByRole('button', { name: 'Parolayı kaydet' }));

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Parolanız yenilenmiş olabilir' })).toHaveFocus());
    expect(
      screen.getByText('Önceki denemenin sonucu alınamadı. Yeni parolanızla girmeyi deneyin; olmazsa kurumunuzun sahibinden yeni bir bağlantı isteyin.'),
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Giriş yap' })).toBeInTheDocument();
  });

  it('bağlantı hatası, açarken: Tekrar dene; vekil sunucunun 404 sayfası geçersiz bağlantı sayılmaz', async () => {
    const answers = [limited(), new Response('<html>', { status: 404 }), json(200, PREVIEW)];
    const { user } = render({ preview: () => answers.shift()! });
    expect(await screen.findByRole('alert')).toHaveTextContent('Çok fazla deneme.');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Bağlantı kontrol edilemedi. Bağlantıda bir sorun oluştu.'));
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByLabelText('Yeni parola')).toBeInTheDocument();
  });

  it('10 sn yanıt yoksa bağlantı hatası', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    render({ preview: silent });
    await act(async () => vi.advanceTimersByTime(API_TIMEOUT_MS));
    expect(await screen.findByRole('alert')).toHaveTextContent('Bağlantı kontrol edilemedi.');
  });
});
