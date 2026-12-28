# دسترسی مالی ادمین شهر (KAN-74، تصمیم ۳۲)

## ممیزی پیش از تغییر

همهٔ مسیرهای مالی زیر پیشوند `/v1` هستند. مجوز `payments.manage` از قبل در نقش ادمین شهر وجود دارد؛ دامنهٔ شهر از `IAdminCityScope` و انتساب معتبر Identity خوانده می‌شود، نه از توکن یا ورودی دلخواه کلاینت. نبود انتساب به معنای منع دسترسی است.

| مسیر | کنترل موجود پیش از T10 | نتیجه برای ادمین شهر / ادمین سراسری |
|---|---|---|
| `GET /admin/dashboard` | `GetAdminDashboardHandler` | فقط شهر خودش (فیلتر شهر ورودی جایگزین می‌شود) / شهر انتخابی یا همه |
| `GET /admin/restaurant-debts` | `ListRestaurantDebtsHandler` | فقط شهر خودش؛ فیلتر شهر بیگانه ۴۰۳ / همه یا شهر انتخابی |
| `GET /admin/settlements` | `FrozenStatementHandler` | فقط شهر خودش برای رستوران، پیک و ناوگان؛ شهر بیگانه ۴۰۳ / همه یا شهر انتخابی |
| `POST /admin/settlements/restaurants/{id}/finalize` | `FrozenStatementHandler` | تطبیق شهر پیش از تأیید رمز و انتخاب سفارش / همهٔ شهرها |
| `POST /admin/settlements/couriers/{id}/finalize` | `FreezeCourierStatementHandler` | تطبیق شهر پیش از رمز و ثبت دفتر تسویه / همهٔ شهرها |
| `POST /admin/settlements/{id}/copy` | `CopySettlementFieldHandler` | یافتن فقط در شهر خودش؛ شناسهٔ بیگانه مانند ناموجود ۴۰۴ / همهٔ شهرها |
| `POST /admin/settlements/{id}/payout` | `FrozenStatementHandler` | یافتن و ثبت تسویه فقط در شهر خودش؛ شناسهٔ بیگانه مانند ناموجود ۴۰۴ / همهٔ شهرها |
| `GET /admin/reports/commission` | `GetCommissionReportHandler` | فقط شهر خودش؛ فیلتر شهر بیگانه ۴۰۳ / همه یا شهر انتخابی |
| `GET /admin/exports/commission` | `AdminFinanceExportHandler` | دامنهٔ شهر هویت بر درخواست مقدم است / همه یا شهر انتخابی |
| `GET /admin/exports/settlements-restaurant` | `AdminFinanceExportHandler` | فقط شهر خودش / همه یا شهر انتخابی |
| `GET /admin/exports/settlements-courier` | `AdminFinanceExportHandler` | فقط شهر خودش / همه یا شهر انتخابی |
| `GET /admin/payments` | `AdminPaymentReadHandler` | سفارش و پرداخت فقط در شهر خودش / همه یا شهر انتخابی، شامل پرداخت بدون سفارش |
| `GET /admin/payments/{id}` | `AdminPaymentReadHandler` | شهر بیگانه و پرداخت بدون شهر ۴۰۴ / همه |
| `POST /admin/payments/{id}/inquiry` | `AdminPaymentInquiryHandler` | بررسی دامنهٔ سفارش پیش از استعلام / همه |
| `POST /admin/payments/{id}/refunds` | `AdminRefundRequestHandler` | بررسی دامنهٔ سفارش پیش از رمز و بازپرداخت / همه |
| `POST /admin/orders/{id}/refunds` | `AdminRefundRequestHandler` | بررسی دامنهٔ سفارش پیش از رمز و بازپرداخت / همه |
| `GET /admin/payments/refunds` | `ListRefundsQueryHandler` | **شکاف:** فقط مجوز، بدون دامنهٔ شهر |
| `POST /admin/payments/refunds/{id}/complete` | `CompleteRefundCommandHandler` | **شکاف:** فقط مجوز، بدون دامنهٔ شهر |
| `GET`, `PUT /admin/settings/finance` | `AdminFinanceSettingsHandler` | ۴۰۳ / مجاز |
| `GET`, `PUT /admin/settings/fault-costs` | `AdminFaultCostSettingsHandler` | ۴۰۳ / مجاز |
| `GET /admin/finance-overrides` | `ListAdminFinanceOverridesHandler` | ۴۰۳ / مجاز |
| `PUT /admin/restaurants/{id}/finance-overrides` | `RestaurantAdminHandler` | ۴۰۳ / مجاز |
| `GET`, `POST /admin/gateways`; `PUT /admin/gateways/{id}` | `BrowserGatewayAdminHandler` | ۴۰۳ / مجاز |
| `POST /admin/gateways/{id}/test` | `TestBrowserGatewayHandler` | ۴۰۳ / مجاز |
| `POST /admin/gateways/{id}/status`, `/default`, `/archive` | `BrowserGatewayActionHandler` | ۴۰۳ / مجاز |
| `GET /admin/sheba-requests`; `POST /admin/sheba-requests/{id}/decision` | `AdminShebaRequestHandler` | ۴۰۳ / مجاز |

## تغییر T10

فهرست بازپرداخت فقط بازپرداخت سفارش‌های متعلق به شهر ادمین را نمایش می‌دهد. صفحه‌بندی بعد از اعمال شهر انجام می‌شود؛ نشانگر صفحهٔ بعد به آخرین ردیف قابل مشاهده اشاره می‌کند. بازپرداخت بدون سفارش یا شهر معتبر فقط در دسترس ادمین سراسری است. تکمیل بازپرداخت با شناسهٔ شهر دیگر همان پاسخ ۴۰۴ شناسهٔ ناموجود را دارد و هیچ تغییر یا ثبت فعالیتی انجام نمی‌دهد. ادمین فاقد انتساب معتبر ۴۰۳ می‌گیرد. شکل درخواست و پاسخ تغییر نکرده است.

شواهد آزمون‌های پیشین برای مسیرهای بدون تغییر: `FrozenSettlementTests` (تسویه و خروجی)، `CourierStatementAdminTests` (شهر تسویهٔ پیک و ناوگان)، `CommissionReportTests` و `AdminFinanceExportTests` (گزارش و خروجی)، `AdminPaymentReadTests` و `AdminPaymentActionTests` (پرداخت و درخواست بازپرداخت)، `AdminFinanceSettingsTests`، `AdminFaultCostSettingsTests`، `BrowserGatewayActionTests`، `AdminFinanceOverrideTests` و `AdminShebaRequestTests`. آزمون‌های جدید `AdminRefundCityScopeTests` و `AdminRefundEndpointTests` به شکاف فهرست و تکمیل بازپرداخت می‌پردازند. خطای قراردادی موجود `FORBIDDEN_CITY` برای استعلام و درخواست بازپرداخت تغییر نکرده است و دادهٔ پرداخت را برنمی‌گرداند.
