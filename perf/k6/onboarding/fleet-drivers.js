import http from 'k6/http';
import { authHeaders } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

// Read budget: one keyset page of the fleet's drivers.
export const options = { vus: 5, iterations: 200, thresholds: readThresholds('onboardingFleetDrivers') };

export function setup() {
  const accessToken = __ENV.FLEET_ACCESS_TOKEN;
  if (!accessToken) throw new Error('FLEET_ACCESS_TOKEN is required');
  return { accessToken };
}

export default function (session) {
  const response = http.get(baseUrl() + '/v1/f/drivers?limit=20', {
    headers: authHeaders(session),
    tags: { name: 'onboardingFleetDrivers' },
  });
  expectStatus(response, 200, 'fleet drivers');
}
