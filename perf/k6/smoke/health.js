import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = {
  vus: 2,
  iterations: 40,
  thresholds: readThresholds(),
};

export default function () {
  expectStatus(http.get(`${baseUrl()}/health/live`, { tags: { name: 'health-live' } }), 200, 'liveness');
}
