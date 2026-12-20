import { check } from 'k6';
import http from 'k6/http';
import { authHeaders } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('notificationList') };

export function setup() {
  const accessToken = __ENV.CUSTOMER_ACCESS_TOKEN;
  if (!accessToken) throw new Error('CUSTOMER_ACCESS_TOKEN is required');
  return { accessToken };
}

export default function (session) {
  const response = http.get(baseUrl() + '/v1/notifications', {
    headers: authHeaders(session),
    tags: { name: 'notificationList' },
  });
  if (expectStatus(response, 200, 'customer notification inbox')) {
    check(response.json(), {
      'notification page has up to twenty items': ({ items }) => Array.isArray(items) && items.length <= 20,
      'cursor is nullable': ({ nextCursor }) => nextCursor === null || typeof nextCursor === 'string',
    });
  }
}
