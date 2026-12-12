# طِلّة — TellaStore

متجر إلكتروني لملابس النساء مبني بـ **ASP.NET Core 8 MVC** و**SQL Server**، مع دعم كامل للعربية واتجاه RTL، وواجهة متجر ولوحة تحكم إدارية.

## المزايا

- متجر: تصنيفات، منتجات، متغيرات (لون/مقاس)، بحث، فلترة، مفضلة، سلة، وكوبونات خصم.
- دفع: الدفع عند الاستلام (COD) + الدفع بالبطاقة أونلاين عبر Paymob.
- الحسابات: تسجيل ودخول، تأكيد بريد اختياري، عناوين، تتبع الطلبات.
- التوصيل: تعيين مندوب، كود تسليم، تسجيل فشل التسليم، ولوحة خاصة بالمندوب.
- الإدارة: منتجات، تصنيفات، طلبات، عملاء، خصومات، عروض، مظهر المتجر، وتقارير لوحة التحكم.
- الصور: تُرفع وتُخزَّن محليًا داخل `wwwroot/uploads`.

## المتطلبات

- .NET SDK 8.0+
- SQL Server (LocalDB أو SQL Server Express/Full)
- اختياري: Redis (وإلا يتم استخدام Cache في الذاكرة)
- اختياري: SMTP لإرسال رسائل تأكيد البريد

## التشغيل السريع

```bash
# 1) استعادة الحزم
dotnet restore TellaStore.sln

# 2) إنشاء قاعدة البيانات وتطبيق الـ migrations
dotnet ef database update --project TellaStore.csproj

# 3) تشغيل الموقع
dotnet run --project TellaStore.csproj
```

- عنوان الموقع في بيئة التطوير: `https://localhost:5260`
- فحص الصحة: `GET /health`

### تعبئة بيانات تجريبية

```bash
# حذف بيانات الديمو وإعادة إنشائها (Development فقط)
dotnet run --project TellaStore.csproj -- --reset-demo-data

# إعادة إنشاء البيانات ثم الخروج بدون تشغيل السيرفر
dotnet run --project TellaStore.csproj -- --reset-demo-data --seed-only
```

حسابات الديمو الافتراضية (Development):

| الدور | البريد | كلمة المرور |
|---|---|---|
| Admin | `admin@tella.com` | `Admin@12345` |
| Customer | `customer1@tella.com` … `customer10@tella.com` | `Customer@12345` |
| Delivery | `delivery1@tella.com` … `delivery3@tella.com` | `Delivery@12345` |

> في بيئة الإنتاج لا تُنشأ حسابات ديمو. يتم إنشاء الأدمن فقط من `TELLA_ADMIN_EMAIL` و`TELLA_ADMIN_PASSWORD`.

## الإعدادات

الإعدادات الأساسية في `appsettings.json`، ويمكن تجاوزها بمتغيرات بيئة (انظر `.env.example`).

| المفتاح | الوصف |
|---|---|
| `ConnectionStrings__DefaultConnection` | اتصال SQL Server. القيمة الافتراضية تستخدم LocalDB |
| `Identity__RequireConfirmedAccount` | `false` في Development لتعطيل إلزام تأكيد البريد |
| `EmailSettings__*` | إعدادات SMTP (اتركها فارغة لتعطيل الإرسال) |
| `Redis__ConnectionString` | اختياري؛ فارغ = Cache في الذاكرة |
| `Paymob__Enabled` | تفعيل/تعطيل الدفع بالبطاقة. في Production يتوقف التطبيق إذا كانت المفاتيح ناقصة |
| `Paymob__SecretKey` / `Paymob__PublicKey` / `Paymob__HmacSecret` | مفاتيح Paymob — تُضبط خارج Git فقط |
| `Paymob__IntegrationId` | رقم Integration الخاص بالبطاقة من لوحة Paymob |
| `Paymob__Currency` | عملة الدفع (افتراضي `EGP`) |
| `Paymob__AbandonedOrderTimeoutMinutes` | مهلة إلغاء طلبات الكارت غير المدفوعة |
| `TELLA_MIGRATE_ON_STARTUP` | تطبيق الـ migrations تلقائيًا عند بدء التشغيل |
| `TELLA_ADMIN_EMAIL` / `TELLA_ADMIN_PASSWORD` | بيانات الأدمن في الإنتاج |

مثال اتصال SQL Server:

```text
Server=(localdb)\MSSQLLocalDB;Database=TellaStoreDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True
```

## الصور والتخزين المحلي

- يتم حفظ الصور المرفوعة في `wwwroot/uploads/{folder}/{yyyy}/{MM}/`.
- يتم التحقق من نوع الملف عبر magic bytes، والحد الأقصى 5MB.
- الصور القديمة أو الروابط الخارجية تُترك كما هي، ولا تُحذف إلا الملفات المحلية داخل `uploads`.
- صور الديمو الافتراضية قد تكون روابط خارجية، بينما صور المنتجات المرفوعة من لوحة التحكم محلية بالكامل.

## قاعدة البيانات والـ Migrations

```bash
# تطبيق أحدث Migration
dotnet ef database update --project TellaStore.csproj

# إضافة Migration جديدة بعد تعديل الموديلات
dotnet ef migrations add <Name> --project TellaStore.csproj
```

المشروع يستخدم Migrations متعددة لـ SQL Server، وآخرها `AddPaymentTracking`.

## الدفع

- **COD:** كما هو — يُنشأ الطلب `Pending` وينتظر تأكيد الأدمن، والدفع عند التسليم.
- **Card (Paymob):** يُنشأ الطلب `Pending` أولًا، ثم يُنشئ السيرفر Paymob Intention ويحوّل العميل إلى Unified Checkout.
  - تأكيد الدفع لا يتم إلا من `POST /paymob/callback` بعد التحقق من HMAC والمبلغ والعملة.
  - المعالجة idempotent عبر `WebhookEvents.EventKey` الفريد، والطلب لا يتأكد مرتين.
  - صفحة العودة `/paymob/return` للقراءة فقط من قاعدة البيانات ولا تؤكد الدفع.
  - طلبات الكارت غير المدفوعة تُلغى تلقائيًا بعد `AbandonedOrderTimeoutMinutes` مع إعادة المخزون والكوبون.
  - إذا وصلت دفعة لطلب أُلغي، يبقى الطلب `Cancelled` ويُسجَّل الدفع ويُنبَّه الأدمن لاسترداد المبلغ.

### إعداد Paymob محليًا (User Secrets)

```bash
dotnet user-secrets set "Paymob:SecretKey" "<secret-key>" --project TellaStore.csproj
dotnet user-secrets set "Paymob:PublicKey" "<public-key>" --project TellaStore.csproj
dotnet user-secrets set "Paymob:HmacSecret" "<hmac-secret>" --project TellaStore.csproj
dotnet user-secrets set "Paymob:IntegrationId" "<integration-id>" --project TellaStore.csproj
```

في النشر استخدم متغيرات البيئة (`Paymob__SecretKey` …). لا تضع أي مفتاح حقيقي في Git.
عنوان الـ callback المسجَّل في Paymob يجب أن يكون: `https://<your-domain>/paymob/callback`.

### الاختبارات

```bash
dotnet test tests/TellaStore.Tests/TellaStore.Tests.csproj
```

## هيكل المشروع

```text
Controllers/            المتحكمات العامة و API
Areas/Admin/            لوحة التحكم (Controllers + Views)
Models/                 الكيانات و ViewModels
Data/                   DbContext + Seeders
Migrations/             EF Core Migrations (SQL Server)
Services/               منطق الأعمال (Orders, Cart, Delivery, Payments, ...)
Views/ + wwwroot/       واجهات MVC + CSS/JS/الصور
tests/TellaStore.Tests/ اختبارات xUnit (HMAC، معالجة callback، الإلغاء التلقائي)
Settings/               إعدادات التطبيق
```

## ملاحظات أمنية

- لا تضع الأسرار في `appsettings*.json` أو داخل Git؛ استخدم متغيرات البيئة.
- `appsettings.Development.json` مستثنى من Git.
- في الإنتاج استخدم كلمة مرور قوية للأدمن وفعّل `Identity:RequireConfirmedAccount`.
- استخدم HTTPS وProxy موثوق عند النشر، وفعّل `TELLA_BEHIND_PROXY` و`TELLA_KNOWN_PROXIES` عند وجود Reverse Proxy.
