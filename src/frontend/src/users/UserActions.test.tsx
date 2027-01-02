import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { callsTo, json, problem, renderWithAuth, type Route } from '../test/auth';
import { UserDetailPage } from './UserDetailPage';

const PATH = '/api/users/u-1';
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
const FINANS = { ...DERYA, role: 'Finans', roleCode: 'finans', version: 4 };
const DISABLED = { ...DERYA, status: 'disabled', version: 4 };
const OWNER = { ...DERYA, role: 'Sahip', roleCode: 'sahip' };
const CANCELS = 'Oluşturduğu bekleyen davetler ve parola yenileme bağlantıları iptal edilecek.';
const down = () => problem(503, 'urn:scorecard:unavailable');

function render(detail: object = DERYA, routes: Record<string, Route> = {}) {
  const user = userEvent.setup();
  return { user, ...renderWithAuth(<UserDetailPage id="u-1" />, { routes: { [PATH]: () => json(200, detail), ...routes } }) };
}

/** Tab until the control has the focus: no mouse at all. */
async function reach(user: ReturnType<typeof userEvent.setup>, role: 'button' | 'combobox', name: string) {
  const control = await screen.findByRole(role, { name });
  for (let i = 0; i < 20 && document.activeElement !== control; i++) await user.tab();
  expect(control).toHaveFocus();
  return control;
}

async function press(user: ReturnType<typeof userEvent.setup>, name: string) {
  await reach(user, 'button', name);
  await user.keyboard('{Enter}');
}

const chooseRole = async (user: ReturnType<typeof userEvent.setup>, role: string) =>
  user.selectOptions(await screen.findByRole('combobox', { name: 'Yeni rol' }), role);

const sentTo = (fetchMock: Parameters<typeof callsTo>[0], path: string) =>
  callsTo(fetchMock, path).map(([, init]) => JSON.parse(String((init as RequestInit).body)) as unknown);

describe('UserActions (spec 0009)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/ayarlar/kullanicilar/u-1'));

  it('roller sırayla, bugünkü rol seçili; aynı rolde onay açılmaz, istek gitmez', async () => {
    const { user, fetchMock } = render();
    const select = await screen.findByRole('combobox', { name: 'Yeni rol' });
    expect(within(select).getAllByRole('option').map((option) => option.textContent)).toEqual(['Satış', 'Finans', 'Görüntüleyici', 'Sahip']);
    expect(select).toHaveValue('satis');

    await press(user, 'Rolü değiştir');

    expect(screen.getByText('Kullanıcı zaten bu rolde.')).toHaveAttribute('role', 'status');
    expect(screen.queryByRole('group')).toBeNull();
    expect(callsTo(fetchMock, `${PATH}/role`)).toHaveLength(0);
    await chooseRole(user, 'Finans');
    expect(screen.queryByText('Kullanıcı zaten bu rolde.')).toBeNull();
  });

  it('rol, yalnız klavye: odak soruya, vazgeçince düğmeye; onaylanınca sonuç duyurulur ve odağı alır', async () => {
    const { user, fetchMock } = render(DERYA, { [`${PATH}/role`]: () => json(200, FINANS) });
    await reach(user, 'combobox', 'Yeni rol');
    await chooseRole(user, 'Finans');
    await press(user, 'Rolü değiştir');

    const question = await screen.findByRole('group', { name: 'Rolü değiştir' });
    await waitFor(() => expect(question).toHaveFocus());
    expect(question).toHaveAccessibleDescription('Derya Akın kişisinin rolü Satış yerine Finans olacak ve oturumu kapanacak.');
    expect(question).not.toHaveTextContent(CANCELS);
    await press(user, 'Vazgeç');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Rolü değiştir' })).toHaveFocus());
    expect(screen.getByRole('combobox', { name: 'Yeni rol' })).toHaveValue('finans');
    expect(callsTo(fetchMock, `${PATH}/role`)).toHaveLength(0);

    await user.keyboard('{Enter}');
    await press(user, 'Rolü değiştir');

    const done = await screen.findByText('Rol Finans olarak değişti. Derya Akın yeniden giriş yapacak.');
    expect(done).toHaveAttribute('role', 'status');
    await waitFor(() => expect(done).toHaveFocus());
    expect(sentTo(fetchMock, `${PATH}/role`)).toEqual([{ role: 'finans', version: 3 }]);
    expect(screen.getAllByRole('definition')[1]).toHaveTextContent('Finans');
    expect(screen.getByRole('combobox', { name: 'Yeni rol' })).toHaveValue('finans');
  });

  it('devre dışı bırak, yalnız klavye; ardından yeniden etkinleştir onaysız', async () => {
    const { user, fetchMock } = render(DERYA, {
      [`${PATH}/disable`]: () => json(200, DISABLED),
      [`${PATH}/enable`]: () => json(200, { ...DERYA, version: 5 }),
    });
    await press(user, 'Devre dışı bırak');

    const question = await screen.findByRole('group', { name: 'Devre dışı bırak' });
    await waitFor(() => expect(question).toHaveFocus());
    expect(question).toHaveTextContent('Derya Akın kişisinin oturumu kapanacak ve giriş yapamayacak. Teklifleri ve işleri onda kalır.');
    expect(question).not.toHaveTextContent(CANCELS);
    await press(user, 'Vazgeç');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Devre dışı bırak' })).toHaveFocus());
    await user.keyboard('{Enter}');
    await press(user, 'Devre dışı bırak');

    await waitFor(() => expect(screen.getByText('Derya Akın devre dışı bırakıldı ve oturumu kapandı.')).toHaveFocus());
    expect(screen.getAllByRole('definition')[3]).toHaveTextContent('Devre dışı');
    expect(screen.queryByRole('combobox')).toBeNull(); // a disabled user's role does not change
    expect(screen.queryByRole('button', { name: 'Devre dışı bırak' })).toBeNull();

    await press(user, 'Yeniden etkinleştir');
    await waitFor(() => expect(screen.getByText('Derya Akın yeniden etkinleştirildi. Eski parolasıyla girebilir.')).toHaveFocus());
    expect(sentTo(fetchMock, `${PATH}/disable`)).toEqual([{ version: 3 }]);
    expect(sentTo(fetchMock, `${PATH}/enable`)).toEqual([{ version: 4 }]);
  });

  it('Sahip ayrılırken onay davetleri de söyler', async () => {
    const { user } = render(OWNER);
    await chooseRole(user, 'Satış');
    await user.click(screen.getByRole('button', { name: 'Rolü değiştir' }));
    expect(screen.getByRole('group')).toHaveTextContent(`Derya Akın kişisinin rolü Sahip yerine Satış olacak ve oturumu kapanacak. ${CANCELS}`);
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
    await user.click(screen.getByRole('button', { name: 'Devre dışı bırak' }));
    expect(screen.getByRole('group')).toHaveTextContent(CANCELS);
  });

  it('kendi kaydında işlem yok, nedeni yazar', async () => {
    render({ ...OWNER, isSelf: true });

    expect(
      await screen.findByText('Kendi rolünüzü değiştiremez, kendinizi devre dışı bırakamaz, kendinize parola yenileme bağlantısı üretemezsiniz. Bunları kurumunuzdaki başka bir sahip yapabilir.'),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Rolü değiştir|Devre dışı bırak|Yeniden etkinleştir/ })).toBeNull();
    expect(screen.queryByRole('combobox')).toBeNull();
  });

  it('kaydedilemedi: duyurulur, "kaydedildi" denmez, düğme odağı geri alır, yeniden denenir', async () => {
    const answers = [down(), json(200, DISABLED)];
    const { user } = render(DERYA, { [`${PATH}/disable`]: () => answers.shift()! });
    await press(user, 'Devre dışı bırak');
    await press(user, 'Devre dışı bırak');

    const question = screen.getByRole('group', { name: 'Devre dışı bırak' });
    expect(await within(question).findByRole('alert')).toHaveTextContent(
      'Değişiklik kaydedilemedi. Bağlantıda bir sorun oluştu. Birazdan tekrar deneyin.',
    );
    await waitFor(() => expect(within(question).getByRole('button', { name: 'Devre dışı bırak' })).toHaveFocus());
    expect(screen.queryByText(/devre dışı bırakıldı/)).toBeNull();

    await user.keyboard('{Enter}');
    expect(await screen.findByText(/devre dışı bırakıldı/)).toBeInTheDocument();
  });

  it('etkinleştirme hatası da duyurulur', async () => {
    const { user } = render(DISABLED, { [`${PATH}/enable`]: down });
    await press(user, 'Yeniden etkinleştir');
    expect(await screen.findByRole('alert')).toHaveTextContent('Değişiklik kaydedilemedi.');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Yeniden etkinleştir' })).toHaveFocus());
  });

  it('istek sürerken: "Kaydediliyor…", iki düğme de kapalı', async () => {
    const { user, fetchMock } = render(DERYA, { [`${PATH}/disable`]: () => new Promise<Response>(() => undefined) });
    await user.click(await screen.findByRole('button', { name: 'Devre dışı bırak' }));
    await user.dblClick(within(screen.getByRole('group')).getByRole('button', { name: 'Devre dışı bırak' }));

    expect(await screen.findByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Vazgeç' })).toBeDisabled();
    expect(callsTo(fetchMock, `${PATH}/disable`)).toHaveLength(1);
  });

  it.each(['urn:scorecard:users:stale', 'urn:scorecard:users:invalid-state'])(
    'bu arada değişti (%s): güncel durum yüklenir, söylenir ve yeniden denenir (AC-6)',
    async (type) => {
      const details = [DERYA, { ...DERYA, role: 'Görüntüleyici', roleCode: 'goruntuleyici', version: 7 }];
      const answers = [problem(409, type), json(200, { ...FINANS, version: 8 })];
      const { user, fetchMock } = render(DERYA, { [PATH]: () => json(200, details.shift()), [`${PATH}/role`]: () => answers.shift()! });
      await chooseRole(user, 'Finans');
      await press(user, 'Rolü değiştir');
      await press(user, 'Rolü değiştir');

      const alert = await screen.findByRole('alert');
      expect(alert).toHaveTextContent('Bu kullanıcı siz bakarken değişti. Güncel durum aşağıda. İsterseniz yeniden deneyin.');
      await waitFor(() => expect(alert).toHaveFocus());
      expect(screen.getAllByRole('definition')[1]).toHaveTextContent('Görüntüleyici');
      expect(screen.getByRole('combobox', { name: 'Yeni rol' })).toHaveValue('goruntuleyici');

      await chooseRole(user, 'Finans');
      await press(user, 'Rolü değiştir');
      await press(user, 'Rolü değiştir');
      expect(await screen.findByText(/Rol Finans olarak değişti/)).toBeInTheDocument();
      expect(screen.queryByRole('alert')).toBeNull();
      expect(sentTo(fetchMock, `${PATH}/role`)).toEqual([{ role: 'finans', version: 3 }, { role: 'finans', version: 7 }]);
    },
  );

  it('çakışmadan sonra güncel durum yüklenemezse: odak hatada; tekrar deneyince çakışma yine söylenir (AC-6)', async () => {
    const details = [json(200, DERYA), down(), down(), json(200, FINANS)];
    const { user } = render(DERYA, { [PATH]: () => details.shift()!, [`${PATH}/disable`]: () => problem(409, 'urn:scorecard:users:stale') });
    await press(user, 'Devre dışı bırak');
    await press(user, 'Devre dışı bırak');

    await waitFor(() => expect(screen.getByText('Kullanıcı yüklenemedi')).toHaveFocus());
    await press(user, 'Tekrar dene');
    await waitFor(() => expect(screen.getByText('Kullanıcı yüklenemedi')).toHaveFocus());
    await press(user, 'Tekrar dene');

    await waitFor(() => expect(screen.getByRole('alert')).toHaveFocus());
    expect(screen.getByRole('alert')).toHaveTextContent('Bu kullanıcı siz bakarken değişti.');
    expect(screen.getAllByRole('definition')[1]).toHaveTextContent('Finans');
  });

  it.each([
    [404, 'urn:scorecard:not-found', 'Kullanıcı bulunamadı'],
    [403, 'urn:scorecard:authz:forbidden', 'Bu sayfayı görme yetkiniz yok'],
  ])('işlem %i alırsa sayfa bunu gösterir, odak başlıkta', async (status, type, title) => {
    const { user } = render(DERYA, { [`${PATH}/disable`]: () => problem(status, type) });
    await press(user, 'Devre dışı bırak');
    await press(user, 'Devre dışı bırak');

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: title })).toHaveFocus());
  });
});
