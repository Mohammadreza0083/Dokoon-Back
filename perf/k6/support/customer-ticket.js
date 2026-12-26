import http from 'k6/http';
import { authHeaders, loginWithOtp } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

const name = 'customer-ticket';
export const options = { vus: 2, iterations: 20, thresholds: writeThresholds(name) };

export function setup() {
  const phone = __ENV.CUSTOMER_PHONE;
  if (!phone) throw new Error('CUSTOMER_PHONE is required');
  return { session: loginWithOtp('customer', phone) };
}

export default function ({ session }) {
  const response = http.post(baseUrl() + '/v1/support/tickets',
    JSON.stringify({ reasonCode: 'other', text: 'Performance test ticket' }), {
      headers: {
        ...authHeaders(session),
        'Content-Type': 'application/json',
        'Idempotency-Key': `k6-${name}-${Date.now()}-${__VU}-${__ITER}`,
      },
      tags: { name },
    });
  expectStatus(response, 201, name);
}
