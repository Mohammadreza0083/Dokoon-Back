import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { seededSupportTicket } from '../lib/support.js';
import { readThresholds } from '../lib/thresholds.js';

const name = 'ticket-detail';
export const options = { vus: 2, iterations: 20, thresholds: readThresholds(name) };

export function setup() {
  return seededSupportTicket();
}

export default function (data) {
  const response = http.get(data.root + '/tickets/' + data.ticketId, { headers: data.headers, tags: { name } });
  expectStatus(response, 200, name);
}
