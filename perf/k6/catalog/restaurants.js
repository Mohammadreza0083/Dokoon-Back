import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = {
  vus: 5,
  iterations: 200,
  thresholds: readThresholds('restaurants'),
};

export default function () {
  const res = http.get(`${baseUrl()}/v1/restaurants?limit=20`, { tags: { name: 'restaurants' } });
  expectStatus(res, 200, 'public restaurants');
}
