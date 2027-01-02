import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { callsTo, json, problem, renderWithAuth, type Route } from '../test/auth';
import { UserDetailPage } from './UserDetailPage';

const PATH = '/api/users/u-1';
const MAKE = `${PATH}/password-reset`;
const ASK = 'Parola yenileme bağlantısı üret';
const DERYA = {
  id: 'u-1',
  name: 'Derya Akın',
  email: 'satis@boreas.test',
  role: 'Satış',
  organizationName: 'Boreas Mühendislik',
  status: 'active',
  version: 3,
  roleCode: 'satis',
  isSelf: false,
  passwordReset: null,
};
const PENDING = { ...DERYA, passwordReset: { id: 'p-1', expiresAt: '2026-12-04T11:30:00Z' } };
const QUESTION =
  'Derya Akın için 24 saat geçerli, tek kullanımlık bir bağlantı üretilecek. Yeni parola belirlenene kadar eski parola ve açık oturumlar çalışır.';
const REPLACES = 'Bekleyen bağlantı geçersiz olacak.';
const CANCELLED = 'Bekleyen parola yenileme bağlantısı geçersiz olacak.';
const made = () => json(200, { token: 'gizli-kod', expiresAt: '2026-12-04T11:30:00Z' });

function render(detail: object = DERYA, routes: Record<string, Route> = {}) {
  const user = userEvent.setup();
  return { user, ...renderWithAuth(<UserDetailPage id="u-1" />, { routes: { [PATH]: () => json(200, detail), [MAKE]: made, ...routes } }) };
}

type User = ReturnType<typeof userEvent.setup>;

/** Tab until the button has the focus, then Enter: no mouse at all. */
async function press(user: User, name: string) {
  const button = await screen.findByRole('button', { name });
  for (let i = 0; i < 20 && document.activeElement !== button; i++) await user.tab();
  expect(button).toHaveFocus();
  await user.keyboard('{Enter}');
}

const sent = (fetchMock: Parameters<typeof callsTo>[0]) =>
  callsTo(fetchMock, MAKE).map(([, init]) => JSON.parse(String((init as RequestInit).body)) as unknown);

describe('Parola yenileme bağlantısı üretme (spec 0011)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/ayarlar/kullanicilar/u-1'));

  it('yalnız klavye: onay → vazgeç → onay → bağlantı hazır → kopyala → Kullanıcıya dön, güncel ayrıntı', async () => {
    const details = [DERYA, PENDING];
    const { user, fetchMock } = render(DERYA, { [PATH]: () => json(200, details.shift()) });
    const writeText = vi.spyOn(navigator.clipboard, 'writeText').mockResolvedValue();
    await press(user, ASK);

    const question = await screen.findByRole('group', { name: ASK });
    await waitFor(() => expect(question).toHaveFocus());
    expect(question).toHaveAccessibleDescription(QUESTION);
    await press(user, 'Vazgeç');
    await waitFor(() => expect(screen.getByRole('button', { name: ASK })).toHaveFocus());
    expect(sent(fetchMock)).toEqual([]);
    await user.keyboard('{Enter}');
    await press(user, 'Bağlantı üret');

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Parola yenileme bağlantısı hazır' })).toHaveFocus());
    expect(sent(fetchMock)).toEqual([{ version: 3, pendingId: null }]);
    expect(screen.getByText('Derya Akın için parola yenileme bağlantısı oluşturuldu.')).toHaveAttribute('role', 'status');
    const link = `${window.location.origin}/parola-yenile#gizli-kod`;
    expect(screen.getByLabelText('Parola yenileme bağlantısı')).toHaveValue(link);
    expect(screen.getByText(/Bağlantıyı kişiye siz iletin\. 04\.12\.2026 14:30 tarihine kadar geçerlidir ve bir kez kullanılır\./)).toHaveTextContent(
      'Bu bağlantı bir daha gösterilmez.',
    );
    await press(user, 'Bağlantıyı kopyala');
    expect(await screen.findByText('Bağlantı kopyalandı.')).toHaveAttribute('role', 'status');
    expect(writeText).toHaveBeenCalledWith(link);

    await press(user, 'Kullanıcıya dön');
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Derya Akın' })).toHaveFocus());
    expect(screen.getAllByRole('term').at(-1)).toHaveTextContent('Parola yenileme');
    expect(screen.getAllByRole('definition').at(-1)).toHaveTextContent('Bekleyen bağlantı var · 04.12.2026 14:30 tarihine kadar geçerli');
    expect(screen.queryByDisplayValue(link)).toBeNull();
  });

  it('bekleyen var: onay onu da söyler, istek görülen bağlantının kimliğini taşır', async () => {
    const { user, fetchMock } = render(PENDING);
    await user.click(await screen.findByRole('button', { name: ASK }));
    expect(screen.getByRole('group')).toHaveAccessibleDescription(`${QUESTION} ${REPLACES}`);
    await user.click(screen.getByRole('button', { name: 'Bağlantı üret' }));
    await screen.findByRole('heading', { name: 'Parola yenileme bağlantısı hazır' });
    expect(sent(fetchMock)).toEqual([{ version: 3, pendingId: 'p-1' }]);
  });

  it('rol ve devre dışı onayı bekleyen bağlantıyı söyler; yoksa söylemez', async () => {
    for (const [detail, says] of [[PENDING, true], [DERYA, false]] as const) {
      const { user, unmount } = render(detail);
      await user.selectOptions(await screen.findByRole('combobox', { name: 'Yeni rol' }), 'Finans');
      for (const name of ['Rolü değiştir', 'Devre dışı bırak']) {
        await user.click(screen.getByRole('button', { name }));
        expect(screen.getByRole('group').textContent!.includes(CANCELLED)).toBe(says);
        await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
      }
      unmount();
    }
  });

  it('üretiliyor: düğmeler kapalı, çift tıklama tek istek', async () => {
    const { user, fetchMock } = render(DERYA, { [MAKE]: () => new Promise<Response>(() => undefined) });
    await user.click(await screen.findByRole('button', { name: ASK }));
    await user.dblClick(screen.getByRole('button', { name: 'Bağlantı üret' }));
    expect(await screen.findByRole('button', { name: 'Üretiliyor…' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
    expect(sent(fetchMock)).toHaveLength(1);
  });

  it('hata: duyurulur, odak düğmede, yeniden denenir', async () => {
    const answers = [problem(503, 'urn:scorecard:unavailable'), made()];
    const { user } = render(DERYA, { [MAKE]: () => answers.shift()! });
    await press(user, ASK);
    await press(user, 'Bağlantı üret');
    expect(await within(screen.getByRole('group')).findByRole('alert')).toHaveTextContent(
      'Bağlantı üretilemedi. Bağlantıda bir sorun oluştu. Birazdan tekrar deneyin.',
    );
    await waitFor(() => expect(screen.getByRole('button', { name: 'Bağlantı üret' })).toHaveFocus());
    await user.keyboard('{Enter}');
    expect(await screen.findByRole('heading', { name: 'Parola yenileme bağlantısı hazır' })).toBeInTheDocument();
  });

  it.each(['urn:scorecard:users:stale', 'urn:scorecard:users:invalid-state'])(
    'başkası değiştirdi (%s): güncel durum yüklenir ve söylenir',
    async (type) => {
      const details = [DERYA, PENDING];
      const { user } = render(DERYA, { [PATH]: () => json(200, details.shift()), [MAKE]: () => problem(409, type) });
      await press(user, ASK);
      await press(user, 'Bağlantı üret');
      const alert = await screen.findByRole('alert');
      expect(alert).toHaveTextContent('Bu kullanıcı siz bakarken değişti. Güncel durum aşağıda. İsterseniz yeniden deneyin.');
      await waitFor(() => expect(alert).toHaveFocus());
      expect(screen.getByText(/Bekleyen bağlantı var/)).toBeInTheDocument();
    },
  );

  it.each([
    ['devre dışı kullanıcı', { ...DERYA, status: 'disabled' }],
    ['kendi kaydı', { ...DERYA, isSelf: true }],
  ])('%s: düğme yok', async (_, detail) => {
    render(detail);
    await screen.findByRole('heading', { level: 1, name: 'Derya Akın' });
    expect(screen.queryByRole('button', { name: ASK })).toBeNull();
  });
});
