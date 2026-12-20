import { check } from 'k6';
import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('reviewList') };

export function setup() {
  if (!__ENV.FOOD_ID) throw new Error('FOOD_ID is required');
  return { foodId: __ENV.FOOD_ID };
}

export default function ({ foodId }) {
  const response = http.get(`${baseUrl()}/v1/foods/${foodId}/reviews`, { tags: { name: 'reviewList' } });
  if (expectStatus(response, 200, 'food reviews')) {
    check(response.json(), {
      'page has at most 20 reviews': ({ items }) => Array.isArray(items) && items.length <= 20,
      'distribution has five buckets': ({ distribution }) => Array.isArray(distribution) && distribution.length === 5,
    });
  }
}
