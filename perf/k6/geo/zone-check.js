import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { authHeaders, loginWithOtp, randomPhone } from '../lib/auth.js';
import { readThresholds } from '../lib/thresholds.js';

// GET /v1/geo/zone-check: signed in, PostGIS ST_Covers on the GIST index.
export const options = {
  vus: 5,
  iterations: 200,
  thresholds: readThresholds('zone-check'),
};

let session = null; // per VU

export default function () {
  if (session === null) {
    session = loginWithOtp('customer', randomPhone());
  }

  // Spread points over a box around Tehran, so the query is not served from one cached plan path.
  const lat = 35.6 + Math.random() * 0.2;
  const lng = 51.2 + Math.random() * 0.4;
  const res = http.get(`${baseUrl()}/v1/geo/zone-check?lat=${lat}&lng=${lng}`,
    { headers: authHeaders(session), tags: { name: 'zone-check' } });
  expectStatus(res, 200, 'zone check');
}
