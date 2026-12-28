# تست کارایی (k6)

- هر endpoint: `perf/k6/<module>/<endpoint>.js` با `options.thresholds = readThresholds()` یا `writeThresholds()` از `lib/thresholds.js` (p95 خواندن ۲۰۰ و نوشتن ۴۰۰ میلی‌ثانیه).
- `BASE_URL` ریشه‌ی API است (بدون `/v1`). ورود با `loginWithOtp` به `OTP_DEV_CODE` نیاز دارد (فقط dev/staging) و مقدار پیش‌فرض ندارد.
- بودجه‌ی rate-limit برای تست بار فقط در env همان محیط تست بالا برده می‌شود (`RateLimiting__Budgets__*`)، هرگز در کد.
- هرگز روی production اجرا نشود.

## اجرا
خودآزمایی کتابخانه (بدون `BASE_URL` و `OTP_DEV_CODE`):

```bash
docker run --rm -v "$PWD/perf/k6:/k6:ro" -w /k6 grafana/k6:1.8.3 run selftest/lib.test.js
```

smoke روی stack محلی:

```bash
docker run --rm --network dokoon_default -e BASE_URL=http://api:8080 -v "$PWD/perf/k6:/k6:ro" -w /k6 grafana/k6:1.8.3 run smoke/health.js
```

سناریوهای مالی رستوران در مسیر `finance/` با `RESTAURANT_ACCESS_TOKEN` یا `RESTAURANT_PHONE` و `OTP_DEV_CODE` اجرا می‌شوند. سناریوهای جزئیات و PDF می‌توانند `SETTLEMENT_ID` را از محیط بگیرند. در نبود آن، اولین تسویه از فهرست همان رستوران انتخاب می‌شود و دادهٔ تست باید سفارش تحویل‌شده داشته باشد.
