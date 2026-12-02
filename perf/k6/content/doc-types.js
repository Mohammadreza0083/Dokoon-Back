import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { authHeaders, loginWithOtp, randomPhone } from '../lib/auth.js';
import { readThresholds } from '../lib/thresholds.js';

// GET /v1/r/doc-types: restaurant session (bearer).
export const options = {
  vus: 2,
  iterations: 100,
  thresholds: readThresholds('doc-types'),
};

let session = null; // per VU

export default function () {
  if (session === null) {
    session = loginWithOtp('restaurant', randomPhone());
  }

  const res = http.get(`${baseUrl()}/v1/r/doc-types`, { headers: authHeaders(session), tags: { name: 'doc-types' } });
  expectStatus(res, 200, 'restaurant doc types');
}
