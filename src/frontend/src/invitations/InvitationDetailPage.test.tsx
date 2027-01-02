import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { callsTo, json, problem, renderWithAuth, type Route } from '../test/auth';
import { InvitationDetailPage } from './InvitationDetailPage';

const PATH = '/api/invitations/i-1';
const DETAIL = {
  id: 'i-1',
  name: 'Murat Kaya',
  email: 'murat@boreas.test',
  role: 'Satış',
  organizationName: 'Boreas Mühendislik',
  status: 'invited',
  expiresAt: '2026-12-10T11:30:00Z',
};
const READY = { id: 'i-1', token: 'yeni-kod', expiresAt: '2026-12-17T11:30:00Z' };
const stale = () => problem(409, 'urn:scorecard:invitations:stale');

function render(routes: Record<string, Route> = {}) {
  const user = userEvent.setup();
  return { user, ...renderWithAuth(<InvitationDetailPage id="i-1" />, { routes: { [PATH]: () => json(200, DETAIL), ...routes } }) };
}

/** Tab until the button has the focus, then press it: no mouse at all. */
async function press(user: ReturnType<typeof userEvent.setup>, name: string) {
  const button = await screen.findByRole('button', { name });
  for (let i = 0; i < 20 && document.activeElement !== button; i++) await user.tab();
  expect(button).toHaveFocus();
  await user.keyboard('{Enter}');
}

describe('InvitationDetailPage (spec 0008)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/ayarlar/davetler/i-1'));

  it.each([
    ['invited', 'Davet edildi'],
    ['invite-expired', 'Davet süresi doldu'],
  ])('ayrıntı (%s): alanlar ve iki işlem', async (status, label) => {
    render({ [PATH]: () => json(200, { ...DETAIL, status }) });

    expect(await screen.findByRole('heading', { level: 1, name: 'Murat Kaya' })).toBeInTheDocument();
    expect(screen.getAllByRole('term').map((term) => term.textContent)).toEqual(['E-posta', 'Rol', 'Kurum', 'Durum', 'Geçerlilik']);
    expect(screen.getAllByRole('definition').map((value) => value.textContent)).toEqual([
      'murat@boreas.test', 'Satış', 'Boreas Mühendislik', label, '10.12.2026 14:30',
    ]);
    expect(screen.getByRole('button', { name: 'Bağlantıyı yenile' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Daveti iptal et' })).toBeEnabled();
  });

  it('yenile, yalnız klavye: yeni bağlantı "Davet hazır" görünümünde, odak başlıkta (AC-11)', async () => {
    const { user } = render({ [`${PATH}/renew`]: () => json(200, READY) });
    await press(user, 'Bağlantıyı yenile');

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Davet hazır' })).toHaveFocus());
    expect(screen.getByLabelText('Davet bağlantısı')).toHaveValue(`${window.location.origin}/davet#yeni-kod`);
    expect(screen.getByText(/Eski bağlantı artık geçersiz/)).toHaveAttribute('role', 'status');
    expect(screen.getByText(/17\.12\.2026 14:30/)).toBeInTheDocument();
  });

  it('iptal, yalnız klavye: odak onaya, vazgeçince açan düğmeye; onaylanınca listeye (AC-11)', async () => {
    const { user, fetchMock } = render({ [`${PATH}/cancel`]: () => new Response(null, { status: 204 }) });
    await press(user, 'Daveti iptal et');

    const question = await screen.findByRole('group', { name: 'Daveti iptal et' });
    await waitFor(() => expect(question).toHaveFocus());
    expect(question).toHaveTextContent('Murat Kaya için gönderilen bağlantı geçersiz olacak.');
    await press(user, 'Vazgeç');
    expect(screen.queryByRole('group')).toBeNull();
    await waitFor(() => expect(screen.getByRole('button', { name: 'Daveti iptal et' })).toHaveFocus());
    expect(callsTo(fetchMock, `${PATH}/cancel`)).toHaveLength(0);

    await user.keyboard('{Enter}');
    await press(user, 'Daveti iptal et');
    await waitFor(() => expect(window.location.pathname).toBe('/ayarlar/kullanicilar'));
    expect(window.history.state).toBe('invitation-cancelled');
    expect(callsTo(fetchMock, `${PATH}/cancel`)).toHaveLength(1);
  });

  it('işlem hataları: kutu duyurulur, düğme odağı geri alır, yeniden denenir', async () => {
    const { user } = render({ [`${PATH}/renew`]: () => problem(503, 'urn:x'), [`${PATH}/cancel`]: () => problem(503, 'urn:x') });
    await press(user, 'Bağlantıyı yenile');
    expect(await screen.findByRole('alert')).toHaveTextContent('Davet yenilenemedi. Bağlantıda bir sorun oluştu. Birazdan tekrar deneyin.');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Bağlantıyı yenile' })).toHaveFocus());

    await press(user, 'Daveti iptal et');
    const question = await screen.findByRole('group', { name: 'Daveti iptal et' });
    await user.click(within(question).getByRole('button', { name: 'Daveti iptal et' }));
    expect(await within(question).findByRole('alert')).toHaveTextContent('Davet iptal edilemedi.');
    await waitFor(() => expect(within(question).getByRole('button', { name: 'Daveti iptal et' })).toHaveFocus());
  });

  it('vazgeçilen işlemin hatası onay açılıp kapanınca geri gelmez (AC-11)', async () => {
    const { user } = render({ [`${PATH}/renew`]: () => problem(503, 'urn:x'), [`${PATH}/cancel`]: () => problem(503, 'urn:x') });
    await press(user, 'Bağlantıyı yenile');
    await screen.findByText('Davet yenilenemedi.');
    await press(user, 'Daveti iptal et');
    const question = await screen.findByRole('group', { name: 'Daveti iptal et' });
    await user.click(within(question).getByRole('button', { name: 'Daveti iptal et' }));
    await within(question).findByText('Davet iptal edilemedi.');

    await user.click(within(question).getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('alert')).toBeNull();
    await user.click(screen.getByRole('button', { name: 'Daveti iptal et' }));
    expect(await screen.findByRole('group', { name: 'Daveti iptal et' })).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('bu arada değişti (409): güncel hâli yüklenir ve söylenir', async () => {
    const answers = [DETAIL, { ...DETAIL, expiresAt: '2026-12-20T11:30:00Z' }];
    const { user } = render({ [PATH]: () => json(200, answers.shift()), [`${PATH}/renew`]: stale });
    await press(user, 'Bağlantıyı yenile');

    expect(await screen.findByRole('alert')).toHaveTextContent('Davet bu arada değişti. Güncel hâli aşağıda.');
    expect(screen.getByText('20.12.2026 14:30')).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Murat Kaya' })).toHaveFocus());
  });

  it('kabul edilmiş davetin yenilenmesi (404) → Davet bulunamadı, odak başlıkta', async () => {
    const { user } = render({ [`${PATH}/renew`]: () => problem(404, 'urn:scorecard:not-found') });
    await press(user, 'Bağlantıyı yenile');

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Davet bulunamadı' })).toHaveFocus());
  });

  it('yükleniyor, hata → Tekrar dene, bulunamadı, yetki yok', async () => {
    const answers = [problem(500, 'urn:x'), problem(404, 'urn:scorecard:not-found')];
    const { user, unmount } = render({ [PATH]: () => answers.shift()! });
    expect(await screen.findByText('Davet yükleniyor…')).toHaveAttribute('role', 'status');
    expect(await screen.findByRole('alert')).toHaveTextContent('Davet yüklenemedi');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Davet bulunamadı' })).toBeInTheDocument();
    unmount();

    render({ [PATH]: () => problem(403, 'urn:scorecard:authz:forbidden') });
    expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
  });
});
