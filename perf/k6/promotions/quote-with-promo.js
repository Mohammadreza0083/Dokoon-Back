import http from 'k6/http';
import { check } from 'k6';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = { vus: 5, iterations: 200, thresholds: readThresholds('quote-with-promo') };

export function setup() {
  const draft = __ENV.CHECKOUT_DRAFT_JSON;
  if (!__ENV.CUSTOMER_TOKEN || !draft) {
    throw new Error('CUSTOMER_TOKEN and CHECKOUT_DRAFT_JSON are required');
  }
  if (!JSON.parse(draft).promoCode) throw new Error('The checkout draft needs an applicable promoCode');
  return draft;
}

export default function (draft) {
  const response = http.post(`${baseUrl()}/v1/checkout/quote`, draft, {
    headers: { Authorization: `Bearer ${__ENV.CUSTOMER_TOKEN}`, 'Content-Type': 'application/json' },
    tags: { name: 'quote-with-promo' },
  });
  check(response, { 'quote applies the discount': r => r.status === 200 && r.json('promo.status') === 'ok' });
}
