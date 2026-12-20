// Smoke test through `web` (nginx → API), inside the compose network (plan 0001, Risks: k6 thresholds).
// Spec 0002: Karne needs a session. Each VU signs in once (Boreas or Kuzey owner) and refreshes every
// 5 iterations. The refresh cookie is Secure and the network here is http, so the Cookie header is built by hand.
import http from 'k6/http';
import { check, fail, sleep } from 'k6';

const BASE = __ENV.BASE_URL || 'http://web';
const PASSWORD = __ENV.SEED_PASSWORD;
const USERS = [
  { email: 'sahip@boreas.test', organization: 'Boreas Mühendislik' },
  { email: 'sahip@kuzey.test', organization: 'Kuzey Enerji' },
];
const REFRESH_COOKIE = '__Host-scorecard-refresh';
const CSRF = { 'X-Requested-With': 'scorecard' };

export const options = {
  vus: 2,
  duration: '10s',
  thresholds: {
    checks: ['rate==1'],
    http_req_failed: ['rate==0'],
    http_req_duration: ['p(95)<2000'],
  },
};

// Per VU (k6 runs one JS runtime per VU): the session of this VU.
let session = null;
let iteration = 0;

function refreshCookieOf(response) {
  const cookies = response.cookies[REFRESH_COOKIE];
  return cookies && cookies.length > 0 ? cookies[0].value : null;
}

function signIn(user) {
  const response = http.post(`${BASE}/api/auth/login`, JSON.stringify({ email: user.email, password: PASSWORD }), {
    headers: { 'Content-Type': 'application/json' },
  });
  const ok = check(response, {
    'POST /api/auth/login is 200': (r) => r.status === 200,
    'login names the own organization': (r) => r.json('profile.organizationName') === user.organization,
  });
  if (!ok) fail(`login failed: ${response.status}`);
  return { user, accessToken: response.json('accessToken'), refreshToken: refreshCookieOf(response) };
}

function refresh() {
  const response = http.post(`${BASE}/api/auth/refresh`, null, {
    headers: { ...CSRF, Cookie: `${REFRESH_COOKIE}=${session.refreshToken}` },
  });
  check(response, {
    'POST /api/auth/refresh is 200': (r) => r.status === 200,
    'refresh rotates the cookie': (r) => refreshCookieOf(r) !== null && refreshCookieOf(r) !== session.refreshToken,
  });
  session = { ...session, accessToken: response.json('accessToken'), refreshToken: refreshCookieOf(response) };
}

export default function () {
  if (!PASSWORD) fail('SEED_PASSWORD is not set');
  if (session === null) session = signIn(USERS[(__VU - 1) % USERS.length]);
  iteration += 1;
  if (iteration % 5 === 0) refresh();

  const page = http.get(`${BASE}/`);
  check(page, {
    'GET / is 200': (r) => r.status === 200,
    'GET / is HTML': (r) => String(r.headers['Content-Type']).includes('text/html'),
    'GET / sends CSP': (r) => String(r.headers['Content-Security-Policy']).includes("frame-ancestors 'none'"),
  });

  const health = http.get(`${BASE}/health`);
  check(health, {
    'GET /health is 200': (r) => r.status === 200,
    'GET /health is Healthy': (r) => r.body === 'Healthy',
  });

  const scorecard = http.get(`${BASE}/api/scorecard`, { headers: { Authorization: `Bearer ${session.accessToken}` } });
  check(scorecard, {
    'GET /api/scorecard is 200': (r) => r.status === 200,
    'GET /api/scorecard has no data': (r) => r.json('hasData') === false,
    'GET /api/scorecard is the own organization': (r) => r.json('organizationName') === session.user.organization,
  });

  sleep(0.5);
}
