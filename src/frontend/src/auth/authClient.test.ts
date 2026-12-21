import { describe, expect, it, vi } from 'vitest';
import {
  authFetch,
  callsTo,
  channelPair,
  deferred,
  headerOf,
  json,
  memoryLock,
  problem,
  signedIn,
  silentChannel,
  unauthorized,
  type Route,
} from '../test/auth';
import { AuthClient, SessionEndedError, UnreachableError } from './authClient';

const ok = () => json(200, { period: '2026 Q4', hasData: false, organizationName: 'Boreas Mühendislik' });

/** A scorecard route that accepts only the given access token. */
const acceptsOnly =
  (token: string): Route =>
  (init) =>
    headerOf(init, 'Authorization') === `Bearer ${token}` ? ok() : unauthorized();

function tab(routes: Record<string, Route>, options: Partial<ConstructorParameters<typeof AuthClient>[0]> = {}) {
  const fetchMock = authFetch(routes);
  const client = new AuthClient({ fetch: fetchMock, lock: memoryLock(), channel: silentChannel(), ...options });
  return { client, fetchMock };
}

async function signIn(client: AuthClient, token = 'access-1') {
  const outcome = await client.login('sahip@boreas.test', 'parola');
  expect(outcome.kind).toBe('signed-in');
  expect(client.current?.accessToken).toBe(token);
}

describe('authClient', () => {
  it('giriş: yanıtları ekran durumlarına eşler', async () => {
    const answers = [
      signedIn('access-1'),
      problem(401, 'urn:scorecard:auth:invalid-credentials'),
      problem(429, 'urn:scorecard:auth:locked'),
      problem(429, 'urn:scorecard:auth:rate-limited'),
      problem(503, 'urn:scorecard:unavailable'),
    ];
    const { client, fetchMock } = tab({ '/api/auth/login': () => answers.shift()! });

    const kinds = [];
    for (let i = 0; i < 5; i++) kinds.push((await client.login('sahip@boreas.test', 'parola')).kind);

    expect(kinds).toEqual(['signed-in', 'invalid', 'locked', 'rate-limited', 'unreachable']);
    const [, init] = callsTo(fetchMock, '/api/auth/login')[0]!;
    expect(init?.method).toBe('POST');
    expect(JSON.parse(init?.body as string)).toEqual({ email: 'sahip@boreas.test', password: 'parola' });
  });

  it('giriş: ağ hatası ulaşılamıyor', async () => {
    const client = new AuthClient({
      fetch: vi.fn(() => Promise.reject(new TypeError('Failed to fetch'))),
      lock: memoryLock(),
      channel: silentChannel(),
    });

    expect((await client.login('a@b.test', 'x')).kind).toBe('unreachable');
  });

  it('401 → tazele → bir kez yeniden dene', async () => {
    const { client, fetchMock } = tab({
      '/api/auth/login': () => signedIn('access-1'),
      '/api/auth/refresh': () => signedIn('access-2'),
      '/api/scorecard': acceptsOnly('access-2'),
    });
    await signIn(client);

    const response = await client.fetch('/api/scorecard', { headers: { Accept: 'application/json' } });

    expect(response.status).toBe(200);
    expect(callsTo(fetchMock, '/api/auth/refresh')).toHaveLength(1);
    const attempts = callsTo(fetchMock, '/api/scorecard');
    expect(attempts.map(([, init]) => headerOf(init, 'Authorization'))).toEqual(['Bearer access-1', 'Bearer access-2']);
    expect(headerOf(attempts[1]![1], 'Accept')).toBe('application/json');
  });

  it('401 → tazele → yine 401: üçüncü deneme yok, oturum biter', async () => {
    const { client, fetchMock } = tab({
      '/api/auth/login': () => signedIn('access-1'),
      '/api/auth/refresh': () => signedIn('access-2'),
      '/api/scorecard': () => unauthorized(),
    });
    await signIn(client);

    await expect(client.fetch('/api/scorecard')).rejects.toBeInstanceOf(SessionEndedError);
    expect(callsTo(fetchMock, '/api/scorecard')).toHaveLength(2);
    expect(client.current).toBeNull();
  });

  it('sessiz tazeleme: sayfa açılışında oturum çerezle geri gelir', async () => {
    const { client, fetchMock } = tab({ '/api/auth/refresh': () => signedIn('access-9') });

    const session = await client.restore();

    expect(session?.accessToken).toBe('access-9');
    expect(client.current?.profile.organizationName).toBe('Boreas Mühendislik');
    const [, init] = callsTo(fetchMock, '/api/auth/refresh')[0]!;
    expect(init?.method).toBe('POST');
    expect(init?.credentials).toBe('same-origin');
    expect(headerOf(init, 'X-Requested-With')).toBe('scorecard');
  });

  it('profil izinleri taşır; izin listesi olmayan yanıt beklenmeyen biçimdir (spec 0003)', async () => {
    const { client } = tab({ '/api/auth/refresh': () => signedIn('access-9') });
    expect((await client.restore())?.profile.permissions).toContain('users.read');

    const noPermissions = { name: 'Selim Boreas', role: 'Sahip', organizationName: 'Boreas Mühendislik' };
    const broken = tab({ '/api/auth/refresh': () => json(200, { accessToken: 'a', expiresAt: 'x', profile: noPermissions }) });
    await expect(broken.client.restore()).rejects.toBeInstanceOf(UnreachableError);
    const notText = tab({
      '/api/auth/refresh': () => json(200, { accessToken: 'a', expiresAt: 'x', profile: { ...noPermissions, permissions: [1] } }),
    });
    await expect(notText.client.restore()).rejects.toBeInstanceOf(UnreachableError);
  });

  it('sessiz tazeleme: çerez yoksa oturum yok, 5xx ulaşılamıyor', async () => {
    expect(await tab({ '/api/auth/refresh': () => unauthorized() }).client.restore()).toBeNull();
    await expect(
      tab({ '/api/auth/refresh': () => problem(503, 'urn:scorecard:unavailable') }).client.restore(),
    ).rejects.toBeInstanceOf(UnreachableError);
  });

  it('tazeleme başarısız → giriş', async () => {
    const { client } = tab({
      '/api/auth/login': () => signedIn('access-1'),
      '/api/auth/refresh': () => unauthorized(),
      '/api/scorecard': () => unauthorized(),
    });
    await signIn(client);
    const seen: Array<string | null> = [];
    client.subscribe((session) => seen.push(session?.accessToken ?? null));

    await expect(client.fetch('/api/scorecard')).rejects.toBeInstanceOf(SessionEndedError);

    expect(client.current).toBeNull();
    expect(seen).toEqual([null]); // the provider hears it and the app shows the sign-in screen
  });

  it('5xx ve ağ hatası ulaşılamıyor; oturum sürer', async () => {
    const { client } = tab({
      '/api/auth/login': () => signedIn('access-1'),
      '/api/scorecard': () => problem(503, 'urn:scorecard:unavailable'),
    });
    await signIn(client);

    await expect(client.fetch('/api/scorecard')).rejects.toBeInstanceOf(UnreachableError);
    expect(client.current?.accessToken).toBe('access-1');
  });

  it('eşzamanlı tazeleme sıraya girer: aynı sekmede iki 401, tek tazeleme', async () => {
    const refresh = deferred<Response>();
    const { client, fetchMock } = tab({
      '/api/auth/login': () => signedIn('access-1'),
      '/api/auth/refresh': () => refresh.promise,
      '/api/scorecard': acceptsOnly('access-2'),
    });
    await signIn(client);

    const both = Promise.all([client.fetch('/api/scorecard'), client.fetch('/api/scorecard')]);
    await vi.waitFor(() => expect(callsTo(fetchMock, '/api/auth/refresh')).toHaveLength(1));
    refresh.resolve(signedIn('access-2'));
    const responses = await both;

    expect(responses.map((r) => r.status)).toEqual([200, 200]);
    expect(callsTo(fetchMock, '/api/auth/refresh')).toHaveLength(1); // a second use would revoke the session (AC-9)
  });

  it('başka sekme bitirdiyse tazeleme atlanır', async () => {
    const lock = memoryLock(); // navigator.locks: shared by the tabs of one browser
    const [channelA, channelB] = channelPair();
    const refresh = deferred<Response>();
    const routes = { '/api/auth/refresh': () => refresh.promise };
    const a = tab(routes, { lock, channel: channelA });
    const b = tab(routes, { lock, channel: channelB });

    const first = a.client.refresh();
    const second = b.client.refresh(); // waits for the lock while tab A refreshes
    await vi.waitFor(() => expect(callsTo(a.fetchMock, '/api/auth/refresh')).toHaveLength(1));
    refresh.resolve(signedIn('access-from-a'));

    expect((await first).accessToken).toBe('access-from-a');
    expect((await second).accessToken).toBe('access-from-a'); // from A's broadcast, not a second refresh
    expect(callsTo(b.fetchMock, '/api/auth/refresh')).toHaveLength(0);
  });

  it('başka sekme yayını yoksa bekleyen sekme kendisi tazeler', async () => {
    const lock = memoryLock();
    const a = tab({ '/api/auth/refresh': () => signedIn('access-a') }, { lock });
    const b = tab({ '/api/auth/refresh': () => signedIn('access-b') }, { lock });

    await Promise.all([a.client.refresh(), b.client.refresh()]);

    expect(b.client.current?.accessToken).toBe('access-b');
    expect(callsTo(b.fetchMock, '/api/auth/refresh')).toHaveLength(1);
  });

  it('çıkış diğer sekmeye yayınlanır', async () => {
    const [channelA, channelB] = channelPair();
    const routes = {
      '/api/auth/refresh': () => signedIn('access-1'),
      '/api/auth/logout': () => new Response(null, { status: 204 }),
    };
    const a = tab(routes, { channel: channelA });
    const b = tab(routes, { channel: channelB });
    await a.client.restore();
    await b.client.restore();
    const heardByB: Array<string | null> = [];
    b.client.subscribe((session) => heardByB.push(session?.accessToken ?? null));

    await a.client.logout();

    expect(a.client.current).toBeNull();
    expect(b.client.current).toBeNull();
    expect(heardByB).toEqual([null]);
    const [, init] = callsTo(a.fetchMock, '/api/auth/logout')[0]!;
    expect(headerOf(init, 'X-Requested-With')).toBe('scorecard');
  });

  it('çıkış 503: oturum sürer, yayın yok', async () => {
    const [channelA, channelB] = channelPair();
    const routes = {
      '/api/auth/refresh': () => signedIn('access-1'),
      '/api/auth/logout': () => problem(503, 'urn:scorecard:unavailable'),
    };
    const a = tab(routes, { channel: channelA });
    const b = tab(routes, { channel: channelB });
    await a.client.restore();
    await b.client.restore();

    await expect(a.client.logout()).rejects.toBeInstanceOf(UnreachableError);

    expect(a.client.current?.accessToken).toBe('access-1');
    expect(b.client.current?.accessToken).toBe('access-1');
  });
});
