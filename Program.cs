using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using System.Threading.RateLimiting;
using TellaStore.Data;
using TellaStore.Data.Seed;
using TellaStore.Models.Entities;
using TellaStore.Services;
using TellaStore.Services.Background;
using TellaStore.Services.Interfaces;
using TellaStore.Settings;
using Microsoft.AspNetCore.Identity.UI.Services;

var builder = WebApplication.CreateBuilder(args);

// IEmailSender
builder.Services.AddTransient<IEmailSender, EmailSender>();

// MVC + Razor Pages
// Runtime Compilation في Development فقط: يخلي أي تعديل في .cshtml يظهر فورًا
// من غير ما تحتاج توقف السيرفر وتعمل build/run تاني (بيبطّئ الأداء شوية،
// فمينفعش يتفعّل في Production عشان كده مقفول بشرط IsDevelopment).
var mvcBuilder = builder.Services.AddControllersWithViews();
if (builder.Environment.IsDevelopment())
{
    mvcBuilder.AddRazorRuntimeCompilation();
}
builder.Services.AddRazorPages();

// WebOptimizer bundling and minification
builder.Services.AddWebOptimizer(options =>
{
    // Storefront CSS bundle
    options.AddCssBundle("/css/storefront-bundle.css", 
        "css/storefront/00-tokens.css",
        "css/storefront/01-base.css",
        "css/storefront/02-components.css",
        "css/storefront/03-layout.css",
        "css/storefront/04-pages.css",
        "css/storefront/05-vendor.css",
        "css/storefront/06-theme-picker.css",
        "css/panto-style.css",
        "css/forms.css"
    );
    
    // Admin CSS bundle
    options.AddCssBundle("/css/admin-bundle.css",
        "css/storefront/00-tokens.css",
        "css/base.css",
        "css/admin.css",
        "css/admin-forms.css",
        "css/admin-dashboard.css",
        "css/forms.css"
    );
    
    // Storefront JS bundle
    options.AddJavaScriptBundle("/js/storefront-bundle.js",
        "js/modules/icon-sprite.js",
        "js/modules/csrf.js",
        "js/modules/ui.js",
        "js/modules/dark-mode.js",
        "js/modules/search.js",
        "js/modules/cart.js",
        "js/modules/wishlist.js",
        "js/modules/notifications.js",
        "js/modules/blur-up.js",
        "js/modules/image-fallback.js",
        "js/modules/validation.js",
        "js/modules/skeleton.js",
        "js/modules/sentry.js",
        "js/modules/product-card.js",
        "js/modules/quick-view.js",
        "js/site.js"
    );
});

// Database
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions => sqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

// Identity
var requireConfirmedAccount = builder.Configuration.GetValue("Identity:RequireConfirmedAccount", true);
builder.Services.AddDefaultIdentity<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = requireConfirmedAccount;
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.AllowedForNewUsers = true;
})
.AddRoles<IdentityRole>()
.AddEntityFrameworkStores<ApplicationDbContext>();

// FIX #20 — تقليل وقت صلاحية Email Confirmation Token لـ 24 ساعة
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
{
    options.TokenLifespan = TimeSpan.FromHours(24);
});

// Configure Identity login/logout paths
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.LogoutPath = "/account/logout";
    options.AccessDeniedPath = "/account/access-denied";
    // F-016: Identity cookie security flags
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.HttpOnly = true;
});

// Session (for shopping cart storage)
builder.Services.AddMemoryCache();

// P3 (S1) — Distributed Cache: Redis في الإنتاج، In-Memory في التطوير/عند غياب Redis.
// السلة (Session) وكل IDistributedCache بيعتمدوا على ده، فأي Instance يقرأ نفس البيانات.
// Fallback: لو TELLA_REDIS.ConnectionString فارغة → DistributedMemoryCache (محلي، يعمل في dev).
var redisConnection = builder.Configuration["Redis:ConnectionString"]
    ?? builder.Configuration["TELLA_REDIS_CONNECTIONSTRING"];
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnection;
        options.InstanceName = builder.Configuration["Redis:InstanceName"] ?? "TellaStore";
    });
}
else
{
    builder.Services.AddDistributedMemoryCache();
}

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(60);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Name = ".TellaStore.Session";
    // F-015: SameSite=Lax for session cookie
    options.Cookie.SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax;
});

// Settings from appsettings.json
builder.Services.Configure<AppSettings>(
    builder.Configuration.GetSection("AppSettings"));
builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection("EmailSettings"));
// P4 — Shipping & Tax settings
builder.Services.Configure<ShippingSettings>(
    builder.Configuration.GetSection("ShippingSettings"));
builder.Services.Configure<TaxSettings>(
    builder.Configuration.GetSection("TaxSettings"));
// Paymob — الدفع بالبطاقة
builder.Services.Configure<PaymobSettings>(
    builder.Configuration.GetSection(PaymobSettings.SectionName));

// HttpContextAccessor — REQUIRED by CartService to access Session
builder.Services.AddHttpContextAccessor();

// Custom Application Services
builder.Services.AddSingleton<IDashboardCacheService, DashboardCacheService>();
builder.Services.AddSingleton<IImageUrlHelper, ImageUrlHelper>();
builder.Services.AddScoped<IProductRatingCacheService, ProductRatingCacheService>();
builder.Services.AddScoped<IProductService, ProductService>();
    // F-059: Product sub-services (variant queries + image operations)
    builder.Services.AddScoped<IProductVariantService, ProductVariantService>();
    builder.Services.AddScoped<IProductImageService, ProductImageService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IDiscountService, DiscountService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IDeliveryService, DeliveryService>();
builder.Services.AddScoped<IDispatchLockService, DispatchLockService>();
builder.Services.AddScoped<IFileService, FileService>();
builder.Services.AddScoped<IWishlistService, WishlistService>();
builder.Services.AddScoped<IAppearanceService, AppearanceService>();
// P4 — Shipping & Tax engines
builder.Services.AddScoped<IShippingConfigurationService, ShippingConfigurationService>();
builder.Services.AddScoped<IShippingService, ShippingService>();
builder.Services.AddScoped<ITaxService, TaxService>();
    // F-062: ReviewService
    builder.Services.AddScoped<IReviewService, ReviewService>();
    // F-060: AddressService
    builder.Services.AddScoped<IAddressService, AddressService>();
    // F-066: DashboardService
    builder.Services.AddScoped<IDashboardService, DashboardService>();
    // F-058: OrderService sub-services (facade pattern)
    builder.Services.AddScoped<IOrderCreationService, OrderCreationService>();
    builder.Services.AddScoped<IOrderCancellationService, OrderCancellationService>();
    builder.Services.AddScoped<IOrderQueryService, OrderQueryService>();
    builder.Services.AddScoped<IOrderDispatchService, OrderDispatchService>();

// Paymob — typed HttpClient + payment processing + cleanup job
builder.Services.AddHttpClient<IPaymobService, PaymobService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddHostedService<AbandonedCardOrderCleanupService>();

// P3 (S3) — Rate Limiting distributed-friendly: قسّم حسب الـ Client IP الحقيقي
// (يصير صحيحًا بعد UseForwardedHeaders). كل IP له نافذته الخاصة، فلا تتداخل المحاولات
// بين العملاء، ويُطبّق الحد بدقة أكبر خلف Load Balancer. الحالة تُخزّن per-instance؛
// للمزامنة التامة بين العقد يُنصح بـ Redis-backed limiter (مرحلة لاحقة).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;

    // P1 FIX: كانت سياسة "login" نافذة واحدة مشتركة بين كل العملاء — محاولات دخول
    // أي مستخدم كانت تستهلك حصة الجميع. الآن مُقسّمة لكل IP (5 محاولات/دقيقة/عميل).
    // ملاحظة: الاسم "login" ثابت لأن AccountController يستخدم [EnableRateLimiting("login")].
    options.AddPolicy("login", httpContext =>
    {
        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"login:{clientIp}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });

    // F-057 FIX: سياسة خاصة بـ /api/clienterror بدل مشاركة نافذة "login" — بلاغات
    // أخطاء المتصفح كانت تستهلك حصة تسجيل الدخول لكل من يستخدم نفس الـIP.
    options.AddPolicy("client-error", httpContext =>
    {
        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"client-error:{clientIp}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });

    // قسّم كل الحدود حسب IP الحقيقي للعميل (يعمل مع ForwardedHeaders في الإنتاج).
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        // الـ client-error له سياسة مخصّصة already — استثنِه من الحد العام
        // حتى لا يستهلك حصة الـIP من بقية الطلبات.
        if (httpContext.Request.Path.StartsWithSegments("/api/clienterror"))
            return RateLimitPartition.GetNoLimiter("client-error-exempt");

        // Paymob callback يجب ألا يُحجب بالـ rate limit — الحماية الحقيقية بالـ HMAC.
        if (httpContext.Request.Path.StartsWithSegments("/paymob/callback"))
            return RateLimitPartition.GetNoLimiter("paymob-callback-exempt");

        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: clientIp,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 100,          // حد عام سخي للـ endpoints غير المقيّدة
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });
});

// Antiforgery for AJAX CSRF protection
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-TOKEN";
});

// P2 — Output Caching للصفحات الثقيلة (Home / Product listing).
// Vary by query string فقط: كل مجموعة فلاتر لها نسخة مخزّنة مشتركة بين المستخدمين.
// المدة قصيرة (دقيقتان) لتوازن السرعة مع تحديث المخزون/الأسعار.
// ملاحظة: تم إزالة VaryByHeader("Cookie") لأنه كان يمنع مشاركة الكاش بين المستخدمين
// بسبب CSRF token الذي يتغير في كل ريكوست. Wishlist/Stock state يتم تحديثها عبر AJAX منفصل.
builder.Services.AddOutputCache(options =>
{
      options.AddPolicy("catalog", policy => policy
          // لا تخزين لمستخدم مسجّل دخول (الـ Layout فيه اسمه وفورم الخروج) — انظر الـ policy
          .AddPolicy<TellaStore.Helpers.AnonymousOnlyOutputCachePolicy>()
          .Expire(TimeSpan.FromMinutes(5)) // F-087: Increased from 2 to 5 minutes
          // Tag لإبطال الكاش فوراً من لوحة الإدارة (AdminAppearanceController بعد الحفظ/إعادة الضبط)
          .Tag("catalog")
          .SetVaryByQuery("categoryid", "categoryslug", "searchterm", "color", "size",
              "season", "minprice", "maxprice", "isfeatured", "sortby", "page",
              "minrating", "instockonly"));
});

// SEC4 — ForwardedHeaders: ضروري خلف Reverse Proxy (Nginx/Load Balancer/CDN)
// ليصبح الـ Scheme (https) والـ Client IP صحيحين، مما يضمن عمل HTTPS redirect
// و Rate Limiting حسب IP الحقيقي للعميل وليس IP الـ Proxy.
// نقبل فقط X-Forwarded-For/X-Forwarded-Proto من الشبكات المعروفة (loopback افتراضيًا).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // لا نثق بأي Proxy افتراضيًا — الأمان أولًا (منع تزوير X-Forwarded-For).
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();

    // F-020: Restrict ForwardedHeaders to known proxy IPs from configuration
    var knownProxies = builder.Configuration["TELLA_KNOWN_PROXIES"];
    var addedProxies = 0;
    if (!string.IsNullOrWhiteSpace(knownProxies))
    {
        foreach (var ip in knownProxies.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (System.Net.IPAddress.TryParse(ip.Trim(), out var proxyIp))
            {
                options.KnownProxies.Add(proxyIp);
                addedProxies++;
            }
        }
    }

    // P1 FIX: Fail-Fast — لو المشغّل أعلن صراحة أنه خلف Proxy (TELLA_BEHIND_PROXY=true)
    // لكن لم تمرّر أي IP صالح، الطلبات كلها سترى IP الـProxy وتتشارك Rate Limit واحد
    // وHTTPS redirect قد يدخل في حلقة. الأفضل الفشل فورًا برسالة واضحة.
    var behindProxy = string.Equals(
        builder.Configuration["TELLA_BEHIND_PROXY"], "true", StringComparison.OrdinalIgnoreCase);
    if (behindProxy && addedProxies == 0)
    {
        throw new InvalidOperationException(
            "TELLA_BEHIND_PROXY=true but no valid proxy IPs were provided. " +
            "Set TELLA_KNOWN_PROXIES to a comma-separated list of proxy IPs (e.g. \"10.0.0.5,127.0.0.1\").");
    }
});

// P1 — DataProtection: مفتاح تشفير ثابت عبر عمليات النشر لتفادي إبطال
// الـCookies وروابط تأكيد البريد عند كل Restart/Deploy.
// يُفعَّل عند توفر TELLA_KEYS_PATH (مثلاً Volume دائم /keys في Docker).
var dataProtectionKeysPath = Environment.GetEnvironmentVariable("TELLA_KEYS_PATH");
if (!string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath))
        .SetApplicationName("TellaStore");
}

// Sentry error tracking (opt-in via SENTRY_DSN env var)
// F-021: Sentry activation via SENTRY_DSN env var
// Requires Sentry.AspNetCore NuGet package — uncomment the package reference in .csproj to enable.
var sentryDsn = Environment.GetEnvironmentVariable("SENTRY_DSN");
if (!string.IsNullOrWhiteSpace(sentryDsn))
{
    // TODO: Uncomment after adding Sentry.AspNetCore to TellaStore.csproj:
    // builder.WebHost.UseSentry(options =>
    // {
    //     options.Dsn = sentryDsn;
    //     options.TracesSampleRate = 0.2;
    //     options.Environment = builder.Environment.EnvironmentName;
    // });
    Console.WriteLine("SENTRY_DSN is set. Install Sentry.AspNetCore package and uncomment the activation code to enable error tracking.");
}

var app = builder.Build();

// FIX #16 — Startup Validation للـ Settings المهمة
// بيـ Fail Fast لو حاجة مش مضبوطة بدل ما يـ Crash في وسط الـ Request
ValidateRequiredSettings(app.Configuration, app.Logger, app.Environment);

// Middleware Pipeline — ORDER MATTERS

// SEC4 — ForwardedHeaders يجب أن يكون أول middleware ليصحّح Scheme/IP قبل أي قرار
// يعتمد عليهما (HTTPS redirect, HSTS, Rate Limiting, Antiforgery).
// في Development لا حاجة له (لا يوجد Proxy) فنتجاوزه لتجنب تشويش الطلبات المحلية.
if (!app.Environment.IsDevelopment())
{
    app.UseForwardedHeaders();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseWebOptimizer();
app.UseStaticFiles();

// SEC3 — Security Headers Middleware (CSP, X-Frame-Options, X-Content-Type-Options,
// Referrer-Policy, Permissions-Policy). إضافي بالكامل ولا يحذف أي سلوك قائم.
// ملاحظة: الـ CSP مُيسّر (permissive enough) لعدم كسر Bootstrap CDN / inline scripts
// الموجودة. يُشدّد تدريجيًا في مراحل لاحقة.
// الدفع بالبطاقة: فورم الـ checkout بيرد بـ 302 على Paymob Unified Checkout
// (accept.paymob.com ثم eg.checkout.paymob.com)، والمتصفح بيطبّق form-action
// على كل خطوة redirect كمان — لازم نسمح بأصول Paymob وإلا الدفع بالبطاقة بيتقطع
// (الطلب بيتعمل والـ intention بيتعمل، لكن التحويل للبوابة لا).
var paymobBaseUrl = app.Configuration["Paymob:BaseUrl"] ?? "https://accept.paymob.com";
var paymobOrigin = Uri.TryCreate(paymobBaseUrl, UriKind.Absolute, out var paymobUri)
    ? paymobUri.GetLeftPart(UriPartial.Authority)
    : "https://accept.paymob.com";
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;

    // المعاينة الحية: صفحة المظهر في الأدمن بس هي اللي بتعرض المتجر في <iframe> (same-origin).
    // باقي الموقع يفضل frame-src 'none'. الـ X-Frame-Options=SAMEORIGIN و frame-ancestors 'self' موجودين تحت أصلًا.
    var frameSrc = context.Request.Path.StartsWithSegments("/Admin/AdminAppearance", StringComparison.OrdinalIgnoreCase)
        ? "'self'"
        : "'none'";

    // منع التضمين في <iframe> (Clickjacking)
    if (!headers.ContainsKey("X-Frame-Options"))
        headers["X-Frame-Options"] = "SAMEORIGIN";

    // منع MIME sniffing
    if (!headers.ContainsKey("X-Content-Type-Options"))
        headers["X-Content-Type-Options"] = "nosniff";

    // التحكم في ما يُرسَل في Referer
    if (!headers.ContainsKey("Referrer-Policy"))
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

    // تقييد صلاحيات المتصفح (Camera, Microphone, Geolocation)
    if (!headers.ContainsKey("Permissions-Policy"))
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

    // Content Security Policy — القرار النهائي (FIX P0):
    // 'unsafe-inline' يبقى مطلوبًا حاليًا لأن الـ Views تحتوي معالجات onclick وكتل <script> مضمّنة
    // بأعداد كبيرة (إزالتها تتطلب ترحيلًا تدريجيًا لـ addEventListener + nonce لاحقًا).
    // تم التشديد قدر الإمكان: توضيح worker/manifest/media/blob بدل الاقتصار على fallback.
    if (!headers.ContainsKey("Content-Security-Policy"))
        headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://fonts.googleapis.com; " +
        "style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://fonts.googleapis.com; " +
        "img-src 'self' data: blob: https:; " +
        "font-src 'self' data: https://fonts.gstatic.com https://cdn.jsdelivr.net; " +
        "connect-src 'self' https://cdn.jsdelivr.net; " +
        "media-src 'self' blob:; " +
        "worker-src 'self'; " +
        "manifest-src 'self'; " +
        "frame-src " + frameSrc + "; " +
        "frame-ancestors 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self' " + paymobOrigin + " https://*.paymob.com; " +
        "upgrade-insecure-requests";

    await next();
});

app.UseRouting();
app.UseRateLimiter();
app.UseSession();           // Must be BEFORE UseAuthentication
app.UseAuthentication();
app.UseAuthorization();
// P2 — Output Caching: لازم يكون بعد UseAuthentication/UseAuthorization.
// قبل كده كان قبلهم، فكان User.Identity.IsAuthenticated دايمًا false وقت قرار الكاش،
// وصفحة مستخدم مسجّل (باسمه وفورم الخروج بتاعه) كانت بتتخزن وتتقدّم لأي زائر.
app.UseOutputCache();

// Route Configuration
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=AdminDashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

var resetDemoData = args.Contains("--reset-demo-data", StringComparer.OrdinalIgnoreCase);
var seedOnly = args.Contains("--seed-only", StringComparer.OrdinalIgnoreCase);

// DEC1 — فصل الـ Auto-Migrate عن الـ Startup العام لتجنّب سباق الـ Migration في
// بيئة Production متعددة الـ Instances (عدة Pods تحاول الترقية معًا).
// السلوك الافتراضي محافظ (MigrateOnStartup=true) للحفاظ على التوافق مع ما هو موجود،
// لكن يُنصح في الإنتاج بتعطيله (TELLA_MIGRATE_ON_STARTUP=false) وتنفيذ الترقية
// عبر خطوة Deploy منفصلة (CI/CD أو CLI: dotnet ef database update).
// F-040: Auto-Migrate + Seed only in Development or when explicitly enabled via env var
var migrateOnStartup = !string.Equals(
    app.Configuration["TELLA_MIGRATE_ON_STARTUP"], "false", StringComparison.OrdinalIgnoreCase);

if (migrateOnStartup)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await db.Database.MigrateAsync();
}

// F-040 FIX (P1): كان الـSeed يُستدعى في Development فقط — أي أن Production لم
// تُنشأ فيه الأدوار ولا حساب الأدمن الأول إطلاقًا (Seeder غير قابل للوصول).
// الآن يُستدعى دائمًا: EnsureCoreAsync آمن في كل البيئات (ينشئ الأدوار، ويُنشئ
// الأدمن فقط عند تمرير TELLA_ADMIN_EMAIL/TELLA_ADMIN_PASSWORD)، والبيانات
// التجريبية محمية بفحص isDevelopment داخل SeedAsync نفسه.
await DbSeeder.SeedAsync(app.Services, resetDemoData, app.Environment.IsDevelopment());

// Phase 1 — Seed مناطق الشحن والإعدادات الافتراضية (idempotent، يعمل في كل البيئات).
await ShippingSeeder.SeedAsync(app.Services);

if (seedOnly)
    return;

// P1 — Health endpoint للنشر (Load Balancer / Docker healthcheck / Uptime monitors).
// يتحقق من الاتصال بقاعدة البيانات ويرجع 503 عند الفشل حتى يُعاد تشغيل الحاوية.
app.MapGet("/health", async (ApplicationDbContext db) =>
{
    try
    {
        return await db.Database.CanConnectAsync()
            ? Results.Ok(new { status = "healthy", app = "TellaStore" })
            : Results.Json(new { status = "unhealthy", reason = "database" }, statusCode: 503);
    }
    catch
    {
        return Results.Json(new { status = "unhealthy", reason = "database" }, statusCode: 503);
    }
}).AllowAnonymous();

// P2 FIX: بدل بيكسل شفاف 1x1 (كان يظهر كفراغ)، وجّه لصورة placeholder مرئية
app.MapGet("/images/no-image.png", (HttpContext context) =>
{
    context.Response.Redirect("/images/no-image.svg");
    return Task.CompletedTask;
});

app.Run();

// ── Startup Validation ────────────────────────────────────────────────────────
// FIX #16 — التحقق من الـ Settings الأساسية عند الـ Startup وليس عند الاستخدام
static void ValidateRequiredSettings(IConfiguration config, ILogger logger, IHostEnvironment environment)
{
    var errors = new List<string>();

    // Connection String
    var connStr = config.GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(connStr))
        errors.Add("ConnectionStrings:DefaultConnection is required");

    // P1 — تحقق إنتاجي: AllowedHosts="*" يفتح الباب لهجمات Host Header
    // (روابط إعادة تعيين كلمة المرور تحمل الـHost المُرسَل من المهاجم).
    if (environment.IsProduction())
    {
        var allowedHosts = config["AllowedHosts"];
        var allowAnyHost = string.Equals(
            Environment.GetEnvironmentVariable("TELLA_ALLOW_ANY_HOST"), "true",
            StringComparison.OrdinalIgnoreCase);

        if (string.Equals(allowedHosts?.Trim(), "*", StringComparison.Ordinal)
            && !allowAnyHost)
        {
            errors.Add(
                "AllowedHosts must be restricted in Production (currently '*'). " +
                "Set AllowedHosts to your domain(s). Override with TELLA_ALLOW_ANY_HOST=true only if you terminate TLS upstream and know the risks.");
        }

        // Email — بدون SMTP لن يستلم العملاء روابط تأكيد الحساب (RequireConfirmedAccount=true)
        var emailHost = config["EmailSettings:Host"];
        if (string.IsNullOrWhiteSpace(emailHost))
            logger.LogWarning(
                "EmailSettings:Host is not configured in Production. " +
                "Registration confirmation / password reset emails will NOT be delivered (RequireConfirmedAccount=true would block logins).");
    }

    // Paymob — Fail-fast في الإنتاج عند تفعيل الدفع بالبطاقة بدون مفاتيح.
    if (config.GetValue("Paymob:Enabled", true))
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(config["Paymob:SecretKey"]))
            missing.Add("Paymob:SecretKey");
        if (string.IsNullOrWhiteSpace(config["Paymob:PublicKey"]))
            missing.Add("Paymob:PublicKey");
        if (string.IsNullOrWhiteSpace(config["Paymob:HmacSecret"]))
            missing.Add("Paymob:HmacSecret");
        if (!int.TryParse(config["Paymob:IntegrationId"], out var integrationId) || integrationId <= 0)
            missing.Add("Paymob:IntegrationId");

        if (missing.Count > 0)
        {
            var message = "Paymob is enabled but missing configuration: " + string.Join(", ", missing);

            if (environment.IsProduction())
            {
                errors.Add(message +
                    ". Set them via environment variables or User Secrets. " +
                    "Card payments cannot work without them; disable Paymob:Enabled explicitly to run COD-only.");
            }
            else
            {
                logger.LogWarning(
                    "{Message} — card payments will be unavailable until configured.",
                    message);
            }
        }
    }

    // لو في أخطاء حرجة، أوقف التطبيق
    if (errors.Any())
    {
        var errorMsg = string.Join("\n", errors);
        logger.LogCritical("Application startup failed due to missing configuration:\n{Errors}", errorMsg);
        throw new InvalidOperationException(
            $"Missing required configuration:\n{errorMsg}");
    }
}
