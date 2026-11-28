// __ENV is read inside functions only, so importing a library never fails by itself.

/** API root without a trailing slash and without /v1. */
export function baseUrl() {
  const url = __ENV.BASE_URL;
  if (!url) {
    throw new Error('BASE_URL is required');
  }
  return url.replace(/\/+$/, '');
}
