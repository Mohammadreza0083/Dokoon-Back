import { check } from 'k6';

export function expectStatus(res, status, name) {
  return check(res, { [`${name} returns ${status}`]: (r) => r.status === status });
}
