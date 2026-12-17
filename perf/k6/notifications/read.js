import http from 'k6/http';
import { authHeaders } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

// Use a dedicated performance-test account. This marks its notifications as read.
export const options = { vus: 5, iterations: 200, thresholds: writeThresholds('notificationRead') };

export function setup() {
  const accessToken = __ENV.CUSTOMER_ACCESS_TOKEN;
  if (!accessToken) throw new Error('CUSTOMER_ACCESS_TOKEN is required');
  return { accessToken };
}

export default function (session) {
  const response = http.post(baseUrl() + '/v1/notifications/read', JSON.stringify({ all: true }), {
    headers: { ...authHeaders(session), 'Content-Type': 'application/json' },
    tags: { name: 'notificationRead' },
  });
  expectStatus(response, 204, 'mark customer notifications as read');
}
