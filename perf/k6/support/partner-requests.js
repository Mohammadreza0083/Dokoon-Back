import http from 'k6/http';
import { randomPhone } from '../lib/auth.js';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

const name = 'partner-requests';
export const options = { vus: 2, iterations: 20, thresholds: writeThresholds(name) };

export function setup() {
  const cityId = __ENV.PARTNER_CITY_ID;
  if (!cityId) throw new Error('PARTNER_CITY_ID is required');
  return { cityId };
}

export default function ({ cityId }) {
  const request = { kind: 'restaurant', name: 'Test applicant', phone: randomPhone(), cityId,
    extra: { business: 'Test restaurant', address: 'Test address' } };
  const response = http.post(baseUrl() + '/v1/partner-requests', JSON.stringify(request), {
    headers: { 'Content-Type': 'application/json' }, tags: { name },
  });
  expectStatus(response, 201, name);
}
