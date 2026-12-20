import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('promos') };

export default function () {
  const token = __ENV.CUSTOMER_TOKEN;
  if (!token) throw new Error('CUSTOMER_TOKEN is required');
  const city = __ENV.CITY_ID ? `?cityId=${encodeURIComponent(__ENV.CITY_ID)}` : '';
  const res = http.get(`${baseUrl()}/v1/promos${city}`, {
    headers: { Authorization: `Bearer ${token}` }, tags: { name: 'promos' },
  });
  expectStatus(res, 200, 'customer promos');
}
