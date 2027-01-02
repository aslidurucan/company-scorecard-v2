import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { App } from '../App';
import { setPhone } from '../test/setup';
import { callsTo, deferred, json, problem, renderWithAuth, signedIn, unauthorized, type Route } from '../test/auth';

const scorecard = () => json(200, { period: '2026 Q4', hasData: false, organizationName: 'Boreas Mühendislik' });

/** Opens the app with no session: the page-open refresh is refused. */
async function openSignedOut(login: Route) {
  const view = renderWithAuth(<App />, {
    routes: { '/api/auth/refresh': () => unauthorized(), '/api/auth/login': login, '/api/scorecard': scorecard },
  });
  await screen.findByRole('heading', { name: 'Giriş yap' });
  return view;
}

async function fill(user: ReturnType<typeof userEvent.setup>, email = 'sahip@boreas.test', password = 'dogru-parola-123') {
  await user.type(screen.getByLabelText('E-posta'), email);
  await user.type(screen.getByLabelText('Parola'), password);
}

describe('LoginPage', () => {
  beforeEach(() => window.history.replaceState(null, '', '/giris'));

  it('varsayılan: başlık, alt başlık, etiketli alanlar, not bağlantı değil', async () => {
    await openSignedOut(() => unauthorized());

    expect(screen.getByText('Kurumunuzun hesabıyla devam edin.')).toBeInTheDocument();
    expect(screen.getByLabelText('E-posta')).toHaveAttribute('type', 'email');
    expect(screen.getByLabelText('Parola')).toHaveAttribute('type', 'password');
    expect(screen.getByRole('button', { name: 'Giriş yap' })).toBeEnabled();
    const note = screen.getByText('Hesabınız yok mu? Kurumunuzun yöneticisi sizi davet eder.');
    expect(note.closest('a')).toBeNull();
    const forgot = screen.getByText(
      'Parolanızı mı unuttunuz? Kurumunuzun sahibinden bağlantı isteyin. Kurumun tek sahibi sizseniz ürünü size kuran kişiyle görüşün.',
    );
    expect(forgot.closest('a')).toBeNull();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('başarılı giriş → Karne ve üst çubuk', async () => {
    const user = userEvent.setup();
    const { fetchMock } = await openSignedOut(() => signedIn());

    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(screen.getByText('Selim Boreas · Sahip · Boreas Mühendislik')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Çıkış' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
    const [, init] = callsTo(fetchMock, '/api/auth/login')[0]!;
    expect(JSON.parse(init?.body as string)).toEqual({ email: 'sahip@boreas.test', password: 'dogru-parola-123' });
  });

  it('hatalı: mesaj, alanlar işaretli, e-posta korunur, parola temizlenir', async () => {
    const user = userEvent.setup();
    await openSignedOut(() => problem(401, 'urn:scorecard:auth:invalid-credentials'));

    await fill(user, 'sahip@boreas.test', 'yanlis-parola');
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('E-posta veya parola hatalı.');
    expect(screen.getByLabelText('E-posta')).toHaveValue('sahip@boreas.test');
    expect(screen.getByLabelText('Parola')).toHaveValue('');
    expect(screen.getByLabelText('E-posta')).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByLabelText('Parola')).toHaveAttribute('aria-invalid', 'true');
  });

  it('kilitli', async () => {
    const user = userEvent.setup();
    await openSignedOut(() => problem(429, 'urn:scorecard:auth:locked'));

    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Çok fazla hatalı deneme. Lütfen 15 dakika sonra tekrar deneyin.',
    );
    expect(screen.getByLabelText('E-posta')).toHaveAttribute('aria-invalid', 'false');
  });

  it('IP sınırı', async () => {
    const user = userEvent.setup();
    await openSignedOut(() => problem(429, 'urn:scorecard:auth:rate-limited'));

    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Çok fazla deneme. Lütfen bir dakika sonra tekrar deneyin.');
  });

  it('gönderiliyor: tek deneme', async () => {
    const answer = deferred<Response>();
    const user = userEvent.setup();
    const { fetchMock } = await openSignedOut(() => answer.promise);
    await fill(user);

    const button = screen.getByRole('button', { name: 'Giriş yap' });
    await user.dblClick(button);
    await user.keyboard('{Enter}');

    expect(screen.getByRole('button', { name: 'Giriş yapılıyor…' })).toBeDisabled();
    expect(callsTo(fetchMock, '/api/auth/login')).toHaveLength(1);
    await act(async () => answer.resolve(problem(401, 'urn:scorecard:auth:invalid-credentials')));
    expect(await screen.findByRole('button', { name: 'Giriş yap' })).toBeEnabled();
  });

  it('sunucuya ulaşılamıyor: form korunur ve yeniden gönderilebilir', async () => {
    const answers = [problem(503, 'urn:scorecard:unavailable'), signedIn()];
    const user = userEvent.setup();
    const { fetchMock } = await openSignedOut(() => answers.shift()!);

    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Giriş şu anda yapılamıyor. Lütfen biraz sonra tekrar deneyin.');
    expect(screen.getByLabelText('E-posta')).toHaveValue('sahip@boreas.test');
    expect(screen.getByLabelText('Parola')).toHaveValue('dogru-parola-123');

    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));
    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(callsTo(fetchMock, '/api/auth/login')).toHaveLength(2);
  });

  it('ağ hatası da ulaşılamıyor', async () => {
    const user = userEvent.setup();
    await openSignedOut(() => Promise.reject(new TypeError('Failed to fetch')));

    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Giriş yap' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Giriş şu anda yapılamıyor.');
  });

  it('Tab sırası, Enter, role=alert ve odak', async () => {
    const user = userEvent.setup();
    const { fetchMock } = await openSignedOut(() => problem(401, 'urn:scorecard:auth:invalid-credentials'));

    await user.tab();
    expect(screen.getByLabelText('E-posta')).toHaveFocus();
    await user.keyboard('sahip@boreas.test');
    await user.tab();
    expect(screen.getByLabelText('Parola')).toHaveFocus();
    await user.keyboard('yanlis-parola');
    await user.tab();
    expect(screen.getByRole('button', { name: 'Giriş yap' })).toHaveFocus();

    await user.click(screen.getByLabelText('Parola'));
    await user.keyboard('{Enter}');

    expect(await screen.findByRole('alert')).toHaveTextContent('E-posta veya parola hatalı.');
    expect(screen.getByLabelText('E-posta')).toHaveFocus();
    expect(callsTo(fetchMock, '/api/auth/login')).toHaveLength(1);
  });

  it('telefonda da aynı form (390 px ölçümü VERIFY ekran görüntüsünde)', async () => {
    setPhone(true);
    await openSignedOut(() => unauthorized());

    expect(screen.getByLabelText('E-posta')).toBeVisible();
    expect(screen.getByRole('button', { name: 'Giriş yap' })).toBeVisible();
  });
});
