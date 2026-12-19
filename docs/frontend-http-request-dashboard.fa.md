# راهنمای پیاده‌سازی داشبورد پایش درخواست‌های HTTP رایاب

## ۱. مسیرها و دسترسی

این صفحه در بخش مدیریت سامانه و با عنوان «پایش درخواست‌های API» قرار گیرد. تمام مسیرها `GET` و فقط برای کاربر احراز هویت‌شده با نقش مدیریتی تعیین‌شده در `ApiSettings:AdminRoleName` هستند. از Base URL فعلی رایاب (با `/Aban360` در صورت وجود در تنظیمات محیط) استفاده کنید.

پیشوند مشترک: `/v1/logging/http-requests`

| مسیر | کاربرد | وضعیت |
|---|---|---|
| `/summary` | شاخص‌های کلی بازه | موجود |
| `/top-users` | کاربران با بیشترین تعداد درخواست | جدید |
| `/slow-routes` | کندترین APIها بر اساس میانگین زمان پاسخ | جدید |
| `/slowest` | کندترین درخواست‌های منفرد به ترتیب زمان پاسخ | موجود |
| `/error-rates` | APIها با بیشترین درصد خطا | جدید |
| `/users` | کاربران بر اساس میانگین زمان پاسخ (گزارش قبلی) | موجود |
| `/routes` | APIها بر اساس بیشترین زمان پاسخ منفرد (گزارش قبلی) | موجود |

## ۲. فیلترها و نمونه فراخوانی

| پارامتر | مقدار |
|---|---|
| `FromDate`, `ToDate` | تاریخ شمسی الزامی با فرمت `yyyy/MM/dd` |
| `FromTime`, `ToTime` | ساعت ۲۴ ساعته `HH:mm`، پیش‌فرض `00:00` |
| `Page` | شماره صفحه از ۱، پیش‌فرض ۱ |
| `PageSize` | تعداد نتایج، ۱ تا ۲۰۰ (پیشنهاد انتخاب ۱۰، ۲۰، ۵۰؛ پیش‌فرض API برابر ۵۰) |
| `UserId` | اختیاری؛ شناسه دقیق کاربر |
| `RouteTemplate` | اختیاری؛ الگوی دقیق مسیر، مطابق مقدار دریافتی از API |

بازه حداکثر ۳۱ روز، ابتدا شامل و انتها غیرشامل است. پیش‌فرض داشبورد ۱۰ روز تقویمی اخیر شامل امروز (از نیمه‌شب ۹ روز قبل تا نیمه‌شب فردا) باشد. گزینه‌های ۲۴ ساعت، ۳، ۷ و ۱۰ روز اخیر نیز پیشنهاد می‌شوند. برای یک روز کامل، تاریخ انتها را روز بعد با ساعت `00:00` بفرستید. ارقام فارسی و عربی نیز پذیرفته می‌شوند. هنگام تغییر فیلتر یا تعداد نتایج، `Page=1` شود. `summary` همیشه یک ردیف تجمیعی برمی‌گرداند و به صفحه‌بندی وابسته نیست.

```http
GET /Aban360/v1/logging/http-requests/top-users?FromDate=1405%2F09%2F20&ToDate=1405%2F09%2F21&Page=1&PageSize=20
GET /Aban360/v1/logging/http-requests/slow-routes?FromDate=1405%2F09%2F20&ToDate=1405%2F09%2F21&Page=1&PageSize=10
GET /Aban360/v1/logging/http-requests/error-rates?FromDate=1405%2F09%2F20&ToDate=1405%2F09%2F21&Page=1&PageSize=10
GET /Aban360/v1/logging/http-requests/slowest?FromDate=1405%2F09%2F20&ToDate=1405%2F09%2F21&Page=1&PageSize=10
```

## ۳. قرارداد خروجی

پاسخ مانند سایر APIهای رایاب envelope دارد و `data` آرایه است. نمونه فرضی یک ردیف گزارش `error-rates` (نه داده واقعی):

```json
{
  "data": [
    {
      "totalGroups": 7,
      "requestMethod": "POST",
      "routeTemplate": "v1/sample/get",
      "userId": null,
      "displayName": null,
      "errorId": 1234,
      "errorUserId": null,
      "traceId": null,
      "timeStamp": null,
      "timeStampJalali": null,
      "statusCode": null,
      "requestCount": 102,
      "completedRequestCount": 100,
      "clientErrorCount": 12,
      "serverErrorCount": 3,
      "cancelledRequestCount": 2,
      "errorCount": 15,
      "errorRatePercent": 15,
      "serverErrorRatePercent": 3,
      "averageMilliseconds": 2450,
      "averageSeconds": 2.45,
      "maximumMilliseconds": 9000,
      "totalMilliseconds": 249900
    }
  ]
}
```

`errorRatePercent` از صفر تا صد است، نه صفر تا یک. فرمول: `(clientErrorCount + serverErrorCount) / completedRequestCount * 100`. خطای کلاینت ۴۰۰ تا ۴۹۸، خطای سرور ۵۰۰ تا ۵۹۹ و ۴۹۹ قطع درخواست است؛ ۴۹۹ نه در صورت و نه در مخرج نرخ خطا قرار دارد. اگر هیچ درخواست تکمیل‌شده‌ای نباشد نرخ صفر برمی‌گردد؛ در UI بهتر است «—» نشان دهید. `requestCount` تعداد کل رویدادهای ثبت‌شده، شامل ۴۹۹ است. نرخ خطای سرور جداگانه با `serverErrorRatePercent` قابل نمایش است.

## ۴. اجزای صفحه و نمایش

| بخش | API | طرح و داده |
|---|---|---|
| کارت‌های خلاصه | `summary` | تعداد درخواست، میانگین ثانیه، نرخ کل خطا، نرخ 5xx، تعداد لغو؛ مقادیر از `data[0]` |
| کاربران پرترافیک | `top-users` | نمودار میله‌ای افقی؛ محور دسته `displayName` یا `userId`، مقدار `requestCount`؛ ۱۰/۲۰/۵۰ کاربر اول |
| کندترین APIها | `slow-routes` | نمودار میله‌ای افقی؛ دسته `requestMethod + routeTemplate`، مقدار `averageSeconds`؛ در tooltip تعداد درخواست و `maximumMilliseconds / 1000` |
| کندترین درخواست‌ها | `slowest` | جدول مسیر، متد، نام کاربر، `timeStampJalali`، ثانیه (`averageSeconds`)، کد HTTP و TraceId |
| APIهای با بیشترین نرخ خطا | `error-rates` | نمودار میله‌ای افقی درصد (محور ۰–۱۰۰) و جدول تعداد کل، تعداد 4xx، 5xx، لغو و درصد؛ نرخ 5xx جدا در tooltip |

- تمام مرتب‌سازی‌ها در SQL قبل از صفحه‌بندی انجام می‌شوند؛ نتایج یک صفحه را دوباره برای تعیین Top N کل داده مرتب نکنید.
- `slow-routes` میانگین تمام درخواست‌های تکمیل‌شده هر متد و الگوی مسیر است (۴۹۹ حذف می‌شود). `slowest` سرعت هر درخواست را جداگانه نشان می‌دهد و ممکن است شامل ۴۹۹ باشد. برای میانگین مجموعه N درخواست منفرد نمایش‌داده‌شده، جمع `averageSeconds` آن N ردیف را بر تعداد واقعی ردیف‌ها تقسیم کنید؛ این عدد با میانگین کل API متفاوت است.
- `error-rates` تنها مسیرهای تطبیق‌یافته با حداقل یک خطا (غیر از ۴۹۹) را می‌آورد. یک API با ۱ خطا از ۱ درخواست، ۱۰۰٪ است؛ تعداد نمونه‌ها را همیشه کنار نرخ نمایش دهید. نرخ مساوی به ترتیب تعداد درخواست تکمیل‌شده بیشتر اولویت دارد.
- `top-users` کاربران بدون شناسه را حذف می‌کند. نام از جدول کاربران فعلی می‌آید؛ نام خالی به شناسه کاربر برگردد. برای گزارش‌های مسیر، `displayName` نام کاربر خطای نماینده است، نه صاحب API؛ در نمودار مسیر از آن استفاده نکنید.
- `errorId` در صورت وجود برای دکمه مشاهده جزئیات به `GET /v1/logging/errors/{id}` ارسال شود. در گروه‌ها فقط یک نمونه خطای غیر ۴۹۹ است، نه همه خطاها. شناسه از جدول قدیمی Logs است و ممکن است به علت تأخیر ثبت یا عدم وجود لاگ متناظر null باشد. `traceId` و تاریخ فقط در ردیف‌های منفرد معنا دارند.
- همه نمودارها RTL با متن مسیر و TraceId به صورت LTR باشند. اعداد را در UI حداکثر تا دو رقم اعشار نمایش دهید، ولی داده خام را گرد نکنید.

## ۵. مدیریت درخواست‌ها

نمونه تابع TypeScript مستقل از کتابخانه نمودار:

```ts
type Report = 'summary' | 'top-users' | 'slow-routes' | 'slowest' | 'error-rates';
type DateFilter = { fromDate: string; toDate: string; fromTime?: string; toTime?: string };

async function loadReport(baseUrl: string, token: string, report: Report,
  filter: DateFilter, pageSize = 10, page = 1, signal?: AbortSignal) {
  const query = new URLSearchParams({
    FromDate: filter.fromDate, ToDate: filter.toDate,
    FromTime: filter.fromTime ?? '00:00', ToTime: filter.toTime ?? '00:00',
    Page: String(page), PageSize: String(pageSize)
  });
  const res = await fetch(`${baseUrl.replace(/\/$/, '')}/v1/logging/http-requests/${report}?${query}`, {
    headers: { Authorization: `Bearer ${token}` }, signal
  });
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  const body = await res.json();
  return body.data;
}
```

با دکمه اعمال بازه، درخواست‌های قبلی لغو شوند. برای کاهش فشار SQL، بازخوانی خودکار پرسرعت یا فراخوانی با هر تغییر فیلد انجام نشود؛ ابتدا خلاصه و سپس گزارش‌ها را در صورت نیاز یا با بارگذاری تدریجی بگیرید. برای هر بخش loading، وضعیت خالی و خطای مستقل داشته باشید. ۴۰۱: ورود مجدد؛ ۴۰۳: عدم مجوز؛ ۴۰۰: بازه یا فیلتر نامعتبر؛ ۵xx: نمایش پیام خطا و تلاش مجدد دستی. از `data[0]?.totalGroups` برای صفحه‌بندی استفاده کنید؛ صفحه خالی لزوماً به معنی صفر بودن کل داده نیست.

## ۶. ملاحظات استقرار و آزمون پذیرش

- تمام گزارش‌های آماری از `[Aban360].dbo.HttpRequestMetrics` خوانده می‌شوند. APIهای قدیمی ۴xx و ۵xx مستقیم از جدول `Logs` خوانده می‌شوند. سطح Serilog به حالت قبل یعنی Error برگشته است. از تاریخ استقرار به بعد آمار مستقل جمع می‌شود؛ داده موفق تاریخی ناقص بازسازی نمی‌شود.
- پیش از انتشار اسکریپت‌های `1405_09_27_HttpRequestMetrics.sql` و سپس `1405_09_28_HttpRequestMetricsIndexes.sql` از پوشه `Aban360.SystemPool/Persistence/Scripts` در دیتابیس Aban360 اجرا شوند. ثبت آمار با صف محدود و Bulk Copy گروهی انجام می‌شود، به همین علت ممکن است تأخیر کوتاه وجود داشته باشد. در قطعی SQL یا توقف ناگهانی ممکن است بخشی از آمار از دست برود؛ این داده حسابرسی قطعی نیست.
- زمان اندازه‌گیری‌شده زمان پردازش سمت سرور در middleware است؛ نه زمان شبکه یا مرورگر. تاریخ‌ها با مبنای زمانی فعلی Log تفسیر می‌شوند. Health probe، فایل استاتیک و درخواست‌هایی که قبل از middleware متوقف شوند در این آمار نیستند.
- صحت پذیرش: Top 10/20 بر اساس تعداد نزولی، کندترین API بر اساس میانگین نزولی، نرخ خطا نزولی، داده خالی، ۴۹۹، نام کاربر ناموجود، تاریخ نامعتبر، عدم مجوز و تغییر فیلتر/صفحه آزمایش شوند.
- بازه اولیه ۱۰ روز باشد. درباره نگهداری و حجم جدول آمار و کارایی SQL پس از استقرار پایش انجام شود؛ حذف خودکار اطلاعات پیاده‌سازی نشده است.
