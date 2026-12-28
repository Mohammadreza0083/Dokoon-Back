import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { supportSession, supportWriteHeaders } from '../lib/support.js';
import { writeThresholds } from '../lib/thresholds.js';

const name = 'courier-ticket';
export const options = { vus: 2, iterations: 20, thresholds: writeThresholds(name) };

export function setup() {
  return supportSession('courier');
}

export default function (data) {
  const response = http.post(data.root + '/tickets',
    JSON.stringify({ reasonCode: 'other', text: 'Performance test ticket' }),
    { headers: supportWriteHeaders(data.headers), tags: { name } });
  expectStatus(response, 201, name);
}
