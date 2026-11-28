## کلید Jira
KAN-

## چه چیزی و چرا

## Definition of Done
- [ ] TDD: تست اول نوشته شد، قرمز دیده شد، بعد سبز (red → green)
- [ ] تست واحد دامنه + handler + یکپارچه با Testcontainers (اگر endpoint دارد)
- [ ] تست قرارداد با OpenAPI مربوط
- [ ] اسکریپت k6 در `perf/k6/<module>/<endpoint>.js`
- [ ] مستند Scalar کامل (401/403/404/409/422/429)
- [ ] DTO جدا + Mapperly؛ validator؛ policy صریح؛ rate-limit
- [ ] لاگ ساختاریافته بدون داده‌ی حساس؛ هیچ راز در کد
- [ ] build بدون هشدار؛ CI سبز (gitleaks و اسکن پکیج)
- [ ] اگر قرارداد عوض شد: PR روی مخزن فرانت + به‌روزرسانی سند

## تغییرات نسبت به پلان
