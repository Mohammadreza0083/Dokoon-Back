import http from 'k6/http';
import { authHeaders, loginWithOtp } from './auth.js';
import { expectStatus } from './checks.js';
import { baseUrl } from './config.js';

export function supportSession(defaultAudience = 'customer') {
  const audience = __ENV.SUPPORT_AUDIENCE || defaultAudience;
  if (audience === 'courier') {
    const session = __ENV.COURIER_SESSION;
    if (!session) throw new Error('COURIER_SESSION is required');
    const cookie = `__Host-loghmechi_session=${session}`;
    const csrf = http.get(baseUrl() + '/v1/c/auth/csrf', { headers: { Cookie: cookie } });
    if (!expectStatus(csrf, 200, 'courier csrf')) throw new Error('Courier CSRF request failed');
    return {
      root: baseUrl() + '/v1/c/support',
      headers: {
        Cookie: `${cookie}; lc_csrf=${csrf.cookies.lc_csrf[0].value}`,
        'X-CSRF-Token': csrf.json('token'),
        Origin: __ENV.COURIER_ORIGIN || baseUrl(),
      },
    };
  }
  if (audience !== 'customer' && audience !== 'restaurant') throw new Error('Invalid SUPPORT_AUDIENCE');
  const phoneVar = audience === 'customer' ? 'CUSTOMER_PHONE' : 'RESTAURANT_PHONE';
  const phone = __ENV[phoneVar];
  if (!phone) throw new Error(`${phoneVar} is required`);
  return {
    root: baseUrl() + (audience === 'customer' ? '/v1/support' : '/v1/r/support'),
    headers: authHeaders(loginWithOtp(audience, phone)),
  };
}

export function seededSupportTicket(setupSession = supportSession) {
  const data = setupSession();
  const response = http.post(data.root + '/tickets',
    JSON.stringify({ reasonCode: 'other', text: 'Performance test fixture' }),
    { headers: supportWriteHeaders(data.headers) });
  if (!expectStatus(response, 201, 'seed ticket')) throw new Error('Ticket setup failed');
  return { ...data, ticketId: response.json('id') };
}

export function supportWriteHeaders(headers) {
  return {
    ...headers,
    'Content-Type': 'application/json',
    'Idempotency-Key': `k6-support-${Date.now()}-${__VU}-${__ITER}-${Math.random().toString(36).slice(2)}`,
  };
}
