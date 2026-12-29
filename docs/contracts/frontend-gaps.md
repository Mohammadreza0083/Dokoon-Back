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

شناسه‌های فنی مثل هدر `X-Dokoon-Client`، مقدار `DOKOON` و نام کوکی‌ها در این PR عوض نشده‌اند. به تصمیم مالک (۲۰۲۶-۱۲-۲۹) آن‌ها هم به نام لقمه‌چی می‌روند، در PR بعدی و با فهرست کامل «قدیم ← جدید».

## هنوز ساخته نشده

- `POST /r/debt/payment`
- `POST /r/orders/{id}/dokoon-courier/quote` و `POST /r/orders/{id}/dokoon-courier`
