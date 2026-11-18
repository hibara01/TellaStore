# طِلّة — TellaStore

متجر إلكتروني لملابس النساء مبني بـ **ASP.NET Core 8 MVC** و**SQL Server**، مع دعم كامل للعربية واتجاه RTL، وواجهة متجر ولوحة تحكم إدارية.

## المزايا

- متجر: تصنيفات، منتجات، متغيرات (لون/مقاس)، بحث، فلترة، مفضلة، سلة، وكوبونات خصم.
- دفع: الدفع عند الاستلام (COD) فقط.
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

المشروع يستخدم Migrations متعددة لـ SQL Server، وآخرها `RemoveOnlinePayments`.

## الدفع

- الدفع عند الاستلام (COD) فقط: لا توجد مدفوعات إلكترونية أو بوابات دفع خارجية.

## هيكل المشروع

```text
Controllers/            المتحكمات العامة و API
Areas/Admin/            لوحة التحكم (Controllers + Views)
Models/                 الكيانات و ViewModels
Data/                   DbContext + Seeders
Migrations/             EF Core Migrations (SQL Server)
Services/               منطق الأعمال (Orders, Cart, Delivery, ...)
Views/ + wwwroot/       واجهات MVC + CSS/JS/الصور
Settings/               إعدادات التطبيق
```

## ملاحظات أمنية

- لا تضع الأسرار في `appsettings*.json` أو داخل Git؛ استخدم متغيرات البيئة.
- `appsettings.Development.json` مستثنى من Git.
- في الإنتاج استخدم كلمة مرور قوية للأدمن وفعّل `Identity:RequireConfirmedAccount`.
- استخدم HTTPS وProxy موثوق عند النشر، وفعّل `TELLA_BEHIND_PROXY` و`TELLA_KNOWN_PROXIES` عند وجود Reverse Proxy.
