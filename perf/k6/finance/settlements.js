import { check } from 'k6';
import { expectStatus } from '../lib/checks.js';
import { financeGet, financeSession } from '../lib/restaurant-finance.js';
import { readThresholds } from '../lib/thresholds.js';

const tag = 'restaurant-settlements';
export const options = { vus: 5, iterations: 200, thresholds: readThresholds(tag) };
export const setup = financeSession;

export default function (session) {
  const response = financeGet(session, 'settlements', tag);
  if (expectStatus(response, 200, tag)) {
    check(response.json(), {
      'settlements contain server totals': (items) => Array.isArray(items)
        && items.every((item) => typeof item.id === 'string' && Number.isInteger(item.net)),
    });
  }
}
