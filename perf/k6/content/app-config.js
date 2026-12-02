import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { readThresholds } from '../lib/thresholds.js';

// GET /v1/app/config: public, called by every app on start.
export const options = {
  vus: 5,
  iterations: 200,
  thresholds: readThresholds('app-config'),
};

export default function () {
  expectStatus(http.get(`${baseUrl()}/v1/app/config`, { tags: { name: 'app-config' } }), 200, 'app config');
}
