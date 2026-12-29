import { check } from 'k6';
import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('courierEarnings') };

export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  return { session };
}

export default function ({ session }) {
  const period = ['today', 'week', 'month'][__ITER % 3];
  const response = http.get(baseUrl() + '/v1/c/earnings?period=' + period, {
    headers: { Cookie: `__Host-loghmechi_session=${session}` },
    tags: { name: 'courierEarnings' },
  });
  if (expectStatus(response, 200, 'courier earnings')) {
    check(response.json(), {
      'reports the requested period': (earnings) => earnings.period === period,
      'totals and current balance are integers': ({ total, trips, avg, balance, cashHeld, loghmechiOwes }) =>
        [total, trips, avg, balance, cashHeld, loghmechiOwes].every(Number.isInteger),
      'chart matches the period total': ({ chart, total }) =>
        Array.isArray(chart) && chart.length <= 24 &&
        chart.every(({ label, amount }) => typeof label === 'string' && Number.isInteger(amount)) &&
        chart.reduce((sum, point) => sum + point.amount, 0) === total,
    });
  }
}
