import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { randomPhone } from '../lib/auth.js';
import { writeThresholds } from '../lib/thresholds.js';

// POST /v1/auth/otp/verify with the dev/staging fixed code (OTP_DEV_CODE, no default).
// Only the verify call is measured; each iteration needs its own code, so it requests one first.
export const options = {
  vus: 2,
  iterations: 16,
  thresholds: writeThresholds('otp-verify'),
};

export default function () {
  const code = __ENV.OTP_DEV_CODE;
  if (!code) {
    throw new Error('OTP_DEV_CODE is required');
  }

  const root = `${baseUrl()}/v1`;
  const params = { headers: { 'Content-Type': 'application/json' } };
  const phone = randomPhone();
  expectStatus(http.post(`${root}/auth/otp/request`, JSON.stringify({ phone }), params), 200, 'otp request');

  const res = http.post(
    `${root}/auth/otp/verify`,
    JSON.stringify({ phone, code, deviceId: 'k6' }),
    { ...params, tags: { name: 'otp-verify' } },
  );
  expectStatus(res, 200, 'otp verify');
}
