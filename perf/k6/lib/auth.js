import http from 'k6/http';
import { baseUrl } from './config.js';
import { expectStatus } from './checks.js';

// Paths exactly as in the three contracts (relative to /v1).
export const AUDIENCES = {
  customer: { request: '/auth/otp/request', verify: '/auth/otp/verify' },
  restaurant: { request: '/r/auth/otp/request', verify: '/r/auth/otp/verify' },
  courier: { request: '/c/auth/otp', verify: '/c/auth/verify' },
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
  expectStatus(http.post(`${root}${paths.request}`, JSON.stringify({ phone }), params), 200, `${audience} otp request`);

  const verified = http.post(`${root}${paths.verify}`, JSON.stringify({ phone, code, deviceId: 'k6' }), params);
  if (!expectStatus(verified, 200, `${audience} otp verify`)) {
    throw new Error(`${audience} sign-in failed with status ${verified.status}`);
  }
  const body = verified.json();
  return { accessToken: body.accessToken, refreshToken: body.refreshToken };
}

export function authHeaders(session) {
  return { Authorization: `Bearer ${session.accessToken}` };
}
