import http from 'k6/http';
import { authHeaders } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

// Read budget: the registration status is one small indexed read.
export const options = { vus: 5, iterations: 200, thresholds: readThresholds('onboardingRegistrationStatus') };

export function setup() {
  const accessToken = __ENV.RESTAURANT_ACCESS_TOKEN;
  if (!accessToken) throw new Error('RESTAURANT_ACCESS_TOKEN is required');
  return { accessToken };
}

export default function (session) {
  const response = http.get(baseUrl() + '/v1/r/registration/status', {
    headers: authHeaders(session),
    tags: { name: 'onboardingRegistrationStatus' },
  });
  expectStatus(response, 200, 'restaurant registration status');
}
