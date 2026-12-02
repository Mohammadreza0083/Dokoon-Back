import http from 'k6/http';
import encoding from 'k6/encoding';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { authHeaders, loginWithOtp, randomPhone } from '../lib/auth.js';
import { writeThresholds } from '../lib/thresholds.js';

// POST /v1/uploads: decode, re-encode and store a small PNG. Budget "upload" is 20 per minute per address:
// raise RateLimiting__Budgets__Upload in the test environment only, never in code.
export const options = {
  vus: 2,
  iterations: 16,
  thresholds: writeThresholds('upload'),
};

// A 1 x 1 PNG (synthetic).
const PNG = encoding.b64decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==');

let session = null; // per VU

export default function () {
  if (session === null) {
    session = loginWithOtp('customer', randomPhone());
  }

  const res = http.post(`${baseUrl()}/v1/uploads`, { file: http.file(PNG, 'k6.png', 'image/png') },
    { headers: authHeaders(session), tags: { name: 'upload' } });
  expectStatus(res, 201, 'upload');
}
