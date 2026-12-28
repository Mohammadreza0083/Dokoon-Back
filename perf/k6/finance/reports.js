import { check } from 'k6';
import { expectStatus } from '../lib/checks.js';
import { financeGet, financeSession } from '../lib/restaurant-finance.js';
import { readThresholds } from '../lib/thresholds.js';

const tag = 'restaurant-reports';
export const options = { vus: 5, iterations: 200, thresholds: readThresholds(tag) };
export const setup = financeSession;

export default function (session) {
  const period = ['today', 'week', 'month'][__ITER % 3];
  const response = financeGet(session, `reports?period=${period}`, tag);
  if (expectStatus(response, 200, tag)) {
    check(response.json(), {
      'report contains the requested period': (report) => report.period === period,
      'report contains order counts and a chart': (report) => Number.isInteger(report.orders) && Array.isArray(report.chart),
    });
  }
}
