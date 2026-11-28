// Default budgets (spec: reads <= 200 ms and writes <= 400 ms at p95 on staging).
export const READ_P95_MS = 200;
export const WRITE_P95_MS = 400;

function thresholds(p95, tag) {
  const duration = tag ? `http_req_duration{name:${tag}}` : 'http_req_duration';
  return {
    [duration]: [`p(95)<${p95}`],
    http_req_failed: ['rate<0.01'],
    checks: ['rate>0.99'],
  };
}

/** @param {string=} tag value of the request's "name" tag, to measure one endpoint only */
export function readThresholds(tag) {
  return thresholds(READ_P95_MS, tag);
}

export function writeThresholds(tag) {
  return thresholds(WRITE_P95_MS, tag);
}
