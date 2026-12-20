// Smoke test through `web` (nginx → API), inside the compose network (plan 0001, Risks: k6 thresholds).
import http from 'k6/http';
import { check, sleep } from 'k6';

const BASE = __ENV.BASE_URL || 'http://web';

export const options = {
  vus: 2,
  duration: '10s',
  thresholds: {
    checks: ['rate==1'],
    http_req_failed: ['rate==0'],
    http_req_duration: ['p(95)<2000'],
  },
};

export default function () {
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

  const scorecard = http.get(`${BASE}/api/scorecard`);
  check(scorecard, {
    'GET /api/scorecard is 200': (r) => r.status === 200,
    'GET /api/scorecard has no data': (r) => r.json('hasData') === false,
  });

  sleep(0.5);
}
