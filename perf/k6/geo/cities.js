import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { readThresholds } from '../lib/thresholds.js';

// GET /v1/cities: public, read-only.
export const options = {
  vus: 5,
  iterations: 200,
  thresholds: readThresholds('cities'),
};

export default function () {
  expectStatus(http.get(`${baseUrl()}/v1/cities`, { tags: { name: 'cities' } }), 200, 'cities');
}
