import http from 'k6/http';
import { baseUrl } from '../lib/config.js';
import { expectStatus } from '../lib/checks.js';
import { readThresholds } from '../lib/thresholds.js';

export const options = {
  vus: 5,
  iterations: 200,
  thresholds: readThresholds('catalog-search'),
};

export default function () {
  const query = encodeURIComponent(__ENV.SEARCH_TERM || 'kebab');
  const res = http.get(`${baseUrl()}/v1/search?q=${query}`, { tags: { name: 'catalog-search' } });
  expectStatus(res, 200, 'public catalog search');
}
