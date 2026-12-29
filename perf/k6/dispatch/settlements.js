import { check } from 'k6';
import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('courierSettlements') };

export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  return { session };
}

export default function ({ session }) {
  const response = http.get(baseUrl() + '/v1/c/settlements', {
    headers: { Cookie: `__Host-loghmechi_session=${session}` },
    tags: { name: 'courierSettlements' },
  });
  if (expectStatus(response, 200, 'courier settlements')) {
    check(response.json(), {
      'at most 52 settlements are returned': (rows) => Array.isArray(rows) && rows.length <= 52,
      'amounts, status, and masked banking details match the contract': (rows) =>
        Array.isArray(rows) && rows.every(({ amount, status, paidAt, shebaMasked }) =>
          Number.isInteger(amount) && (status === 'paid' ? typeof paidAt === 'string' :
            status === 'pending' && paidAt === null) &&
          typeof shebaMasked === 'string' && /^(?:|\u2022{4}[0-9]{4})$/.test(shebaMasked)),
    });
  }
}
