import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

// Read budget: the live offer list of one courier.
export const options = { vus: 5, iterations: 200, thresholds: readThresholds('dispatchOffers') };

export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  return { session };
}

export default function (data) {
  const response = http.get(baseUrl() + '/v1/c/offers', {
    headers: { Cookie: `__Host-loghmechi_session=${data.session}` },
    tags: { name: 'dispatchOffers' },
  });
  expectStatus(response, 200, 'courier offers');
}
