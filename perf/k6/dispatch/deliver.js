import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

export const options = { vus: 1, iterations: 1, thresholds: writeThresholds('dispatchDeliver') };

export function setup() {
  const { COURIER_SESSION: session, CSRF_TOKEN: csrf, ORDER_ID: orderId, CASH_COLLECTED: collected } = __ENV;
  if (!session || !csrf || !orderId) throw new Error('COURIER_SESSION, CSRF_TOKEN, and ORDER_ID are required');
  const cashCollected = collected === undefined ? undefined : Number(collected);
  if (cashCollected !== undefined && (!Number.isSafeInteger(cashCollected) || cashCollected < 0)) {
    throw new Error('CASH_COLLECTED must be a nonnegative integer when supplied');
  }
  return { session, csrf, orderId, cashCollected };
}

// Use an assigned order at handover and set CASH_COLLECTED for a cash order.
export default function ({ session, csrf, orderId, cashCollected }) {
  const response = http.post(`${baseUrl()}/v1/c/orders/${orderId}/deliver`, JSON.stringify({ cashCollected }), {
    headers: { Cookie: `__Host-loghmechi_session=${session}`, 'X-CSRF-Token': csrf, 'Content-Type': 'application/json' },
    tags: { name: 'dispatchDeliver' },
  });
  expectStatus(response, 200, 'deliver order');
}
