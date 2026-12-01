import { check } from 'k6';
import { READ_P95_MS, WRITE_P95_MS, readThresholds, writeThresholds } from '../lib/thresholds.js';
import * as auth from '../lib/auth.js';
import * as config from '../lib/config.js';

const { AUDIENCES } = auth;

// Run WITHOUT -e BASE_URL / -e OTP_DEV_CODE so the fail-closed checks are exercised.
// Modules must not read __ENV at import time; only inside their functions.
export const options = { vus: 1, iterations: 1, thresholds: { checks: ['rate==1'] } };

function throws(fn) { try { fn(); return false; } catch (_) { return true; } }

export default function () {
  check(null, {
    'read p95 is 200ms': () => READ_P95_MS === 200,
    'write p95 is 400ms': () => WRITE_P95_MS === 400,
    'read thresholds use p95<200': () => JSON.stringify(readThresholds()).includes('p(95)<200'),
    'write thresholds use p95<400': () => JSON.stringify(writeThresholds()).includes('p(95)<400'),
    'error budget below 1%': () => readThresholds().http_req_failed[0] === 'rate<0.01',
    'customer otp path matches contract': () => AUDIENCES.customer.request === '/auth/otp/request',
    'restaurant otp path matches contract': () => AUDIENCES.restaurant.verify === '/r/auth/otp/verify',
    'courier otp path matches contract': () => AUDIENCES.courier.request === '/c/auth/otp' && AUDIENCES.courier.verify === '/c/auth/verify',
    'baseUrl fails closed without BASE_URL': () => __ENV.BASE_URL !== undefined || throws(() => config.baseUrl()),
    'login fails closed without OTP_DEV_CODE': () => __ENV.OTP_DEV_CODE !== undefined || throws(() => auth.loginWithOtp('customer', '09120000000')),
  });
}
