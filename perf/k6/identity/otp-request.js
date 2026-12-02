import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { randomPhone } from '../lib/auth.js';
import { writeThresholds } from '../lib/thresholds.js';

// POST /v1/auth/otp/request. The server also throttles per client address (20 codes per hour), and
// a load generator is one address: keep iterations under that budget per run, or run from several hosts.
export const options = {
  vus: 2,
  iterations: 16,
  thresholds: writeThresholds('otp-request'),
};

export default function () {
  const res = http.post(
    `${baseUrl()}/v1/auth/otp/request`,
    JSON.stringify({ phone: randomPhone() }),
    { headers: { 'Content-Type': 'application/json' }, tags: { name: 'otp-request' } },
  );
  expectStatus(res, 200, 'otp request');
}
