import http from 'k6/http';
import { check } from 'k6';
import { authHeaders } from '../lib/auth.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

// Run against staging with a short-lived admin bearer token granted payments.manage.
export const options = { vus: 5, iterations: 200, thresholds: readThresholds('adminRefunds') };

export function setup() {
  const accessToken = __ENV.ADMIN_ACCESS_TOKEN;
  if (!accessToken) throw new Error('ADMIN_ACCESS_TOKEN is required');
  return { accessToken };
}

export default function (session) {
  const path = `${baseUrl()}/v1/admin/payments/refunds?status=manual_required`;
  const params = { headers: authHeaders(session), tags: { name: 'adminRefunds' } };
  const page = http.get(path, params);
  if (!checkPage(page)) return;

  const cursor = page.json('nextCursor');
  if (cursor) checkPage(http.get(`${path}&cursor=${encodeURIComponent(cursor)}`, params));
}

function checkPage(response) {
  return check(response, {
    'refund page contains only manual refunds': (r) =>
      r.status === 200 && Array.isArray(r.json('items'))
        && r.json('items').every((refund) => refund.status === 'manual_required'),
  });
}
