import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = {
  vus: 5,
  iterations: 200,
  thresholds: readThresholds('restaurant-menu'),
};

export function setup() {
  const listed = http.get(`${baseUrl()}/v1/restaurants?limit=1`);
  if (!expectStatus(listed, 200, 'public restaurants')) {
    throw new Error('Restaurant discovery did not return a list');
  }
  const id = listed.json().items[0]?.id;
  if (!id) {
    throw new Error('The performance environment needs a visible restaurant');
  }
  return id;
}

export default function (id) {
  const res = http.get(`${baseUrl()}/v1/restaurants/${encodeURIComponent(id)}/menu`, { tags: { name: 'restaurant-menu' } });
  expectStatus(res, 200, 'public restaurant menu');
}
