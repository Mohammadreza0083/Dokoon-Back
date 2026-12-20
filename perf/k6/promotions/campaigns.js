import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('campaigns') };

export default function () {
  const city = __ENV.CITY_ID ? `?cityId=${encodeURIComponent(__ENV.CITY_ID)}` : '';
  const res = http.get(`${baseUrl()}/v1/campaigns${city}`, { tags: { name: 'campaigns' } });
  expectStatus(res, 200, 'public campaigns');
}
