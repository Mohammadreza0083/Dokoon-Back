import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { loginWithOtp, randomPhone } from '../lib/auth.js';
import { writeThresholds } from '../lib/thresholds.js';

// POST /v1/auth/refresh. Refresh tokens are single use, so every VU signs in once and then follows
// its own chain of rotations; reusing an old token would sign the whole login out.
export const options = {
  vus: 2,
  iterations: 60,
  thresholds: writeThresholds('refresh'),
};

let session = null; // per VU

export default function () {
  if (session === null) {
    session = loginWithOtp('customer', randomPhone());
  }

  const res = http.post(
    `${baseUrl()}/v1/auth/refresh`,
    JSON.stringify({ refreshToken: session.refreshToken }),
    { headers: { 'Content-Type': 'application/json' }, tags: { name: 'refresh' } },
  );
  if (expectStatus(res, 200, 'refresh')) {
    session = { accessToken: res.json('accessToken'), refreshToken: res.json('refreshToken') };
  } else {
    session = null;
  }
}
