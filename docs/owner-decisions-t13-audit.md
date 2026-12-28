# بررسی تصمیم‌های مالک — T13

مبنای بررسی: شاخهٔ `feature/KAN-74-owner-decisions`. وجود تست در جدول به معنای اجرای آن در این شاخه نیست؛ آنچه اجرا شده در بخش «نتیجهٔ اجرای محلی» آمده است.

| ردیف | وضعیت و شواهد |
|---|---|
| ۲ | بخشی تأیید شد. `CourierStatementLedger.FreezeAsync` هفتهٔ کامل شنبه تا جمعهٔ تهران را فریز می‌کند؛ `CourierSettlement.Freeze` و `CourierBalance.Calculate` کسر نقد و تفکیک سهم عضو ناوگان با `FleetId` را اعمال می‌کنند. تست `CourierStatementLedgerTests.Freeze_separates_own_work_from_fleet_work_and_confirms_only_the_requested_city_version` و `CourierStatementTests` موجودند. اما `FrozenStatementHandler.Handle(FreezeRestaurantStatementCommand)` تمام سفارش‌های نهایی‌نشده تا زمان فعلی را می‌گیرد و هفته‌بندی رستوران را تضمین نمی‌کند؛ اصلاح آن به تسک مالی وابسته است و اینجا انجام نشده است. |
| ۳ | تأیید از روی کد و تست موجود: `BrowserGatewayAdminHandler.RegisterAsync`، `BrowserGatewayActionHandler.Apply` و `MarkDefaultAsync`، `GatewayDirectory.IsProtected` و `DefaultId`. تست‌های `BrowserGatewayActionTests.A_draft_is_tested_activated_and_made_default_before_the_old_default_is_archived`، `Concurrent_changes_always_leave_exactly_one_active_default` و `The_database_refuses_a_second_default_and_a_disabled_default` وجود دارند. فعال بودن واقعی زیبال و زرین‌پال و تنظیم اعتبارنامه‌های محیطی بررسی نشده است. |
| ۵ | تأیید از روی کد و تست موجود: `PromoCode.FundedBy` برابر `platform` است؛ `OrderPricer` تخفیف بعد از اقلام را اعمال می‌کند، `RestaurantAmounts.Calculate` کاهش تخفیف دکون را از مبلغ ناخالص رستوران کسر نمی‌کند. `Food.CustomerPriceAt` و `CatalogCardsProvider.FoodsForCheckoutAsync` قیمت تخفیف رستوران را اعمال می‌کنند؛ حالت‌های `special` و `festival` در `MenuRequests`. تست‌های `PlaceOrderPromoTests.Placement_carries_the_discount_into_the_order_reservation_and_payment`، `FoodDiscountTests.A_food_with_a_discount_charges_the_discount_price_until_it_ends` و `RestaurantAmountsTests.Uses_order_rate_and_deducts_only_cash_held_by_the_restaurant`. |
| ۱۷ | تأیید از روی `DispatchWavePolicy.Default` و `DeliveryJob.BeginWave`، انتخاب‌های `SelectNoCourierChoice` و خطای `COURIER_FOUND`. تست‌های `ScheduledDispatchTests.Empty_waves_keep_their_deadlines_and_city_repeats_offer_again_after_not_found`، `OfferWaveTests.Completing_all_three_windows_sets_not_found_once_and_search_continues` و `NoCourierChoiceTests` موجودند. قاعدهٔ تازهٔ مالک (2026-12-29): اگر پیک بعد از موج سوم انصراف دهد، یک موج ۶۰ ثانیه‌ای دیگر در کل شهر جست‌وجو می‌شود و بعد پیام «پیدا نشد» می‌آید؛ در `DeliveryJob.Withdraw` و `BeginWave`، با تست `ScheduledDispatchTests.A_withdrawal_after_the_last_wave_searches_the_city_once_more_before_not_found`. |
| ۱۸ | انجام شد: `OwnCourierLimitValidation` در `AdminRestaurantDeliveryHandler.Handle(SetAdminRestaurantDelivery)` و `PanelHandlers.Handle(SetRestaurantSettingsCommand)` سقف مقدار تازه را بررسی می‌کند و خطای اعتبارسنجی ۴۲۲ برمی‌گرداند؛ مقدار قدیمیِ بیش از سقف مانع ذخیرهٔ تنظیمات نامرتبط نمی‌شود. تست `OwnCourierLimitHandlerTests` دو حالت تجاوز ادمین، دو حالت مقدار جدید پنل و یک حالت ذخیرهٔ نامرتبط را پوشش می‌دهد. ثبت‌نام رستوران هم اکنون `deliveryProvider`، `ownCourierFee` و `ownCourierRadiusKm` را می‌گیرد، با همان سقف می‌سنجد و هنگام تأیید به رستوران منتقل می‌کند. |
| ۲۴ | تأیید از روی `CourierRegistration.Handle(UploadCourierDocumentCommand)` و `PartnerDocument.Resubmit`: تغییر اشاره‌گر مدرک بدون حذف فایل قدیمی؛ `IPartnerDocuments` عملیات حذف ندارد. `StorageMaintenance.DeleteUntrackedAsync` فقط اشیای بدون ردیف آپلود را حذف می‌کند؛ ردیف آپلود قدیمی باقی می‌ماند. تست‌های `PartnerDocumentTests.Renewal_retains_the_row_and_resets_review_and_expiry` و `StorageMaintenanceTests.Orphan_cleanup_deletes_only_old_objects_without_a_row` موجودند. تاریخچهٔ اتصال مدرک به فایل و تست یکپارچهٔ ذخیرهٔ هر دو فایل پس از جایگزینی تأیید نشده است. |
| ۲۸ | `OrderNotificationConsumers` و `PaymentNotificationConsumers` رویدادهای مشتری را منتشر می‌کنند. `NotificationsOptionsValidator` برای هر قالب غایب، خالی یا `CHANGE_ME` فقط نوع پیامک را در هشدار ثبت می‌کند؛ راه‌اندازی یا ارسال اعلان‌های دیگر متوقف نمی‌شود. `SmsNotifier.ResolveAsync` چنین قالبی را قبل از خواندن شماره و سفارش نادیده می‌گیرد. تست `SmsTemplateDiagnosticsTests` این رفتار را پوشش می‌دهد. تنظیم چهار قالب در `.env.example` و `deploy/docker-compose.yml` اضافه شده؛ شناسهٔ واقعی قالب‌ها باید در محیط قرار گیرد و ارسال واقعی تأیید نشده است. |

## تنظیمات محیط و قرارداد

متغیرهای اختیاری `Notifications__Sms__Templates__order_rejected`، `Notifications__Sms__Templates__order_canceled_by_restaurant`، `Notifications__Sms__Templates__order_expired` و `Notifications__Sms__Templates__payment_refunded` در Compose به API منتقل می‌شوند. مقدار خالی یا `CHANGE_ME` ارسال همان نوع پیامک را غیرفعال می‌کند. هیچ شناسهٔ واقعی در کد قرار نگرفته است.

در ثبت‌نام رستوران سه فیلد اختیاری اضافه شده است (`docs/contracts/restaurant-registration-delivery.md`). در ذخیرهٔ تنظیمات تحویل رستوران از پنل ادمین، مقادیر بالاتر از سقف ادمین همان خطای ۴۲۲ اعتبارسنجی را می‌گیرند. migration تازه: `20261229030000_Onboarding_RestaurantDelivery`.

## نتیجهٔ اجرای محلی

- ساخت هر دو پروژهٔ تست با `-warnaserror` بدون خطا یا هشدار.
- تست‌های جدید اعلان‌ها: ۷ از ۷؛ کل پروژه: ۳۸ از ۳۸ با تنظیم موقت `Logging__EventLog__LogLevel__Default=None`. در اجرای پیش‌فرض ویندوز، ۶ تست قبلی اعتبارسنجی راه‌اندازی به‌دلیل نداشتن مجوز نوشتن در Event Log شکست خوردند (۳۲ از ۳۸). هیچ تست یا تنظیم مخزن برای این محدودیت تغییر نکرد.
- تست‌های جدید سقف: ۵ از ۵؛ کل پروژهٔ Catalog: ۱۴۰ از ۱۴۰.
- پیش از اصلاح، سه تست تشخیص قالب و سه تست رفتاری سقف به دلیل رفتار نامطلوب موجود شکست خوردند.

## جاهایی که مبلغ گرد می‌شود (T3، فقط فهرست)

پاسخ مالک «رند نکن اصلاً» هنوز یک ابهام دارد: تومان واحد صحیح است و درصد گرفتن گاهی کسر تومان می‌سازد. تا روشن شدن آن، کد تغییر نکرده است.

| محل | رفتار فعلی |
|---|---|
| `FinanceCommission.Amount` (کمیسیون رستوران و پیک، برای هر سفارش؛ کمیسیون پس از بازپرداخت هم از همین است) | کسر تومان حذف می‌شود، به نفع رستوران و پیک |
| `CommissionOrderReads` (گزارش کمیسیون در SQL) | همان قاعده، با تقسیم صحیح |
| `AdminOrderPresentation`، فقط سفارش‌های قدیمیِ بدون نرخ پیک | گرد به نزدیک‌ترین تومان؛ ممکن است با صورت‌حساب یک تومان فرق کند |
| `PromoCode` (تخفیف درصدی) | کسر تومان حذف می‌شود |
| `RestaurantSettlements` و `FrozenRestaurantStatement` (نرخ میانگین نمایشی) | دو رقم اعشار؛ روی مبلغ اثری ندارد |
