import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

// Read budget: the courier profile joins a few small rows.
export const options = { vus: 5, iterations: 200, thresholds: readThresholds('onboardingCourierMe') };

export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  return { session };
}

export default function (session) {
  const response = http.get(baseUrl() + '/v1/c/me', {
    headers: { Cookie: `__Host-loghmechi_session=${session.session}` },
    tags: { name: 'onboardingCourierMe' },
  });
  expectStatus(response, 200, 'courier profile');
}
