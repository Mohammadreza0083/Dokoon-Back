# Runner خودمیزبان روی سرور ایران

CI روی runnerهای GitHub اجرا می‌شود؛ **deploy** روی runner داخل ایران (labelهای `self-hosted, iran, staging` و `self-hosted, iran, production`). برای staging و production دو سرور (یا دست‌کم دو runner و دو کاربر) جدا استفاده شود.

## نصب
1. کاربر غیر root بسازید (مثلاً `dokoon-runner`) و فقط دسترسی Docker بدهید. توجه: عضو گروه `docker` عملاً دسترسی root دارد؛ ترجیحاً Docker rootless.
2. از مسیر **Settings → Actions → Runners → New self-hosted runner** فایل runner و توکن ثبت را بگیرید. توکن را هیچ‌جا ذخیره یا کامیت نکنید.
3. هنگام `config.sh` labelهای `iran` و `staging` (یا `production`) را بدهید و runner را به‌صورت سرویس نصب کنید.
4. ابزارهای لازم: Docker و Compose نسخه‌ی ۲.۲۴ به بالا (برای `!reset`)، git.
5. فایل راز هر محیط: `/etc/dokoon/staging.env` یا `/etc/dokoon/production.env`، مالک `root:dokoon-runner`، مجوز `640`. ساختارش همان `.env.example` است؛ `ASPNETCORE_ENVIRONMENT` را `Staging` یا `Production` و `ForwardedHeaders__KnownProxies__0` را IP پروکسی TLS بگذارید (بدون آن همه‌ی درخواست‌ها مدام redirect می‌شوند).
6. TLS جلوی API با reverse proxy (مثلاً Caddy یا nginx). پورت API فقط روی `127.0.0.1` است.
7. reverse proxy نباید `/health/ready` را روی اینترنت منتشر کند: بدون احراز هویت و rate limit است و به دیتابیس، Redis و ذخیره‌ساز وصل می‌شود.

## تنظیمات GitHub (کار مالک)
- محافظت برانچ `main`: PR اجباری و سبز بودن همه‌ی jobهای `ci`.
- Environment با نام `production` و **Required reviewers**؛ بدون آن تأیید دستی وجود ندارد. Environment `staging` هم ساخته شود.
- Secret `CONTRACTS_READ_TOKEN`: توکن fine-grained فقط‌خواندنی (Contents: read) روی مخزن فرانت. در PR از fork در دسترس نیست و job قرارداد آن‌جا شکست می‌خورد (عمدی).
- مخزن خصوصی بماند. runner خودمیزبان هرگز در مخزن عمومی استفاده نشود.
- در Settings → Actions اجرای workflow از fork نیازمند تأیید باشد.

## پشتیبان و محدودیت‌ها
- پشتیبان رمزنگاری‌شده‌ی روزانه‌ی Postgres و تمرین بازیابی (هنوز خودکار نشده؛ پیش از production لازم است).
- ریسک تحریم: اگر دسترسی runner به GitHub یا `ghcr.io` قطع شود، deploy متوقف می‌شود. جایگزین: آینه‌ی مخزن روی Gitea داخلی و registry داخلی؛ `scripts/deploy.sh` فقط به نام image و فایل env وابسته است.
