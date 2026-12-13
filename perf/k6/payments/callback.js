import http from 'k6/http';
import { check } from 'k6';
import { baseUrl } from '../lib/config.js';
import { readThresholds } from '../lib/thresholds.js';

// GET /v1/payments/callback/{provider} - the anonymous browser return from a gateway.
// Use a pending attempt from a stub or sandbox gateway. The first call verifies it;
// later calls measure the idempotent browser return.
export const options = { vus: 5, iterations: 100, thresholds: readThresholds('paymentCallback') };

export function setup() {
  const provider = __ENV.PAYMENT_PROVIDER || 'zibal';
  if (provider === 'zibal' && __ENV.PAYMENT_TRACK_ID) {
    return { provider, query: 'trackId=' + encodeURIComponent(__ENV.PAYMENT_TRACK_ID) + '&success=1' };
  }
  if (provider === 'zarinpal' && __ENV.PAYMENT_AUTHORITY) {
    return { provider, query: 'Authority=' + encodeURIComponent(__ENV.PAYMENT_AUTHORITY) + '&Status=OK' };
  }
  throw new Error('Set PAYMENT_TRACK_ID for zibal or PAYMENT_AUTHORITY for zarinpal');
}

export default function (session) {
  const url = `${baseUrl()}/v1/payments/callback/${session.provider}?${session.query}`;
  const response = http.get(url, { redirects: 0, tags: { name: 'paymentCallback', url: 'paymentCallback' } });
  check(response, {
    'callback redirects to the app': (r) => r.status === 302,
    'payment settles successfully': (r) => /[?&]result=ok(?:[&#]|$)/.test(r.headers.Location || ''),
  });
}
