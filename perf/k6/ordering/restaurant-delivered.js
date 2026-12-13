import { check } from 'k6';
import http from 'k6/http';
import { authHeaders, loginWithOtp } from '../lib/auth.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

// POST /v1/r/orders/{id}/delivered: the restaurant closes a delivery it carried with its own courier.
// ORDER_ID must be an own-courier order in ON_THE_WAY. After the first call the order is delivered,
// so the following calls answer 409 ORDER_STATE_CONFLICT: the same read path, still measured.
export const options = {
  vus: 2,
  iterations: 16,
  thresholds: writeThresholds('restaurant-delivered'),
};

export function setup() {
  const phone = __ENV.RESTAURANT_PHONE;
  const orderId = __ENV.ORDER_ID;
  if (!phone) throw new Error('RESTAURANT_PHONE is required');
  if (!orderId) throw new Error('ORDER_ID is required');
  return { session: loginWithOtp('restaurant', phone), orderId };
}

export default function ({ session, orderId }) {
  const res = http.post(
    `${baseUrl()}/v1/r/orders/${orderId}/delivered`,
    JSON.stringify({ cashCollected: Number(__ENV.CASH_COLLECTED ?? 0) }),
    {
      headers: {
        ...authHeaders(session),
        'Content-Type': 'application/json',
        'Idempotency-Key': `k6-${__VU}-${__ITER}`,
      },
      tags: { name: 'restaurant-delivered' },
    },
  );
  check(res, {
    'delivered returns 200 or the repeat 409': (r) => r.status === 200 || r.status === 409,
  });
}
