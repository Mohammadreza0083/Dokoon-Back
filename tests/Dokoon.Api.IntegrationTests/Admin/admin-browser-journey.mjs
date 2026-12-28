import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { join } from 'node:path';

const require = createRequire(join(process.cwd(), 'package.json'));
const { chromium } = require('playwright');
const origin = process.env.DOKOON_E2E_ORIGIN;
const browser = await chromium.launch({
  channel: process.env.DOKOON_E2E_BROWSER_CHANNEL || undefined,
  args: ['--no-proxy-server'],
});
try {
  const context = await browser.newContext({ baseURL: origin, ignoreHTTPSErrors: true });
  const page = await context.newPage();
  page.setDefaultTimeout(30_000);
  page.on('pageerror', error => process.stderr.write(`Page error: ${error.message}\n`));

  await page.goto('/login');
  const form = page.locator('form');
  await form.locator('input').fill(process.env.DOKOON_E2E_PHONE);
  await form.locator('button[type=submit]').click();
  await form.locator('input[type=password]').fill(process.env.DOKOON_E2E_PASSWORD);
  const challenge = page.waitForResponse('**/api/v1/admin/auth/login');
  await form.locator('button[type=submit]').click();
  assert.equal((await challenge).status(), 200, 'Password verification');
  await form.locator('input[inputmode=numeric]').fill(process.env.DOKOON_E2E_OTP);
  const verified = page.waitForResponse('**/api/v1/admin/auth/otp/verify');
  const dashboard = page.waitForResponse('**/api/v1/admin/dashboard');
  await form.locator('button[type=submit]').click();
  assert.equal((await verified).status(), 200, 'One-time code verification');
  const dashboardResponse = await dashboard;
  assert.equal(dashboardResponse.status(), 200, 'Dashboard query');
  const dashboardData = await dashboardResponse.json();
  assert.equal(typeof dashboardData.tiles.ordersToday, 'number');
  await page.waitForURL(`${origin}/`);

  const cookies = await context.cookies();
  assert.ok(cookies.some(cookie => cookie.name === '__Host-loghmechi_admin_session' && cookie.httpOnly));
  assert.ok(cookies.some(cookie => cookie.name === 'lc_csrf' && !cookie.httpOnly));
  const request = (path, method = 'GET') => page.evaluate(async ({ path, method }) => {
    const response = await fetch(`/api/v1/admin/${path}`, { method, headers: { 'X-Loghmechi-Client': 'admin-web' } });
    return response.status;
  }, { path, method });
  assert.equal(await request('me'), 200, 'Current admin from session cookie');
  assert.equal(await request('customers'), 200, 'Customer list permission');
  assert.equal(await request('settings/order-pauses'), 200, 'City pause settings');
  assert.equal(await request('auth/logout', 'POST'), 403, 'Missing CSRF rejected');

  await page.getByRole('button', { name: /Fixture Admin/ }).click();
  const logout = page.waitForResponse('**/api/v1/admin/auth/logout');
  await page.getByRole('menuitem').last().click();
  assert.equal((await logout).status(), 204, 'Browser logout with CSRF');
  await page.waitForURL(/\/login(?:\?|$)/);
  assert.equal(await request('me'), 401, 'Revoked session');
  process.stdout.write('Admin browser journey passed.\n');
} finally {
  await browser.close();
}
