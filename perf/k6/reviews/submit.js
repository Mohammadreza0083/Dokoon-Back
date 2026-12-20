import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';
import { SharedArray } from 'k6/data';
import exec from 'k6/execution';
import http from 'k6/http';

// Each staging fixture supplies a bearer and a food the customer recently received and has yet to review.
const submissions = new SharedArray('eligible submissions', () => {
  if (!__ENV.REVIEW_FIXTURES) throw new Error('REVIEW_FIXTURES must name a JSON file containing [{foodId, accessToken}]');
  const rows = JSON.parse(open(__ENV.REVIEW_FIXTURES));
  if (!rows.length || rows.some(({ foodId, accessToken }) => !foodId || !accessToken)) {
    throw new Error('Provide at least one foodId and accessToken pair');
  }
  return rows;
});

export const options = {
  vus: Math.min(5, submissions.length),
  iterations: submissions.length,
  thresholds: writeThresholds('reviewSubmit'),
};

export default function () {
  const { foodId, accessToken } = submissions[exec.scenario.iterationInTest];
  const response = http.post(`${baseUrl()}/v1/foods/${foodId}/reviews`, JSON.stringify({ stars: 5 }), {
    headers: {
      Authorization: `Bearer ${accessToken}`,
      'Content-Type': 'application/json',
      'Idempotency-Key': `k6-review-${Date.now()}-${exec.scenario.iterationInTest}`,
    },
    tags: { name: 'reviewSubmit' },
  });
  expectStatus(response, 201, 'submit food review');
}
