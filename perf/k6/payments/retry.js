import http from 'k6/http';
import { check } from 'k6';
import { authHeaders } from '../lib/auth.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

// POST /v1/orders/{id}/payment/retry - the client asks for a new attempt while the order is payable.
// Use a sandbox order. After the initial attempts, the script measures the attempt cap.
export const options = { vus: 5, iterations: 200, thresholds: writeThresholds('paymentRetry') };

export function setup() {
  const accessToken = __ENV.CUSTOMER_ACCESS_TOKEN;
  const orderId = __ENV.ORDER_ID;
  if (!accessToken) throw new Error('CUSTOMER_ACCESS_TOKEN is required');
  if (!orderId) throw new Error('ORDER_ID is required');
  return { accessToken, orderId };
}

export default function (session) {
  const response = http.post(`${baseUrl()}/v1/orders/${session.orderId}/payment/retry`, null, {
    headers: { ...authHeaders(session), 'Idempotency-Key': `k6-${__ITER}-${__VU}` },
    tags: { name: 'paymentRetry' },
    responseCallback: http.expectedStatuses(200, 409),
  });
  check(response, {
    'retry starts or reaches the attempt limit': (r) =>
      r.status === 200 || (r.status === 409 && r.json('code') === 'PAYMENT_ATTEMPTS_EXCEEDED'),
  });
}
