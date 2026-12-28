import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

export const options = { vus: 1, iterations: 1, thresholds: writeThresholds('dispatchStage') };

export function setup() {
  const { COURIER_SESSION: session, CSRF_TOKEN: csrf, ORDER_ID: orderId } = __ENV;
  if (!session || !csrf || !orderId) throw new Error('COURIER_SESSION, CSRF_TOKEN, and ORDER_ID are required');
  return { session, csrf, orderId };
}

// Use an assigned order at toRest or pickup.
export default function ({ session, csrf, orderId }) {
  const response = http.post(`${baseUrl()}/v1/c/orders/${orderId}/stage`, JSON.stringify({ stage: 'pickup' }), {
    headers: { Cookie: `__Host-loghmechi_session=${session}`, 'X-CSRF-Token': csrf, 'Content-Type': 'application/json' },
    tags: { name: 'dispatchStage' },
  });
  expectStatus(response, 200, 'advance to pickup');
}
