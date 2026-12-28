import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

const name = 'courier-consent';
export const options = { vus: 2, iterations: 20, thresholds: writeThresholds(name) };

export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required');
  const cookie = `__Host-loghmechi_session=${session}`;
  const response = http.get(baseUrl() + '/v1/c/auth/csrf', { headers: { Cookie: cookie } });
  if (!expectStatus(response, 200, 'courier csrf')) throw new Error('Courier CSRF request failed');
  return { cookie: `${cookie}; lc_csrf=${response.cookies.lc_csrf[0].value}`, token: response.json('token') };
}

export default function ({ cookie, token }) {
  const response = http.put(baseUrl() + '/v1/c/consent', JSON.stringify({ performance: false, analytics: false }), {
    headers: { 'Content-Type': 'application/json', Cookie: cookie, 'X-CSRF-Token': token },
    tags: { name },
  });
  expectStatus(response, 204, name);
}
