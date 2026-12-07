# پیام تحویل به اجراکننده (GPT): پیاده‌سازی B-59، E4 و باقی‌مانده‌های E2/E3

> این متن را کامل به مدل اجراکننده بدهید. همه‌ی ارجاع‌ها به همین مخزن است.

## نقش و هدف
تو اجراکننده‌ی کد بک‌اند دکون هستی. تست‌های قرمز این فاز از قبل نوشته شده‌اند. کار تو این است که کد اصلی را طوری بنویسی که همه‌ی آن‌ها سبز شوند. **هیچ تستی را ویرایش، حذف یا skip نکن** و assertion را شل نکن. اگر به نظرت تستی غلط است، کار همان برانچ را متوقف کن و دلیلش را با نام تست گزارش بده.

## قبل از شروع بخوان
1. `CLAUDE.md` ریشه‌ی مخزن: قوانین الزامی معماری (CQRS با `Mediator`، endpoint لاغر، مرز ماژول، `Result`/`Error`، validator برای هر request)، ممنوعیت حرف فارسی در کد، `TimeProvider` و `Ids.New()`، و لاگ بدون داده‌ی حساس.
2. طرح اجرایی: `docs/superpowers/plans/2026-12-07-e4-catalog.md`. بخش ۲ تصمیم‌های مالک است. بخش‌های ۴ تا ۱۱ هر تسک را شرح می‌دهند. بخش ۱۳ قواعد سراسری است. بخش ۱۵ الگوی اسکلت، گیرها، Rulingهای ۱ تا ۱۷ و شمار تست‌های قرمز هر برانچ را دارد.
3. اسکیل امنیتی مالک (`dotnet-security`، اگر در دسترس است). این قواعد برای هر endpoint الزامی‌اند: deny-by-default، policy صریح، rate-limit، مقایسه‌ی زمان-ثابت، و hash برای هر رازی که ذخیره می‌شود.

## تصمیم‌های قطعی (تغییرشان نده)
- **CSRF:** کوکی `dk_csrf`. کلاینت نوعش را با هدر `X-Dokoon-Client` اعلام می‌کند. جزئیات در بخش ۴ طرح است.
- **هزینه‌ی ارسال:** هر رستوران یک مبلغ ثابت دارد.
- **رستوران‌ها:** از seed توسعه و fixtureهای تست می‌آیند. پنل ثبت‌نام رستوران در این فاز نیست.
- **Ruling ۱ (به‌روز شده):** discovery فقط با نشست مشتری کار می‌کند. این شامل `/v1/home`، `/v1/restaurants*`، `/v1/foods/{id}` و `/v1/search*` است. نشست می‌تواند bearer اپ یا کوکی سایت B-59 باشد.
  - بدون نشست پاسخ ۴۰۱ است و با نشست رستوران ۴۰۳.
  - هیچ مسیر E4 به `AnonymousAllowListTests` اضافه نمی‌شود.

## پشته‌ی برانچ‌ها
همه در worktree `backend/.worktrees/E4` هستند. هر برانچ روی برانچ قبلی ساخته شده و به ترتیب زیر پیاده می‌شود:

| # | برانچ | تسک |
|---|---|---|
| T1 | `feature/KAN-75-site-cookie-session` | B-59 نشست کوکی سایت |
| T2 | `feature/KAN-8-e4-groundwork` | ماژول Catalog، cursor امتیازی، نرمال‌سازی فارسی، seed |
| T3 | `feature/KAN-38-restaurant-read` | B-22 رستوران و خواندن مشتری |
| T4 | `feature/KAN-39-restaurant-panel` | B-23 پنل رستوران |
| T5 | `feature/KAN-40-menu` | B-24 منو + B-25 تخفیف |
| T6 | `feature/KAN-42-food-photos` | B-26 عکس غذا و اندازه‌های عمومی |
| T7 | `feature/KAN-43-home-search` | B-27 خانه، جستجو و پیشنهادها |
| T8 | `feature/KAN-37-favorites` | B-21 علاقه‌مندی‌ها (+ guard-rail معماری) |

## روال هر برانچ
1. روی برانچ همان تسک برو. فهرست قرمزها را از جدول «شمار تست‌های قرمز» در بخش ۱۵ طرح بگیر و با اجرای تست‌ها تأیید کن.
2. بدنه‌های `throw new NotImplementedException()` را پیاده کن و endpointها، migrationها و validatorهای لازم را اضافه کن. امضای اسکلت‌ها همان قرارداد تست‌هاست. فقط اگر کامپایل یا تست مجبورت کند تغییرشان بده.
3. کد را لایه‌به‌لایه بنویس:
   - Domain بدون وابستگی به فریم‌ورک.
   - Application شامل command/query، handler، validator و DTO با Mapperly.
   - Infrastructure شامل `DbContext` جدا برای هر schema و migration.
   - endpoint لاغر: bind، سپس `ISender.Send`، سپس `ToHttpResult`.
4. commitها Conventional و انگلیسی‌اند و کلید Jira همان برانچ را دارند، مثلاً `feat(catalog): implement restaurant discovery (KAN-38)`.
5. پیش از اعلام پایان: `bash scripts/pre-pr.sh` باید سبز باشد. این اسکریپت شامل build با `-warnaserror`، `dotnet format`، `scripts/verify-repo.sh` و همه‌ی تست‌ها با Testcontainers است. Docker باید روشن باشد.
6. برانچ‌های بالاتر را روی کار تازه بیاور:
   ```
   git checkout feature/KAN-37-favorites
   git rebase --update-refs <برانچی که تمام شد>
   ```
   ممکن است تداخل پیش بیاید. در آن صورت آن را درست کن و بعد build و تست را دوباره اجرا کن.
7. همین‌جا بایست و نتیجه را گزارش بده. بدون اجازه‌ی مالک push نکن، PR باز نکن و merge نکن.

## گیرهای شناخته‌شده
- **guard-railهای معماری:** حالا ماژول Catalog را هم اسکن می‌کنند.
  - هر request ورودی‌دار validator لازم دارد. `ReviewFoodPhotoCommand` در T6 هم شامل است.
  - endpoint نباید به Infrastructure یا `DbContext` ارجاع دهد.
- **مرز ماژول:** ماژول‌ها فقط از راه `*.Contracts` با هم حرف می‌زنند.
  - `IImagePublisher` در Media.Contracts است.
  - `IFavoriteRestaurants` در Customers.Contracts است.
  - `IRestaurantCatalog` در Catalog.Contracts است.
  - بین schemaها FK نگذار.
- **صفحه‌بندی:** فهرست‌های بزرگ‌شونده cursor می‌گیرند و queryها با Specification نوشته می‌شوند. استثناهای صفحه‌بندی فقط همان‌هایی‌اند که در `PagingGuardRailTests.KnownExempt` آمده‌اند.
- **OTP و راز:** فقط از `RandomNumberGenerator` می‌آیند. هر توکن یا رازی که ذخیره می‌شود hash می‌شود.
- **لاگ:** متن جستجو، موبایل، توکن و آدرس هرگز لاگ نمی‌شوند. تست‌ها این را با `Api.Logs` چک می‌کنند.
- **پکیج‌ها:** نسخه فقط در `Directory.Packages.props` می‌آید و مجوز باید MIT، Apache یا BSD باشد. پکیج‌های جایگزین: Mediator به جای MediatR، Mapperly به جای AutoMapper، و Shouldly به جای FluentAssertions.
- **خارج از تست‌ها:** خواندن ناشناس پیشوند `public/` در SeaweedFS کار deploy است (Ruling ۱۵). آن را در `deploy/` و runbook بیاور، نه در کد اپ.

## خروجی مورد انتظار از تو برای هر برانچ
گزارش کوتاه شامل این موارد:
- commitها.
- شمار تست‌ها پیش و پس، که باید همه سبز باشند.
- خروجی خلاصه‌ی `pre-pr.sh`.
- هر انحراف از طرح و دلیلش.
- هر «تصمیم لازم» که پیش آمد. این‌ها را خودت نگیر: پشت interface با پیاده‌سازی fake نگهشان دار و از مالک بپرس.
