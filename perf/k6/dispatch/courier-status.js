import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

// Write budget: one presence row is upserted per toggle.
export const options = { vus: 5, iterations: 200, thresholds: writeThresholds('dispatchCourierStatus') };

// The courier app keeps its session in HttpOnly cookies, so a write also needs the CSRF token.
// COURIER_SESSION is the __Host-loghmechi_session value of a signed-in courier.
export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  const csrf = http.get(baseUrl() + '/v1/c/auth/csrf', { headers: { Cookie: `__Host-loghmechi_session=${session}` } });
  expectStatus(csrf, 200, 'courier csrf');
  const token = csrf.json('token');
  const csrfCookie = csrf.cookies['lc_csrf'][0].value;
  return { cookie: `__Host-loghmechi_session=${session}; lc_csrf=${csrfCookie}`, token };
}

export default function (auth) {
  const response = http.put(baseUrl() + '/v1/c/status', JSON.stringify({ online: true }), {
    headers: {
      'Content-Type': 'application/json',
      Cookie: auth.cookie,
      'X-CSRF-Token': auth.token,
    },
    tags: { name: 'dispatchCourierStatus' },
  });
  expectStatus(response, 200, 'courier status');
}
