import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { supportSession } from '../lib/support.js';
import { readThresholds } from '../lib/thresholds.js';

const name = 'ticket-settings';
export const options = { vus: 2, iterations: 20, thresholds: readThresholds(name) };

export function setup() {
  return supportSession('restaurant');
}

export default function (data) {
  const response = http.get(data.root + '/settings', { headers: data.headers, tags: { name } });
  expectStatus(response, 200, name);
}
