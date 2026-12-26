import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { seededSupportTicket, supportWriteHeaders } from '../lib/support.js';
import { writeThresholds } from '../lib/thresholds.js';

const name = 'ticket-message';
export const options = { vus: 2, iterations: 20, thresholds: writeThresholds(name) };

export function setup() {
  return seededSupportTicket();
}

export default function (data) {
  const response = http.post(data.root + '/tickets/' + data.ticketId + '/messages',
    JSON.stringify({ text: 'Performance test reply' }),
    { headers: supportWriteHeaders(data.headers), tags: { name } });
  expectStatus(response, 201, name);
}
