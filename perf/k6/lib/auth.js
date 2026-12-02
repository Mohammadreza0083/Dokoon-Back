import http from 'k6/http';
import { baseUrl } from './config.js';
import { expectStatus } from './checks.js';

// Paths exactly as in the three contracts (relative to /v1).
export const AUDIENCES = {
  customer: { request: '/auth/otp/request', verify: '/auth/otp/verify', requestStatus: 200, cookies: false },
  restaurant: { request: '/r/auth/otp/request', verify: '/r/auth/otp/verify', requestStatus: 200, cookies: false },
  // The courier PWA keeps its session in HttpOnly cookies: k6's cookie jar carries them.
  courier: { request: '/c/auth/otp', verify: '/c/auth/verify', requestStatus: 204, cookies: true },
};

/** Signs in with the fixed code that exists only in dev and staging. No default: fails closed. */
export function loginWithOtp(audience, phone) {
  const code = __ENV.OTP_DEV_CODE;
  if (!code) {
    throw new Error('OTP_DEV_CODE is required');
  }
  const paths = AUDIENCES[audience];
  if (!paths) {
    throw new Error(`unknown audience: ${audience}`);
  }

  const root = `${baseUrl()}/v1`;
  const params = { headers: { 'Content-Type': 'application/json' } };
  expectStatus(http.post(`${root}${paths.request}`, JSON.stringify({ phone }), params), paths.requestStatus, `${audience} otp request`);

  const verified = http.post(`${root}${paths.verify}`, JSON.stringify({ phone, code, deviceId: 'k6' }), params);
  if (!expectStatus(verified, 200, `${audience} otp verify`)) {
    throw new Error(`${audience} sign-in failed with status ${verified.status}`);
  }
  if (paths.cookies) {
    return { cookies: true };
  }
  const body = verified.json();
  return { accessToken: body.accessToken, refreshToken: body.refreshToken };
}

/** A cookie session needs no header: the VU's cookie jar sends it. */
export function authHeaders(session) {
  return session.cookies ? {} : { Authorization: `Bearer ${session.accessToken}` };
}

/** A fresh, valid-looking test number, so the per-number OTP throttle never trips across iterations. */
export function randomPhone() {
  return `0912${String(Math.floor(Math.random() * 1e7)).padStart(7, '0')}`;
}
