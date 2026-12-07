import { check } from 'k6';
import http from 'k6/http';
import { authHeaders } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('customerAddresses') };

export function setup() {
  const accessToken = __ENV.CUSTOMER_ACCESS_TOKEN;
  if (!accessToken) throw new Error('CUSTOMER_ACCESS_TOKEN is required');
  return { accessToken };
}

export default function (session) {
  const response = http.get(baseUrl() + '/v1/addresses?limit=5', {
    headers: authHeaders(session),
    tags: { name: 'customerAddresses' },
  });
  if (expectStatus(response, 200, 'customer addresses')) {
    check(response.json(), {
      'page contains at most five addresses': ({ items }) => Array.isArray(items) && items.length <= 5,
      'page contains a nullable cursor': ({ nextCursor }) => nextCursor === null || typeof nextCursor === 'string',
    });
  }
}
