# تسک‌بندی بک‌اند دکون

> مبنا: `docs/superpowers/specs/2026-11-27-dokoon-backend-design.md`.
> Jira: پروژه‌ی `KAN` در `bonyadin2000.atlassian.net` (ساخته‌شده ۲۰۲۶-۱۱-۲۷).
> برچسب‌های Jira: `backend` + نام ماژول (مثلاً `identity`)؛ تسک‌های منتظر تصمیم مالک برچسب `blocked-by-decision` دارند.
> وابستگی‌ها در Jira به‌صورت لینک «Blocks» (۸۴ لینک).
> نام برانچ هر تسک: `feature/KAN-xxx-short-name` با کلید Jira همان تسک.

## نگاشت به Jira
| Epic | کلید | | Epic | کلید |
|---|---|---|---|---|
| E0 پایه | KAN-4 | | E7 پیک و تحویل | KAN-11 |
| E1 هویت | KAN-5 | | E8 پرداخت | KAN-12 |
| E2 جغرافیا/محتوا/رسانه | KAN-6 | | E9 تخفیف/نظر/اعلان | KAN-13 |
| E3 مشتری | KAN-7 | | E10 مالی/پشتیبانی | KAN-14 |
| E4 کاتالوگ | KAN-8 | | E11 ادمین | KAN-15 |
| E5 ثبت‌نام و ناوگان | KAN-9 | | E12 انتشار | KAN-16 |
| E6 سفارش | KAN-10 | | | |

**تسک‌ها:** `B-n` ← `KAN-(16+n)`؛ یعنی B-01 = KAN-17، B-10 = KAN-26، B-30 = KAN-46، B-58 = KAN-74.
(KAN-1..KAN-3 آیتم‌های نمونه‌ی خود Jira هستند و ربطی به این طرح ندارند.)
> روش اجرا (مثل D-105): یک چت برای هر Epic؛ داخل آن تسک‌ها به ترتیب وابستگی، هر تسک در برانچ `feature/KAN-xxx-…` و worktree جدا با PR جدا؛ توقف پس از هر PR برای بازبینی مالک.

## Definition of Done (همه‌ی تسک‌های endpoint‌دار)
1. تست‌ها **قبل از کد** نوشته و ابتدا قرمز، سپس سبز (TDD).
2. تست واحد دامنه + تست handler + تست یکپارچه با Testcontainers.
3. تست قرارداد: پاسخ‌ها با فایل OpenAPI مربوط مطابق‌اند.
4. اسکریپت k6 در `perf/k6/<module>/<endpoint>.js` با آستانه‌ی p95.
5. مستند Scalar: summary، توضیح، schema، مثال، 401/403/404/409/422/429.
6. DTO جدا + نگاشت Mapperly؛ validator برای هر ورودی؛ policy دسترسی صریح؛ rate-limit.
7. لاگ ساختاریافته بدون داده‌ی حساس؛ هیچ راز در کد.
8. build بدون هشدار؛ CI سبز (شامل gitleaks و اسکن پکیج).
9. اگر رفتار یا قرارداد عوض شد: PR روی قرارداد در مخزن فرانت + به‌روزرسانی سند.

10. CQRS با mediator و endpoint لاغر: endpoint فقط DTO را می‌گیرد، یک command/query می‌فرستد و `Result` را به HTTP نگاشت می‌کند؛ منطق فقط در handler.

---

## E0 — پایه (Foundation)
| تسک | عنوان | وابسته به |
|---|---|---|
| B-01 | مخزن: `.gitignore`، `.dockerignore`، `.gitattributes`، `.editorconfig`، `Directory.Build.props`، Central Package Management، analyzers، قالب PR، hook پیش از push با gitleaks، `.env.example` | — |
| B-02 | اسکلت Solution: Bootstrapper، BuildingBlocks (SharedKernel: Entity/AggregateRoot/ValueObject/DomainEvent/Result/Error، Money، PhoneNumber)، قالب ماژول، پروژه‌های تست، تست‌های معماری مرز ماژول | B-01 |
| B-03 | Pipeline اپلیکیشن: Mediator، رفتارهای validation/logging/transaction، نگاشت Result ← ProblemDetails با بدنه‌ی `{code,message,details}`، صفحه‌بندی cursor، تست «هر request validator دارد» | B-02 |
| B-04 | زیرساخت داده: EF Core 10 + Npgsql + NetTopologySuite، DbContext هر ماژول با schema جدا، قراردادهای نام‌گذاری/UTC/ULID، Outbox/Inbox، جدول Idempotency-Key، EF migration bundle، roleهای مالک و اپ | B-02 |
| B-05 | Docker: Dockerfile چندمرحله‌ای غیر root، `docker-compose` (api, postgis, redis, storage=SeaweedFS, loki, grafana)، اعتبارسنجی تنظیمات در شروع (fail-closed)، health checks | B-02 |
| B-06 | مشاهده‌پذیری: Serilog + Loki + Grafana، CorrelationId، ماسک داده‌ی شخصی، داشبورد پایه | B-05 |
| B-07 | مستندات API: OpenAPI + Scalar، XML comments، مثال‌ها، Scalar پشت ادمین در production، `oasdiff` با قراردادهای فرانت | B-03 |
| B-08 | امنیت پایه: HTTPS/HSTS، هدرهای امنیتی، CORS allow-list، policyهای rate-limit، forwarded headers، antiforgery برای کوکی، تست‌های guard-rail | B-03 |
| B-09 | CI/CD: GitHub Actions (build، تست‌ها، معماری، قرارداد، gitleaks، اسکن پکیج، ایمیج)، deploy به staging، production با تأیید دستی، مستند self-hosted runner | B-04, B-05 |
| B-10 | چارچوب k6: helperهای مشترک، auth در k6، آستانه‌ها، smoke در PR، اجرای شبانه روی staging | B-09 |

## E1 — هویت و دسترسی (Identity)
| B-11 | OTP: درخواست/تأیید، hash + salt، ۲ دقیقه، ۵ تلاش، rate limit شماره/IP/دستگاه، `SmsProvider` (fake + اسکلت ارائه‌دهنده‌ی واقعی)، کد ۱۲۳۴ فقط dev/staging | E0 |
| B-12 | نشست مات: access + refresh چرخشی با تشخیص استفاده‌ی مجدد، keyed hash، کش Redis، ابطال، ۵ مخاطب، Bearer + کوکی `__Host-` + CSRF | B-11 |
| B-13 | endpointهای ورود: مشتری `/auth/*`، رستوران `/r/auth/*`، پیک `/c/auth/*`، logout؛ PR اصلاح `bearerFormat` در قراردادها | B-12 |
| B-14 | ادمین: ورود OTP + TOTP، مدل permission هر قابلیت، deny-by-default، لاگ حسابرسی (Audit) | B-12 |
| B-15 | سازوکار مشترک بن/تعلیق ← ابطال فوری همه‌ی نشست‌ها | B-12 |
| B-59 | نشست کوکی سایت برای مشتری و رستوران (تصمیم D-150 فرانت؛ دروازه‌ی انتشار سایت): وقتی درخواست از سایت است، ورود و تمدید `/auth/*` و `/r/auth/*` توکن را فقط در کوکی‌های `__Host-` با HttpOnly/Secure/SameSite می‌گذارند، نه در بدنه؛ `/auth/csrf` و `/r/auth/csrf` مثل پیک؛ همان `CookieCsrfFilter` روی همه‌ی درخواست‌های تغییردهنده؛ تشخیص کلاینت با هدر `X-Dokoon-Client` (مثل پیک) و اپ‌های اندروید بدون تغییر با Bearer. روش CSRF با فرانت یکی شود (پیشنهاد: روش فعلی بک‌اند، توکن از `/csrf` در `X-XSRF-TOKEN`؛ فرانت الان `dk_csrf`/`X-CSRF-Token` دارد) + PR قرارداد | B-13 |

## E2 — جغرافیا، محتوا و رسانه (Geo, Content, Media)
| B-16 | شهرها و محدوده‌ی سرویس (PostGIS)، `GET /cities`، `POST /geo/zone-check`، خطای `OUT_OF_ZONE` | E0 |
| B-17 | `GET /app/config`، `GET /content/{key}`، `GET /support/info`، فهرست‌های data-driven (`/r/doc-types`، `/c/doc-types`، `/r/reject-reasons`) | E0 |
| B-18 | Media: `POST /uploads`، ذخیره‌ی S3-سازگار (SeaweedFS)، نوع/اندازه ≤۵MB، بازپردازش و حذف EXIF، URL امضاشده | E0 |

## E3 — مشتری (Customers)
| B-19 | `/me` (GET/PATCH/DELETE)، `/me/settings`، `/me/devices`، `/me/invite`؛ حذف حساب = غیرفعال‌سازی فوری | B-13 |
| B-20 | آدرس‌ها CRUD با بررسی محدوده | B-16, B-19 |
| B-21 | علاقه‌مندی‌ها `/favorites/restaurants` | B-19, B-22 |

## E4 — کاتالوگ (Catalog)
| B-22 | Aggregate رستوران، ساعت کاری، باز/بسته، etaMin/Max، allowCash/allowExtras؛ `GET /restaurants`، `/restaurants/{id}`، `/restaurants/{id}/menu`، `/foods/{id}` | B-16 |
| B-23 | پنل رستوران: `/r/me`، `/r/open`، `/r/hours`، `/r/settings` | B-22, B-13 |
| B-24 | مدیریت منو: `/r/menu`، `/r/categories`، `/r/foods` (موجودی، گروه گزینه، isExtra) | B-23 |
| B-25 | تخفیف هر غذا (D-131): price + discount {price, label, endsAt} | B-24 |
| B-26 | عکس غذا: `/r/foods/{id}/photo` با وضعیت pending/approved/rejected | B-24, B-18 |
| B-27 | خانه و جستجو: `/home`، `/search`، `/search/suggestions` (full-text/trigram فارسی) | B-22 |

## E5 — ثبت‌نام همکاران و ناوگان (Onboarding)
| B-28 | ثبت‌نام رستوران: `/r/registration`، `/r/registration/status`، `/r/docs` | B-23, B-18 |
| B-29 | ثبت‌نام پیک مستقل: `/c/registration`، `/c/documents/{type}`، `/c/me`، انقضای مدرک | B-13, B-18 |
| B-30 | ناوگان: entity، حساب مدیر، افزودن/فعال‌سازی راننده با موبایل، سطح `/f`؛ **نوشتن قرارداد `/f` و افزودن حالت ناوگان به قرارداد پیک (PR فرانت)** | B-29 |
| B-31 | تغییر شبا با OTP تازه + صف بررسی ادمین (`/r/me/sheba-change`، `/c/sheba-change`) | B-28, B-29 |

## E6 — سفارش (Ordering)
| B-32 | `POST /checkout/quote`: قیمت، تخفیف، حداقل سفارش، باز بودن، موجودی، روش‌های پرداخت مجاز | B-24, B-20 |
| B-33 | Aggregate سفارش + ماشین وضعیت + snapshot + order_event؛ `POST /orders` با Idempotency-Key؛ سفارش نقدی ← PLACED؛ ۴۰۹ `PRICE_CHANGED` | B-32 |
| B-34 | مشتری: `GET /orders`، `/orders/{id}`، `cancel`، `report`، `rating`، `reorder` | B-33 |
| B-35 | رستوران: `/r/orders`، `accept` (زمان آماده‌سازی ← eta)، `extend`، `reject`، `ready`، `handover`؛ job مهلت پذیرش (مقدار: تصمیم لازم) | B-33 |
| B-36 | بلادرنگ: WebSocket رستوران (`/r/stream/ticket`)، SSE مشتری (`/orders/{id}/events`)، Redis backplane | B-35 |

## E7 — پیک و تحویل (Dispatch)
| B-37 | `PUT /c/status` (آنلاین/آفلاین، ۴۰۹ با سفارش فعال)، `POST /c/location` فقط آنلاین/سفارش فعال | B-29 |
| B-38 | پیشنهادها: تولید برای پیک‌های نزدیک (PostGIS)، `GET /c/offers`، WebSocket، پذیرش اتمیک (۴۰۹)، رد، انقضا | B-37, B-35, B-36 |
| B-39 | سفارش فعال: `/c/orders/active`، `stage`، `withdraw`، `issue`، `unreachable`، `deliver` با cashCollected و mismatch؛ نمایش تماس مشتری فقط در بازه‌ی مجاز | B-38 |
| B-40 | ✅ `GET /c/orders/history`؛ **تکمیل schema قرارداد پیک** برای تاریخچه/درآمد/تسویه (PR فرانت) | B-39 |

**جمع‌بندی E7 (پیک و تحویل):** ماژول `Dispatch` با schema مستقل و outbox/inbox؛ وضعیت و موقعیت پیک؛ پیشنهاد موجی (PostGIS) با پذیرش اتمیک و WebSocket پیک؛ سفارش فعال، مراحل تحویل، انصراف، گزارش مشکل و `deliver` با نقد؛ تاریخچه‌ی صفحه‌بندی‌شده‌ی پیک. پیش‌نویس تکمیل قرارداد پیک برای تاریخچه/درآمد/تسویه: `docs/contracts/dokoon-courier-additions.draft.yaml`.

## E8 — پرداخت (Payments)
| B-41 | `PaymentProvider` + پیاده‌سازی زیبال و زرین‌پال (پشت کلید تنظیمات)، PENDING_PAYMENT، redirect، `GET /payments/callback/{provider}` با verify، قفل و تطبیق مبلغ، job انقضا، `/orders/{id}/payment/retry` | B-33 |
| B-42 | بازپرداخت کامل و دستی (رد/لغو/انقضا/پرداخت یتیم)، ثبت تکمیل با مجوز `payments.manage` و حسابرسی، مصالحهٔ روزانه ساعت ۰۳:۳۰ تهران و هشدار اختلاف درگاه | B-41 |

## E9 — تخفیف، نظر، اعلان (Promotions, Reviews, Notifications)
| B-43 | کد تخفیف (تاریخ، سقف، هر کاربر، سفارش اول، رستوران خاص) در quote؛ `/promos`، `/campaigns`، `/campaigns/{id}` | B-32 |
| B-44 | نظرات: `GET/POST /foods/{id}/reviews`، وضعیت‌های بررسی، فیلتر خودکار (نرمال‌سازی فارسی، کلمه‌ی ممنوع، تلفن/لینک)، تأیید خودکار اختیاری | B-34 |
| B-45 | اعلان‌ها: ذخیره، `/notifications`، `/notifications/read`، `/r/notifications`، تولید از رویدادهای سفارش | B-33 |
| B-46 | کانال‌ها: `PushProvider` (FCM + جایگزین)، Web Push، پیامک رویدادهای حیاتی، `/r/push/subscribe` | B-45 |

## E10 — مالی و پشتیبانی (Finance, Support)
| B-47 | کمیسیون هر رستوران (پیش‌فرض ۱۲٪، D-95)، `/r/reports`، `/r/settlements`، `/r/settlements/{id}`، صورت‌حساب PDF/اکسل (D-123)؛ قاعده‌ی نقدی: placeholder | B-35, B-42 |
| B-48 | درآمد و تسویه‌ی پیک و ناوگان: `/c/earnings`، `/c/settlements`، نقد در دست | B-39, B-30 |
| B-49 | پشتیبانی: `/support/messages`، `/r/support/messages`، `/partner-requests`، `/c/consent` | B-13 |

## E11 — پنل ادمین (Admin API)
| B-50 | نوشتن قرارداد OpenAPI ادمین (`/admin/*`) برای تأیید و PR به فرانت | B-14 |
| B-51 | کاربران: جستجو، سفارش‌ها، بن/رفع بن، درخواست حذف | B-50, B-15 |
| B-52 | رستوران‌ها: تأیید ثبت‌نام و مدارک، صف عکس، تعلیق/حذف نرم، بستن اجباری، کمیسیون، بررسی شبا | B-50, B-28, B-26, B-31 |
| B-53 | پیک‌ها و ناوگان‌ها: ساخت ناوگان و مدیر، تأیید پیک مستقل و مدارک، تعلیق، هشدار انقضا | B-50, B-30 |
| B-54 | سفارش‌ها: جستجو، تایم‌لاین، گیرکرده‌ها، لغو + بازپرداخت، گزارش‌ها، تخصیص دستی پیک | B-50, B-39, B-42 |
| B-55 | کامنت‌ها: صف، تأیید/رد/حذف، مدیریت کلمات ممنوع، کلید تأیید خودکار | B-50, B-44 |
| B-56 | تخفیف/کمپین/بنر، شهر و محدوده، محتوا، فهرست‌های data-driven، app config | B-50, B-43, B-16, B-17 |
| B-57 | مالی، صندوق پشتیبانی، اعلان گروهی، داشبورد | B-50, B-47, B-48, B-49, B-46 |

## E12 — آماده‌سازی انتشار (Release)
| B-58 | تست قرارداد کامل هر سه اپ + ادمین، اجرای کامل k6 روی staging، بازبینی امنیتی و تست نفوذ (با graphify)، چک‌لیست انتشار production | همه |

---

## ترتیب و موازی‌کاری
| مرحله | Epic | شرط شروع |
|---|---|---|
| ۱ | E0 | — |
| ۲ | E1 | مرج E0 |
| ۳ | E2 و E3 (موازی) | مرج B-13 |
| ۴ | E4 و E5 (موازی) | مرج E2 |
| ۵ | E6 | مرج B-24 و B-20 |
| ۶ | E7 و E8 (موازی) | مرج B-33 (E7 پس از B-36) |
| ۷ | E9 و E10 (موازی) | مرج E6 |
| ۸ | E11 | مرج B-14 و ماژول‌های مربوط |
| ۹ | E12 | همه |

## تسک‌های مسدود به تصمیم مالک
B-11 (ارائه‌دهنده‌ی پیامک)، B-38 (الگوریتم تخصیص پیک)، B-41 (درگاه نهایی)، B-46 (پوش در ایران)، B-47/B-48 (قاعده‌ی تسویه‌ی نقدی و ناوگان)، B-44 (محدودیت ثبت نظر). تا تصمیم، پشت interface با پیاده‌سازی fake ساخته می‌شوند.

## تصمیم‌های مالک برای E5 (۲۰۲۶-۱۲-۱۱)
- **B-30:** راننده‌ی ناوگان (تاکسی یا تیم موتوری) هیچ مدرکی به ما نمی‌دهد؛ مسئولیت مدارک با مدیر ناوگان است. پیک مستقل: کارت ملی، گواهی‌نامه، کارت ماشین یا موتور، گواهی عدم سوء پیشینه.
- **B-29:** انقضای مدرک پیک فقط هشدار است و جلوی کار را نمی‌گیرد.
- **تأیید ثبت‌نام‌ها:** تا E11 فقط از seed توسعه (چند تأییدشده، چند تأییدنشده).
- **قرارداد `/f`:** فقط پیش‌نویس حداقلی در مخزن بک‌اند؛ بعداً نهایی می‌شود.
- **B-35:** مهلت پذیرش رستوران ۱۰ دقیقه.
- **B-33/B-43:** کد تخفیف نامعتبر سفارش را رد نمی‌کند؛ quote نشان می‌دهد تخفیف اعمال نشده و سفارش بدون تخفیف ثبت می‌شود.
- طرح‌ها: `docs/superpowers/plans/2026-12-11-e5-onboarding.md` و `2026-12-11-e6-ordering.md`.

## تصمیم‌های بعد از بازبینی E5/E6 (۲۰۲۶-۱۲-۱۲، به تفویض مالک)
- **B-30، خطاهای افزودن راننده:** کدهای `DRIVER_IN_OTHER_FLEET` و `PHONE_IS_INDEPENDENT_COURIER` می‌مانند. مدیر ناوگان را ادمین می‌سازد و شریک مورد اعتماد است و بدون این پیام‌ها نمی‌فهمد چرا راننده اضافه نمی‌شود. مدارک پیک مستقلِ ردشده که به ناوگان می‌پیوندد حذف نمی‌شود (سابقه برای ادمین در E11 لازم است)؛ پاک‌سازی یا بایگانی آن در B-53 بررسی می‌شود.
- **B-36، عمر تیکت WebSocket:** بازه‌ی مجاز ۱ تا ۱۲۰ ثانیه (پیش‌فرض بدون تغییر)؛ حداقل ۱ ثانیه چون تست انقضای تیکت از ۲ ثانیه استفاده می‌کند.
- **B-31، rate-limit تغییر شبا:** policy `Otp` (همان endpointهای درخواست کد)؛ محدودکننده‌ی اصلی بودجه‌ی تلاش OTP است.
- **B-29، `PartnerDocument.Submit`:** فعلاً exception می‌دهد (validator جلوی آن را می‌گیرد)؛ تبدیل به `Result` در کار بعدی همین ماژول.
- **B-29، CSRF پیک:** طبق سند طراحی، PWA پیک با کوکی + CSRF و اپ اندروید با Bearer کار می‌کند؛ `[NativeClientCsrf]` فقط روی `/v1/c/*` مجاز است (تست guard).

## تصمیم‌های مالک برای E7/E8 (۲۰۲۶-۱۲-۱۲)
1. **B-38 تخصیص پیک:** پیشنهاد هم‌زمان به چند پیک نزدیک؛ اولین پذیرنده برنده (پذیرش اتمیک). پیشنهاد وقتی ساخته می‌شود که رستوران `ready` بزند (نه هنگام پذیرش سفارش) و پیک ۳ دقیقه برای پذیرش وقت دارد.
2. **B-41 درگاه:** پلاگین؛ ادمین درگاه‌ها را اضافه/حذف/فعال می‌کند (هیچ درگاه hard-code نیست). کلید merchant فقط از env.
3. **B-46 اعلان:** پیامک + بلادرنگ درون‌اپ + سرویس‌های گوگل (FCM). ارائه‌دهنده‌ی پوش ایرانی نه. (E7 فقط بلادرنگ؛ FCM و پیامک در E9.)
4. **B-47/B-48 نقد:** نقدی که پیک می‌گیرد از موجودی درون‌اپ پیک کسر می‌شود؛ سهم رستوران به رستوران پرداخت می‌شود. (E7 رویداد `DeliveryCompleted` کامل را منتشر می‌کند؛ دفتر مالی در E10.)
- طرح‌ها: `docs/superpowers/plans/2026-12-12-e7-dispatch.md` و `2026-12-12-e8-payments.md`.
5. **تأیید مالک بر تصمیم‌های سازنده‌ی طرح‌های E7/E8 (۲۰۲۶-۱۲-۱۲):** درآمد پیک هر سفارش = هزینه‌ی ارسال؛ موج پیشنهاد ۵ پیک با شعاع ۳ تا ۸ کیلومتر؛ handover رستوران بدون پیک ممنوع (۴۰۹ `COURIER_NOT_ASSIGNED`)؛ تلفن پیک مستقیم به مشتری؛ سفارش گیرکرده فقط رویداد تا تخصیص دستی E11؛ مهلت پرداخت ۱۵ دقیقه و سقف ۵ تلاش با failover درگاه؛ مهلت پذیرش رستوران از لحظه‌ی پرداخت؛ بازپرداخت دستی از صف ادمین؛ بازپرداخت کامل در رد/لغو/انقضا؛ مصالحه فقط هشدار می‌دهد.
6. **روش تحویل (۲۰۲۶-۱۲-۱۲):** رستوران می‌تواند هر سفارش را هنگام `ready` با پیک خودش بفرستد (پیش‌فرض در تنظیمات رستوران)؛ در این حالت خود رستوران «تحویل شد» را می‌زند، هزینه‌ی ارسال مال رستوران است و نقد را رستوران می‌گیرد. مشتری در همه‌ی رستوران‌ها گزینه‌ی **دریافت حضوری** دارد: بدون هزینه‌ی ارسال و آدرس، پرداخت نقدی در محل یا آنلاین؛ `handover` رستوران یعنی مشتری گرفت. (طرح E7، Task 1b.)
