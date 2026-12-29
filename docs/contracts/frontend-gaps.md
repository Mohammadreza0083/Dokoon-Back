# رفع کمبودهای اتصال فرانت — KAN-74

## توکن اپ اندروید پیک

- با `X-Dokoon-Client: courier-android`، پاسخ `POST /v1/c/auth/verify` همان `Me` است به‌همراه `accessToken`، `refreshToken` و `expiresInSec`. هیچ کوکی‌ای داده نمی‌شود.
- درخواست‌ها با `Authorization: Bearer <accessToken>` فرستاده می‌شوند.
- `POST /v1/c/auth/refresh` با همان هدر و بدنهٔ `{"refreshToken": "..."}` جفت تازه برمی‌گرداند. refresh token یک‌بارمصرف است؛ استفادهٔ دوباره از آن کل نشست را باطل می‌کند.
- **کار فرانت:** عمر access token پانزده دقیقه است. اپ باید `refreshToken` را هم در Keystore نگه دارد و بعد از ۴۰۱ یک بار refresh کند.
- وب (`courier-web` یا بدون هدر) مثل قبل فقط کوکی می‌گیرد و هیچ توکنی در بدنه نیست.

## سؤال‌های پرتکرار

- `GET /v1/r/faq` و `GET /v1/c/faq` آرایهٔ `{q, a}` برمی‌گردانند؛ تا وقتی ادمین چیزی ننوشته، آرایه خالی است.
- فهرست رستوران همان `restaurantFaq` تنظیمات پشتیبانی است. فهرست پیک فیلد تازه و اختیاری `courierFaq` در همان `PUT /v1/admin/support/settings` است؛ نبودنش مقدار قبلی را پاک نمی‌کند و آرایهٔ خالی آن را خالی می‌کند.
- **کار فرانت:** پنل ادمین برای نوشتن `courierFaq` فرم لازم دارد.

## بدهی رستوران

`GET /v1/r/debt` مقدار `outstanding`، `cap`، `warnAt`، `level`، `cashDisabled`، `cashDisabledReason` و `lastOffsets` (حداکثر ۱۰ مورد) را می‌دهد. مبلغ و سقف همان است که هنگام ثبت سفارش نقدی بررسی می‌شود.

## ادمین اول

ادمینی که با `Admin__BootstrapPhone` و `Admin__BootstrapPassword` ساخته می‌شود نقش `super` می‌گیرد و بدون `AdminPanel__Assignments` وارد پنل می‌شود. نام و ایمیل اختیاری‌اند: `Admin__BootstrapName` و `Admin__BootstrapEmail`. ادمین اولی که قبلاً بدون نقش ساخته شده، اگر همان شماره هنوز در env باشد، در راه‌اندازی بعدی نقش می‌گیرد؛ رمزش تغییر نمی‌کند.

## تغییر نام به لقمه‌چی و دامنهٔ تازه

دامنه `loghmechiapp.ir` است. API فقط این مبدأها را می‌پذیرد: `https://loghmechiapp.ir`، `https://app.loghmechiapp.ir`، `https://panel.loghmechiapp.ir`، `https://courier.loghmechiapp.ir` و `https://admin.loghmechiapp.ir`. `dokoonapp.ir` دیگر پذیرفته نمی‌شود. لینک دعوت `https://loghmechiapp.ir/i/{code}` است و scheme برگشت اپ‌ها `ir.loghmechiapp.customer`، `ir.loghmechiapp.restaurant` و `ir.loghmechiapp.courier` است.

متن‌هایی که عوض شدند: مقدار پیش‌فرض `brand` در تنظیمات عمومی ادمین (لقمه‌چی)، برچسب «پیک لقمه‌چی» در خروجی مالی، نام فایل PDF تسویه (`loghmechi-settlement-<id>.pdf`) و عنوان مستندات API.

### شناسه‌های فنی هم عوض شدند (ناسازگار با فرانت فعلی)

نام قدیم دیگر پذیرفته نمی‌شود. فرانت و بک‌اند باید با هم منتشر شوند.

| بخش | قدیم | جدید |
|---|---|---|
| هدر کلاینت | `X-Dokoon-Client` | `X-Loghmechi-Client` |
| کوکی CSRF که JavaScript می‌خواند | `dk_csrf` | `lc_csrf` |
| کوکی‌های نشست (HttpOnly) | `__Host-dokoon_*` | `__Host-loghmechi_*` |
| `deliveryProvider`، `payer`، `fault` و فیلترهایشان | `DOKOON` | `LOGHMECHI` |
| `defaultCourier` و `courier` در بدنهٔ `ready` | `dokoon` | `loghmechi` |
| تنظیمات رستوران | `fallbackToDokoon` | `fallbackToLoghmechi` |
| مالی | `dokoonCourierFee`، `dokoonCourierFees`، `dokoonDiscount`، `dokoonCost`، `dokoonOwes` | `loghmechiCourierFee`، `loghmechiCourierFees`، `loghmechiDiscount`، `loghmechiCost`، `loghmechiOwes` |
| کد خطا | `NOT_DOKOON_ORDER` | `NOT_LOGHMECHI_ORDER` |

بعد از انتشار، همهٔ کاربرها یک بار باید دوباره وارد شوند، چون نام کوکی نشست عوض شده است. مقدارهای ذخیره‌شده در دیتابیس با migration تبدیل می‌شوند.

مسیر پیک کمکی هم `/r/orders/{id}/loghmechi-courier` و اکشن آن `request_loghmechi_courier` است.

## پرداخت آنلاین بدهی

POST /v1/r/debt/payment با amount (تومان) و هدر Idempotency-Key؛ خروجی provider، redirectUrl و expiresAt. نتیجه بازگشت در debtPay ثبت می‌شود. بعد از debt.updated مانده را به‌روزرسانی کنید.

## درخواست پیک کمکی لقمه‌چی

مسیرهای POST /v1/r/orders/{id}/loghmechi-courier/quote و POST /v1/r/orders/{id}/loghmechi-courier برای پیک کمکی هستند. quote پنج دقیقه معتبر است؛ تأیید با quoteId و acknowledged=true و هدر Idempotency-Key انجام می‌شود. مبلغ مشتری تغییر نمی‌کند.

دکمه‌های سفارش از `allowedActions` می‌آیند و هر اکشن مسیر هم‌نام خودش را دارد:

- `reject` سفارش جدید را رد می‌کند و سفارش در حال آماده‌سازی را لغو می‌کند. مسیر `/cancel` هم مثل قبل کار می‌کند.
- `ship` یعنی پیک خود رستوران راه افتاد.
- `deliver` سفارش پیک خود رستوران و سفارش حضوری آماده را کامل می‌کند. مسیر `/delivered` هم همین کار را می‌کند.
- `handover` تحویل به پیک لقمه‌چی است.

اختلاف کرایه بعد از تحویل در `adjustments` همان سفارش (سطح اول پاسخ، چون `finance` هنوز در پاسخ سفارش نیست) و در `adjustmentItems` تسویه می‌آید؛ هر دو با شکل `FinanceAdjustment` قرارداد: `kind`، `label`، `amount` منفی، `payer` و `at`.

تا وقتی متن قوانین همکاری از پنل محتوا منتشر نشده، گرفتن قیمت پیک کمکی 503 با کد `PARTNER_TERMS_UNAVAILABLE` می‌دهد.
