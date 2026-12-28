import http from 'k6/http';
import { expectStatus } from '../lib/checks.js';
import { baseUrl } from '../lib/config.js';
import { writeThresholds } from '../lib/thresholds.js';

// Write budget: one accept per offer (the offer is single-use), so a run needs a fresh OFFER_ID.
export const options = { vus: 1, iterations: 1, thresholds: writeThresholds('dispatchOfferAccept') };

export function setup() {
  const session = __ENV.COURIER_SESSION;
  if (!session) throw new Error('COURIER_SESSION is required (the __Host-loghmechi_session value)');
  const csrf = __ENV.CSRF_TOKEN;
  if (!csrf) throw new Error('CSRF_TOKEN is required (the X-CSRF-Token of the courier session)');
  const offerId = __ENV.OFFER_ID;
  if (!offerId) throw new Error('OFFER_ID is required (a live offer of that courier)');
  return { session, csrf, offerId };
}

export default function (data) {
  const response = http.post(`${baseUrl()}/v1/c/offers/${data.offerId}/accept`, null, {
    headers: { Cookie: `__Host-loghmechi_session=${data.session}`, 'X-CSRF-Token': data.csrf },
    tags: { name: 'dispatchOfferAccept' },
  });
  expectStatus(response, 200, 'accept offer');
}
