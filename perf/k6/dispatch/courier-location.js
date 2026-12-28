import http from 'k6/http';
import { sleep } from 'k6';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

// Write budget: the location upsert is the hot path of the courier heartbeat.
// One VU only: the endpoint allows one report per user per three seconds, so parallel VUs would
// share the same bucket and measure 429s instead of the write.
export const options = { vus: 1, iterations: 30, thresholds: writeThresholds('dispatchCourierLocation') };

const LAT = 35.712345;
const LNG = 51.456789;

// The courier app keeps its session in HttpOnly cookies, so a write also needs the CSRF token.
// COURIER_SESSION is the __Host-loghmechi_session value of a signed-in courier.
export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  const csrf = http.get(baseUrl() + '/v1/c/auth/csrf', { headers: { Cookie: `__Host-loghmechi_session=${session}` } });
  expectStatus(csrf, 200, 'courier csrf');
  const token = csrf.json('token');
  const csrfCookie = csrf.cookies['lc_csrf'][0].value;
  const cookie = `__Host-loghmechi_session=${session}; lc_csrf=${csrfCookie}`;
  // A location report needs an online courier (or an active job): make the run self-contained.
  const online = http.put(baseUrl() + '/v1/c/status', JSON.stringify({ online: true }), {
    headers: { 'Content-Type': 'application/json', Cookie: cookie, 'X-CSRF-Token': token },
  });
  expectStatus(online, 200, 'courier online');
  return { cookie, token };
}

export default function (auth) {
  const response = http.post(
    baseUrl() + '/v1/c/location',
    JSON.stringify({ lat: LAT, lng: LNG }),
    {
      headers: {
        'Content-Type': 'application/json',
        Cookie: auth.cookie,
        'X-CSRF-Token': auth.token,
      },
      tags: { name: 'dispatchCourierLocation' },
    },
  );
  expectStatus(response, 204, 'courier location');
  // Stay under the one-per-three-seconds policy so every iteration measures the write.
  sleep(3.05);
}
