import { act, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { callsTo, json, problem, renderWithAuth } from '../test/auth';
import { UserDetailPage } from './UserDetailPage';

const ID = '22222222-2222-2222-2222-222222222222';
const PATH = `/api/users/${ID}`;
const DETAIL = { id: ID, name: 'Derya Akın', email: 'satis@boreas.test', role: 'Satış', organizationName: 'Boreas Mühendislik', status: 'active', version: 0, roleCode: 'satis', isSelf: false, passwordReset: null };

const render = (answer: () => Response | Promise<Response>, id = ID) =>
  renderWithAuth(<UserDetailPage id={id} />, { routes: { [`/api/users/${encodeURIComponent(id)}`]: answer } });

describe('UserDetailPage (spec 0003)', () => {
  beforeEach(() => window.history.replaceState(null, '', `/ayarlar/kullanicilar/${ID}`));

  it('ayrıntı: ad başlıkta; e-posta, rol, kurum, durum (AC-2)', async () => {
    render(() => json(200, DETAIL));

    expect(await screen.findByRole('heading', { level: 1, name: 'Derya Akın' })).toBeInTheDocument();
    const terms = screen.getAllByRole('term').map((term) => term.textContent);
    const values = screen.getAllByRole('definition').map((value) => value.textContent);
    expect(terms).toEqual(['E-posta', 'Rol', 'Kurum', 'Durum']);
    expect(values).toEqual(['satis@boreas.test', 'Satış', 'Boreas Mühendislik', 'Etkin']);
  });

  it('bulunamadı: h1 ve açıklama (AC-3, AC-11)', async () => {
    render(() => problem(404, 'urn:scorecard:not-found'));

    expect(await screen.findByRole('heading', { level: 1, name: 'Kullanıcı bulunamadı' })).toBeInTheDocument();
    expect(screen.getByText('Aradığınız kullanıcı yok ya da kaldırılmış.')).toBeInTheDocument();
  });

  it('biçimi bozuk kimlik de aynı istekle sunucuya gider ve bulunamadı gösterir', async () => {
    const { fetchMock } = render(() => problem(404, 'urn:scorecard:not-found'), 'bozuk kimlik');

    expect(await screen.findByRole('heading', { level: 1, name: 'Kullanıcı bulunamadı' })).toBeInTheDocument();
    expect(callsTo(fetchMock, '/api/users/bozuk%20kimlik')).toHaveLength(1);
  });

  it('"← Kullanıcılar" listeye döndürür (AC-10)', async () => {
    const user = userEvent.setup();
    render(() => json(200, DETAIL));
    await screen.findByRole('heading', { level: 1, name: 'Derya Akın' });

    await user.click(screen.getByRole('link', { name: '← Kullanıcılar' }));

    expect(window.location.pathname).toBe('/ayarlar/kullanicilar');
  });

  it('yükleniyor ve hata → Tekrar dene (AC-10)', async () => {
    const user = userEvent.setup();
    let answer!: (response: Response) => void;
    const answers: (() => Response | Promise<Response>)[] = [
      () => new Promise<Response>((resolve) => (answer = resolve)),
      () => json(200, DETAIL),
    ];
    const { fetchMock } = render(() => answers.shift()!());

    expect(await screen.findByRole('status')).toHaveTextContent('Kullanıcı yükleniyor…');
    await act(async () => answer(problem(500, 'urn:x')));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Kullanıcı yüklenemedi');
    await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('heading', { level: 1, name: 'Derya Akın' })).toBeInTheDocument();
    expect(callsTo(fetchMock, PATH)).toHaveLength(2);
  });

  it('403 → yetki yok (AC-4)', async () => {
    render(() => problem(403, 'urn:scorecard:authz:forbidden'));

    expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
  });
});
