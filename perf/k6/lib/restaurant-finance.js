import http from 'k6/http';
import { authHeaders, loginWithOtp } from './auth.js';
import { baseUrl } from './config.js';

export function financeSession() {
  if (__ENV.RESTAURANT_ACCESS_TOKEN) return { accessToken: __ENV.RESTAURANT_ACCESS_TOKEN };
  const phone = __ENV.RESTAURANT_PHONE;
  if (!phone) throw new Error('Set RESTAURANT_ACCESS_TOKEN or RESTAURANT_PHONE');
  return loginWithOtp('restaurant', phone);
}

export function financeGet(session, path, tag) {
  return http.get(`${baseUrl()}/v1/r/${path}`, {
    headers: authHeaders(session),
    tags: { name: tag },
  });
}

export function financeSettlement() {
  const session = financeSession();
  if (__ENV.SETTLEMENT_ID) return { session, settlementId: __ENV.SETTLEMENT_ID };
  const list = financeGet(session, 'settlements', 'finance-fixture');
  if (list.status !== 200) throw new Error(`Settlement fixture lookup returned ${list.status}`);
  const settlementId = list.json()[0]?.id;
  if (!settlementId) throw new Error('The restaurant fixture needs a settlement from a delivered order');
  return { session, settlementId };
}
