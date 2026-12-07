import http from 'k6/http';
import { authHeaders } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('customerMe') };

export function setup() {
  const accessToken = __ENV.CUSTOMER_ACCESS_TOKEN;
  if (!accessToken) throw new Error('CUSTOMER_ACCESS_TOKEN is required');
  return { accessToken };
}

export default function (session) {
  const response = http.get(baseUrl() + '/v1/me', {
    headers: authHeaders(session),
    tags: { name: 'customerMe' },
  });
  expectStatus(response, 200, 'customer profile');
}
