import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { callsTo, deferred, json, problem, renderWithAuth, type Route } from '../test/auth';
import { InviteFormPage } from './InviteFormPage';

const READY = { id: 'i-1', token: 'gizli-kod', expiresAt: '2026-12-10T11:30:00Z' };
const PATH = '/api/invitations';

const refused = (errors: Record<string, string>) => json(400, { type: 'urn:scorecard:validation', title: 'Alanlar geçersiz', status: 400, errors });

function render(answer: Route) {
  const user = userEvent.setup(); // also gives jsdom a clipboard
  return { user, ...renderWithAuth(<InviteFormPage />, { routes: { [PATH]: answer } }) };
}

async function fill(user: ReturnType<typeof userEvent.setup>) {
  await user.type(await screen.findByLabelText('Ad soyad'), 'Murat Kaya');
  await user.type(screen.getByLabelText('E-posta'), 'murat@boreas.test');
}

describe('InviteFormPage (spec 0008)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/ayarlar/kullanicilar/davet'));

  it('form: etiketler, dört rol, ilk seçenek Satış', async () => {
    render(() => json(201, READY));

    expect(await screen.findByRole('heading', { level: 1, name: 'Kullanıcı davet et' })).toBeInTheDocument();
    expect(screen.getByLabelText('Rol')).toHaveValue('satis');
    expect(screen.getAllByRole('option').map((option) => option.textContent)).toEqual(['Satış', 'Finans', 'Görüntüleyici', 'Sahip']);
    expect(screen.getByRole('link', { name: 'Vazgeç' })).toHaveAttribute('href', '/ayarlar/kullanicilar');
  });

  it('yalnız klavyeyle: davet hazır; bağlantı, son geçerlilik, uyarı; odak başlıkta (AC-11)', async () => {
    const { user, fetchMock } = render(() => json(201, READY));
    (await screen.findByLabelText('Ad soyad')).focus();
    await user.keyboard('Murat Kaya{Tab}murat@boreas.test{Tab}');
    await user.selectOptions(screen.getByLabelText('Rol'), 'Finans');
    await user.keyboard('{Tab}{Enter}');

    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Davet hazır' })).toHaveFocus());
    expect(JSON.parse(callsTo(fetchMock, PATH)[0]![1]!.body as string)).toEqual({ name: 'Murat Kaya', email: 'murat@boreas.test', role: 'finans' });
    expect(screen.getByText('Murat Kaya için davet oluşturuldu.')).toHaveAttribute('role', 'status');
    expect(screen.getByLabelText('Davet bağlantısı')).toHaveValue(`${window.location.origin}/davet#gizli-kod`);
    expect(screen.getByText(/10\.12\.2026 14:30 tarihine kadar geçerlidir/)).toHaveTextContent('Bu bağlantı bir daha gösterilmez.');
  });

  it('kopyala: panoya yazar ve söyler', async () => {
    const { user } = render(() => json(201, READY));
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Davet oluştur' }));
    await user.click(await screen.findByRole('button', { name: 'Bağlantıyı kopyala' }));

    expect(await screen.findByText('Bağlantı kopyalandı.')).toHaveAttribute('role', 'status');
    expect(await navigator.clipboard.readText()).toBe(`${window.location.origin}/davet#gizli-kod`);
  });

  it('kopyalanamazsa bağlantı seçilir ve elle kopyalanması istenir', async () => {
    const { user } = render(() => json(201, READY));
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Davet oluştur' }));
    vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValueOnce(new DOMException('no', 'NotAllowedError'));
    await user.click(await screen.findByRole('button', { name: 'Bağlantıyı kopyala' }));

    expect(await screen.findByText('Bağlantı kopyalanamadı. Seçili bağlantıyı elle kopyalayın.')).toBeInTheDocument();
    const link = screen.getByLabelText<HTMLInputElement>('Davet bağlantısı');
    await waitFor(() => expect(link).toHaveFocus());
    expect(link.selectionEnd).toBe(link.value.length);
  });

  it('kaydediliyor: çift tıklama tek davet oluşturur (AC-10)', async () => {
    const answer = deferred<Response>();
    const { user, fetchMock } = render(() => answer.promise);
    await fill(user);
    await user.dblClick(screen.getByRole('button', { name: 'Davet oluştur' }));

    expect(screen.getByRole('button', { name: 'Oluşturuluyor…' })).toBeDisabled();
    expect(callsTo(fetchMock, PATH)).toHaveLength(1);
    await act(async () => answer.resolve(json(201, READY)));
    expect(await screen.findByRole('heading', { name: 'Davet hazır' })).toBeInTheDocument();
    expect(callsTo(fetchMock, PATH)).toHaveLength(1);
  });

  it.each([
    ['already-member', 'Bu e-posta kurumunuzda zaten kullanılıyor.'],
    ['already-invited', 'Bu e-postanın bekleyen bir daveti var. Kullanıcılar listesinden yenileyebilirsiniz.'],
    ['invalid', 'Geçerli bir e-posta yazın.'],
  ])('alan hatası (%s): alanına bağlı, odak orada, girilenler durur', async (reason, text) => {
    const { user } = render(() => refused({ email: reason }));
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Davet oluştur' }));

    const email = await screen.findByLabelText('E-posta');
    await waitFor(() => expect(email).toHaveAccessibleDescription(text));
    await waitFor(() => expect(email).toHaveFocus());
    expect(email).toHaveValue('murat@boreas.test');
    expect(screen.getByLabelText('Ad soyad')).toHaveValue('Murat Kaya');
  });

  it('bağlantı hatası: duyurulur, girilenler durur, yeniden denenir', async () => {
    const answers = [problem(503, 'urn:x'), json(201, READY)];
    const { user } = render(() => answers.shift()!);
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Davet oluştur' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Davet oluşturulamadı. Bağlantıda bir sorun oluştu.');
    expect(screen.getByLabelText('E-posta')).toHaveValue('murat@boreas.test');
    const submit = screen.getByRole('button', { name: 'Davet oluştur' });
    await waitFor(() => expect(submit).toHaveFocus());
    await user.keyboard('{Enter}');
    expect(await screen.findByRole('heading', { name: 'Davet hazır' })).toBeInTheDocument();
  });

  it('yeniden gönderince önceki alan hatası kalkar; bağlantı koparsa geri gelmez', async () => {
    const answers = [refused({ email: 'already-member' }), problem(503, 'urn:x')];
    const { user } = render(() => answers.shift()!);
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Davet oluştur' }));
    await waitFor(() => expect(screen.getByLabelText('E-posta')).toBeInvalid());

    await user.type(screen.getByLabelText('E-posta'), '.tr{Enter}');
    expect(await screen.findByRole('alert')).toHaveTextContent('Davet oluşturulamadı.');
    expect(screen.getByLabelText('E-posta')).toBeValid();
  });

  it('403 → yetki yok', async () => {
    const { user } = render(() => problem(403, 'urn:scorecard:authz:forbidden'));
    await fill(user);
    await user.click(screen.getByRole('button', { name: 'Davet oluştur' }));

    expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
  });
});
