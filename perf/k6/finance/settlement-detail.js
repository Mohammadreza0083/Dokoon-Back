import { check } from 'k6';
import { expectStatus } from '../lib/checks.js';
import { financeGet, financeSettlement } from '../lib/restaurant-finance.js';
import { readThresholds } from '../lib/thresholds.js';

const tag = 'restaurant-settlement-detail';
export const options = { vus: 5, iterations: 200, thresholds: readThresholds(tag) };
export const setup = financeSettlement;

export default function ({ session, settlementId }) {
  const response = financeGet(session, `settlements/${encodeURIComponent(settlementId)}`, tag);
  if (expectStatus(response, 200, tag)) {
    check(response.json(), {
      'settlement matches the requested statement': (statement) => statement.id === settlementId,
      'settlement contains a net total': (statement) => Number.isInteger(statement.net),
    });
  }
}
