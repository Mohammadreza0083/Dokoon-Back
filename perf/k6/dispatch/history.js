import { check } from 'k6';
import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

// GET /v1/c/orders/history: the courier's finished deliveries, keyset-paged.
export const options = { vus: 5, iterations: 200, thresholds: readThresholds('courierHistory') };

export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  return { session };
}

export default function (session) {
  const response = http.get(baseUrl() + '/v1/c/orders/history', {
    headers: { Cookie: `__Host-loghmechi_session=${session.session}` },
    tags: { name: 'courierHistory' },
  });
  if (expectStatus(response, 200, 'courier history')) {
    check(response.json(), {
      'page contains at most twenty items': ({ items }) => Array.isArray(items) && items.length <= 20,
      'page contains a nullable cursor': ({ nextCursor }) => nextCursor === null || typeof nextCursor === 'string',
    });
  }
}
