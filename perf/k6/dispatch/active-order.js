import http from 'k6/http';
import { check, sleep } from 'k6';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 1, duration: '20s', thresholds: readThresholds('dispatchActiveOrder') };

export function setup() {
  if (!__ENV.COURIER_SESSION) throw new Error('COURIER_SESSION is required');
  return { session: __ENV.COURIER_SESSION };
}

export default function ({ session }) {
  const response = http.get(`${baseUrl()}/v1/c/orders/active`, {
    headers: { Cookie: `__Host-loghmechi_session=${session}` },
    tags: { name: 'dispatchActiveOrder' },
  });
  check(response, { 'active order or empty': (result) => result.status === 200 || result.status === 204 });
  sleep(1);
}
