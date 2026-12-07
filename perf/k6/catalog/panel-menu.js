import http from 'k6/http';
import { authHeaders, loginWithOtp } from '../lib/auth.js';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = {
  vus: 5,
  iterations: 200,
  thresholds: readThresholds('panel-menu'),
};

export function setup() {
  const phone = __ENV.CATALOG_MANAGER_PHONE;
  if (!phone) {
    throw new Error('CATALOG_MANAGER_PHONE is required');
  }
  return loginWithOtp('restaurant', phone);
}

export default function (session) {
  const res = http.get(`${baseUrl()}/v1/r/menu`, { headers: authHeaders(session), tags: { name: 'panel-menu' } });
  expectStatus(res, 200, 'restaurant panel menu');
}
