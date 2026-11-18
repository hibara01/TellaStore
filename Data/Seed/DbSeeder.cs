using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TellaStore.Helpers;
using TellaStore.Models.Entities;

namespace TellaStore.Data.Seed;

// F-092: This file is 818 lines. Recommended future split:
    //   - RoleSeeder.cs: EnsureCoreAsync (roles + admin/customer/delivery users)
    //   - DemoDataSeeder.cs: ResetDemoAsync (categories + products + images)
    //   - DbSeeder.cs: Orchestrator (SeedAsync entry point only)
    public static class DbSeeder
{
    // SEC1 — بيانات الأدمن الافتراضية تُستخدم في Development فقط.
    // في Production لا يُنشأ أدمن افتراضي إطلاقًا؛ يجب توفير بياناته عبر
    // Environment Variables (TELLA_ADMIN_EMAIL / TELLA_ADMIN_PASSWORD) عند أول تشغيل فقط.
    private const string DevAdminEmail = "admin@tella.com";
    private const string DevAdminPassword = "Admin@12345";
    private const string CustomerPassword = "Customer@12345";
    private const string DeliveryPassword = "Delivery@12345";
    private const string ProductImageUrlsCsv = "Data/Seed/demo-product-image-urls.csv";
    private const string PlaceholderImageUrl = "/images/no-image.svg";

    // SEC1 — مفاتيح Environment Variables لإنشاء الأدمن في Production
    public const string AdminEmailEnvVar = "TELLA_ADMIN_EMAIL";
    public const string AdminPasswordEnvVar = "TELLA_ADMIN_PASSWORD";
    // F-012: Customer/Delivery passwords also configurable via env vars
    public const string CustomerPasswordEnvVar = "TELLA_CUSTOMER_PASSWORD";
    public const string DeliveryPasswordEnvVar = "TELLA_DELIVERY_PASSWORD";

    public static async Task SeedAsync(IServiceProvider serviceProvider, bool resetDemoData = false, bool isDevelopment = false)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var configuration = scope.ServiceProvider.GetService<IConfiguration>();
        var logger = scope.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("TellaStore.Data.Seed.DbSeeder");

        await EnsureCoreAsync(userManager, roleManager, configuration, logger, isDevelopment);

        if (!resetDemoData)
            return;

        if (!isDevelopment)
            throw new InvalidOperationException("Demo reset is allowed only in Development.");

        await ResetDemoAsync(context, userManager, configuration, isDevelopment);
    }

    #region Core Setup (Roles + Admin + Customer + Delivery)
    private static async Task EnsureCoreAsync(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IConfiguration? configuration,
        ILogger? logger,
        bool isDevelopment)
    {
        // الأدوار تُنشأ دائمًا في كل البيئات (آمن)
        foreach (var role in new[] { "Admin", "Delivery", "Customer" })
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        // SEC1 — منطق إنشاء الأدمن يختلف حسب البيئة
        string? adminEmail;
        string? adminPassword;
        bool forcePasswordChange;

        if (isDevelopment)
        {
            // في Development فقط نستخدم الأدمن التجريبي الثابت لتسهيل الاختبار المحلي
            adminEmail = DevAdminEmail;
            adminPassword = DevAdminPassword;
            forcePasswordChange = false;
        }
        else
        {
            // في Production نقرأ من Environment Variables فقط ولا نستخدم قيمًا افتراضية مدمجة
            adminEmail = configuration?[AdminEmailEnvVar];
            adminPassword = configuration?[AdminPasswordEnvVar];
            forcePasswordChange = true;

            if (string.IsNullOrWhiteSpace(adminEmail) || string.IsNullOrWhiteSpace(adminPassword))
            {
                // لا يُنشأ أي أدمن في Production بدون بيانات صريحة. نسجّل تحذيرًا واضحًا
                // ليتمكن المشغّل من إنشاء الأدمن عبر CLI أو Environment Variables.
                logger?.LogWarning(
                    "No admin account created in Production: set {EmailEnv} and {PasswordEnv} environment variables " +
                    "to bootstrap the first admin on next startup. No default admin is ever created in Production.",
                    AdminEmailEnvVar, AdminPasswordEnvVar);
                return;
            }

            // التحقق من الحد الأدنى لقوة كلمة المرور حتى لا تُمرّر كلمة ضعيفة عبر Env
            if (adminPassword.Length < 8)
            {
                logger?.LogError(
                    "Refusing to seed admin: {PasswordEnv} is shorter than 8 characters. No admin account created.",
                    AdminPasswordEnvVar);
                return;
            }
        }

        var admin = await userManager.FindByEmailAsync(adminEmail!);
        if (admin == null)
        {
            admin = new ApplicationUser
            {
                UserName = adminEmail,
                Email = adminEmail,
                FirstName = "تيلا",
                LastName = "أدمن",
                EmailConfirmed = true,
                IsActive = true,
                MustChangePassword = forcePasswordChange
            };

            var result = await userManager.CreateAsync(admin, adminPassword!);
            if (!result.Succeeded)
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));

            logger?.LogInformation(
                "Seeded admin account '{Email}' (MustChangePassword={Force}).",
                adminEmail, forcePasswordChange);
        }

        if (!await userManager.IsInRoleAsync(admin, "Admin"))
            await userManager.AddToRoleAsync(admin, "Admin");
    }

    #endregion

    #region Demo Data (Products + Categories)
    private static async Task ResetDemoAsync(ApplicationDbContext context, UserManager<ApplicationUser> userManager, IConfiguration? configuration, bool isDevelopment)
    {
        await ClearStoreDataAsync(context);
        await DeleteDemoUsersAsync(userManager);

        var categories = await SeedCategoriesAsync(context);
        var users = await SeedUsersAsync(context, userManager, configuration, isDevelopment);
        var products = await SeedProductsAsync(context, categories);
        await SeedDiscountsAsync(context, products, categories);
        await SeedEngagementAsync(context, users.Customers, products);
        await SeedOrdersAsync(context, users, products);
    }

    private static async Task ClearStoreDataAsync(ApplicationDbContext context)
    {
        context.DeliveryAssignments.RemoveRange(context.DeliveryAssignments.IgnoreQueryFilters());
        context.OrderStatusHistories.RemoveRange(context.OrderStatusHistories.IgnoreQueryFilters());
        context.OrderItems.RemoveRange(context.OrderItems.IgnoreQueryFilters());
        context.Orders.RemoveRange(context.Orders.IgnoreQueryFilters());
        context.Notifications.RemoveRange(context.Notifications.IgnoreQueryFilters());
        context.WishlistItems.RemoveRange(context.WishlistItems.IgnoreQueryFilters());
        context.Reviews.RemoveRange(context.Reviews.IgnoreQueryFilters());
        context.Discounts.RemoveRange(context.Discounts.IgnoreQueryFilters());
        context.ProductImages.RemoveRange(context.ProductImages.IgnoreQueryFilters());
        context.ProductVariants.RemoveRange(context.ProductVariants.IgnoreQueryFilters());
        context.Products.RemoveRange(context.Products.IgnoreQueryFilters());
        context.Categories.RemoveRange(context.Categories.IgnoreQueryFilters());
        context.Addresses.RemoveRange(context.Addresses.IgnoreQueryFilters());
        await context.SaveChangesAsync();
    }

    private static async Task DeleteDemoUsersAsync(UserManager<ApplicationUser> userManager)
    {
        var emails = Enumerable.Range(1, 10).Select(i => $"customer{i}@tella.com")
            .Concat(Enumerable.Range(1, 3).Select(i => $"delivery{i}@tella.com"))
            .Append("customer@tella.com")
            .Append("delivery@tella.com");

        foreach (var email in emails)
        {
            var user = await userManager.FindByEmailAsync(email);
            if (user != null)
                await userManager.DeleteAsync(user);
        }
    }

    private static async Task<Dictionary<string, Category>> SeedCategoriesAsync(ApplicationDbContext context)
    {
        var categories = new Dictionary<string, Category>();

        async Task<Category> AddCategory(string key, string name, string slug, int sortOrder, Category? parent = null)
        {
            var category = new Category
            {
                Name = name,
                Slug = slug,
                Description = $"تشكيلة {name}",
                ParentCategoryId = parent?.Id,
                SortOrder = sortOrder,
                IsActive = true
            };
            context.Categories.Add(category);
            await context.SaveChangesAsync();
            categories[key] = category;
            return category;
        }

        // الـ Slug ثابت بالإنجليزي/لاتيني عشان يفضل مناسب لروابط الـ URL، والاسم الظاهر للعميل بالعربي.
        var men = await AddCategory("men", "رجالي", "men", 1);
        await AddCategory("men-tshirts", "تيشيرتات رجالي", "men-tshirts", 1, men);
        await AddCategory("men-shirts", "قمصان رجالي", "men-shirts", 2, men);
        await AddCategory("men-pants", "بناطيل رجالي", "men-pants", 3, men);
        await AddCategory("men-jackets", "جاكيتات رجالي", "men-jackets", 4, men);
        await AddCategory("men-formal", "رجالي كلاسيك", "men-formal", 5, men);

        var women = await AddCategory("women", "حريمي", "women", 2);
        await AddCategory("women-dresses", "فساتين", "women-dresses", 1, women);
        await AddCategory("women-tops", "بلوزات حريمي", "women-tops", 2, women);
        await AddCategory("women-pants", "بناطيل حريمي", "women-pants", 3, women);
        await AddCategory("women-jackets", "جاكيتات حريمي", "women-jackets", 4, women);
        await AddCategory("women-formal", "حريمي كلاسيك", "women-formal", 5, women);

        var kids = await AddCategory("kids", "أطفال", "kids", 3);
        await AddCategory("kids-boys", "أولاد", "kids-boys", 1, kids);
        await AddCategory("kids-girls", "بنات", "kids-girls", 2, kids);
        await AddCategory("kids-baby", "بيبي", "kids-baby", 3, kids);

        var shoes = await AddCategory("shoes", "أحذية", "shoes", 4);
        await AddCategory("men-shoes", "أحذية رجالي", "men-shoes", 1, shoes);
        await AddCategory("women-shoes", "أحذية حريمي", "women-shoes", 2, shoes);
        await AddCategory("sport-shoes", "أحذية رياضية", "sport-shoes", 3, shoes);
        await AddCategory("kids-shoes", "أحذية أطفال", "kids-shoes", 4, shoes);

        var accessories = await AddCategory("accessories", "إكسسوارات", "accessories", 5);
        await AddCategory("bags", "شنط", "bags", 1, accessories);
        await AddCategory("belts", "أحزمة", "belts", 2, accessories);
        await AddCategory("caps", "كابات", "caps", 3, accessories);
        await AddCategory("wallets", "محافظ", "wallets", 4, accessories);

        var sport = await AddCategory("sport", "ملابس رياضية", "sportswear", 6);
        await AddCategory("men-sport", "رياضي رجالي", "men-sport", 1, sport);
        await AddCategory("women-sport", "رياضي حريمي", "women-sport", 2, sport);

        return categories;
    }

    private static async Task<DemoUsers> SeedUsersAsync(ApplicationDbContext context, UserManager<ApplicationUser> userManager, IConfiguration? configuration, bool isDevelopment)
    {
        var customers = new List<ApplicationUser>();
        var customerNames = new[]
        {
            ("عمر", "حسن"), ("مريم", "علي"), ("يوسف", "نبيل"), ("سلمى", "ماهر"), ("أحمد", "سمير"),
            ("نور", "عادل"), ("كريم", "فتحي"), ("هنا", "مصطفى"), ("فريدة", "كمال"), ("زياد", "طارق")
        };

        for (var i = 1; i <= 10; i++)
        {
            var (first, last) = customerNames[i - 1];
            var email = $"customer{i}@tella.com";
            var customer = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FirstName = first,
                LastName = last,
                PhoneNumber = $"010000000{i:00}",
                EmailConfirmed = true,
                IsActive = true
            };
            var customerPassword = isDevelopment
                ? CustomerPassword
                : configuration?[CustomerPasswordEnvVar] ?? CustomerPassword;
            await userManager.CreateAsync(customer, customerPassword);
            await userManager.AddToRoleAsync(customer, "Customer");
            customers.Add(customer);
        }

        var deliveryUsers = new List<ApplicationUser>();
        for (var i = 1; i <= 3; i++)
        {
            var email = $"delivery{i}@tella.com";
            var delivery = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FirstName = "مندوب",
                LastName = $"توصيل {i}",
                PhoneNumber = $"011000000{i:00}",
                EmailConfirmed = true,
                IsActive = true,
                IsAvailable = true,
                MaxActiveOrders = 5
            };
            var deliveryPassword = isDevelopment
                ? DeliveryPassword
                : configuration?[DeliveryPasswordEnvVar] ?? DeliveryPassword;
            await userManager.CreateAsync(delivery, deliveryPassword);
            await userManager.AddToRoleAsync(delivery, "Delivery");
            deliveryUsers.Add(delivery);
        }

        var governorates = new[] { "القاهرة", "الجيزة", "الإسكندرية", "المنصورة", "طنطا" };
        foreach (var customer in customers)
        {
            var index = customers.IndexOf(customer);
            context.Addresses.Add(new Address
            {
                UserId = customer.Id,
                Label = "المنزل",
                Street = $"عمارة {12 + index}, شارع الموضة",
                City = governorates[index % governorates.Length],
                Governorate = governorates[index % governorates.Length],
                PostalCode = $"11{index:000}",
                Notes = "عنوان توصيل تجريبي",
                IsDefault = true
            });
        }

        await context.SaveChangesAsync();

        return new DemoUsers(customers, deliveryUsers);
    }

    private static async Task<List<Product>> SeedProductsAsync(
        ApplicationDbContext context,
        Dictionary<string, Category> categories)
    {
        var products = new List<Product>();
        var specs = BuildProductSpecs();
        var imageUrlMap = LoadDemoImageUrls();
        var nameCounts = new Dictionary<string, int>();

        for (var i = 0; i < specs.Count; i++)
        {
            var spec = specs[i];
            var baseSlug = SlugHelper.GenerateSlug(spec.Name);
            nameCounts[baseSlug] = nameCounts.GetValueOrDefault(baseSlug) + 1;
            var slug = nameCounts[baseSlug] == 1 ? baseSlug : $"{baseSlug}-{nameCounts[baseSlug]}";
            var product = new Product
            {
                Name = spec.Name,
                Slug = slug,
                Description = $"{spec.Name} بخامة مريحة وقصة عملية تناسب الاستخدام اليومي بأسلوب تيلا المميز.",
                BasePrice = spec.Price,
                CategoryId = categories[spec.CategoryKey].Id,
                Season = spec.Season,
                IsFeatured = i % 9 == 0,
                IsActive = true
            };

            foreach (var color in spec.Colors)
            {
                foreach (var size in spec.Sizes)
                {
                    var stock = ((i + color.Name.Length + size.Length) % 8 == 0) ? 2 : 7 + ((i + size.Length) % 19);
                    product.Variants.Add(new ProductVariant
                    {
                        Color = color.Name,
                        ColorHex = color.Hex,
                        Size = size,
                        SizeType = spec.SizeType,
                        Stock = stock,
                        PriceModifier = spec.PriceModifier,
                        SKU = $"TELLA-{i + 1:000}-{NormalizeSku(color.EnglishKey)}-{NormalizeSku(size)}"
                    });
                }
            }

            context.Products.Add(product);
            await context.SaveChangesAsync();

            var mainColor = spec.Colors[0];
            var secondColor = spec.Colors.Count > 1 ? spec.Colors[1] : spec.Colors[0];
            var imageUrls = imageUrlMap.GetValueOrDefault(spec.Name) ?? DemoImageUrls.Empty;
            product.Images.Add(await CreateDemoProductImageAsync(product.Id, spec, mainColor, imageUrls.MainImageUrl, true, 0, i));
            if (!string.IsNullOrWhiteSpace(imageUrls.SecondImageUrl))
                product.Images.Add(await CreateDemoProductImageAsync(product.Id, spec, secondColor, imageUrls.SecondImageUrl, false, 1, i + 100));
            await context.SaveChangesAsync();

            products.Add(product);
        }

        return products;
    }

    private static Task<ProductImage> CreateDemoProductImageAsync(
        int productId,
        ProductSpec spec,
        ColorSpec color,
        string? configuredImageUrl,
        bool isMain,
        int sortOrder,
        int seed)
    {
        var imageUrl = string.IsNullOrWhiteSpace(configuredImageUrl)
            ? BuildRemoteProductImageUrl(spec, color, seed)
            : configuredImageUrl.Trim();

        if (string.IsNullOrWhiteSpace(imageUrl))
            imageUrl = PlaceholderImageUrl;

        return Task.FromResult(new ProductImage
        {
            ProductId = productId,
            ImageUrl = imageUrl,
            PublicId = null,
            IsMain = isMain,
            SortOrder = sortOrder
        });
    }

    private static string BuildRemoteProductImageUrl(ProductSpec spec, ColorSpec color, int seed)
    {
        // البحث عن صور المنتجات بيتم بمصطلحات إنجليزية لأن مزوّد الصور (loremflickr) لا يدعم العربي،
        // لكن ده داخلي فقط ولا يظهر للمستخدم.
        var productQuery = spec.CategoryKey switch
        {
            "men-tshirts" => "men t-shirt fashion product",
            "men-shirts" => "men shirt fashion product",
            "men-pants" => "men pants fashion product",
            "men-jackets" => "men jacket fashion product",
            "men-formal" => "men suit blazer fashion product",
            "women-dresses" => "women dress fashion product",
            "women-tops" => "women blouse top fashion product",
            "women-pants" => "women pants fashion product",
            "women-jackets" => "women jacket fashion product",
            "women-formal" => "women formal blazer fashion product",
            "kids-boys" => "boys kids clothes fashion product",
            "kids-girls" => "girls kids clothes fashion product",
            "kids-baby" => "baby clothes fashion product",
            "men-shoes" => "men shoes fashion product",
            "women-shoes" => "women shoes fashion product",
            "sport-shoes" => "running shoes sport product",
            "kids-shoes" => "kids shoes product",
            "bags" => "fashion bag product",
            "belts" => "leather belt product",
            "caps" => "baseball cap fashion product",
            "wallets" => "leather wallet product",
            "men-sport" => "men sportswear outfit product",
            "women-sport" => "women sportswear outfit product",
            _ => "fashion clothing product"
        };

        var tags = string.Join(",", $"{color.EnglishKey} {productQuery}"
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => Uri.EscapeDataString(t.ToLowerInvariant())));
        return $"https://loremflickr.com/900/1100/{tags}?lock={1000 + seed}";
    }

    private static Dictionary<string, DemoImageUrls> LoadDemoImageUrls()
    {
        var path = Path.Combine(AppContext.BaseDirectory, ProductImageUrlsCsv);
        if (!File.Exists(path))
            path = Path.Combine(Directory.GetCurrentDirectory(), ProductImageUrlsCsv);
        if (!File.Exists(path))
            return new Dictionary<string, DemoImageUrls>(StringComparer.OrdinalIgnoreCase);

        var lines = File.ReadAllLines(path)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();
        if (lines.Count <= 1)
            return new Dictionary<string, DemoImageUrls>(StringComparer.OrdinalIgnoreCase);

        var headers = SplitCsvLine(lines[0]);
        var productNameIndex = headers.FindIndex(h => h.Equals("ProductName", StringComparison.OrdinalIgnoreCase));
        var mainUrlIndex = headers.FindIndex(h =>
            h.Equals("ImageURL", StringComparison.OrdinalIgnoreCase)
            || h.Equals("MainImageUrl", StringComparison.OrdinalIgnoreCase)
            || h.Equals("MainImageURL", StringComparison.OrdinalIgnoreCase));
        var secondUrlIndex = headers.FindIndex(h =>
            h.Equals("SecondImageUrl", StringComparison.OrdinalIgnoreCase)
            || h.Equals("SecondImageURL", StringComparison.OrdinalIgnoreCase));

        if (productNameIndex < 0 || mainUrlIndex < 0)
            return new Dictionary<string, DemoImageUrls>(StringComparer.OrdinalIgnoreCase);

        var map = new Dictionary<string, DemoImageUrls>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var values = SplitCsvLine(line);
            if (values.Count <= Math.Max(productNameIndex, mainUrlIndex))
                continue;

            var productName = values[productNameIndex].Trim();
            var mainUrl = values[mainUrlIndex].Trim();
            var secondUrl = secondUrlIndex >= 0 && values.Count > secondUrlIndex
                ? values[secondUrlIndex].Trim()
                : null;

            if (!string.IsNullOrWhiteSpace(productName) && !string.IsNullOrWhiteSpace(mainUrl))
                map[productName] = new DemoImageUrls(mainUrl, secondUrl);
        }

        return map;
    }

    private static List<string> SplitCsvLine(string line)
    {
        var values = new List<string>();
        var current = new System.Text.StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        values.Add(current.ToString());
        return values;
    }

    private static async Task SeedDiscountsAsync(ApplicationDbContext context, List<Product> products, Dictionary<string, Category> categories)
    {
        var now = DateTime.UtcNow;
        context.Discounts.AddRange(
            new Discount
            {
                Name = "خصم الموضة الصيفية 15%",
                Code = null,
                Target = DiscountTarget.Category,
                CategoryId = categories["women-dresses"].Id,
                Type = DiscountType.Percentage,
                Value = 15,
                StartDate = now.AddDays(-7),
                EndDate = now.AddMonths(2),
                IsActive = true
            },
            new Discount
            {
                Name = "خصم الأحذية الرياضية 10%",
                Code = null,
                Target = DiscountTarget.Category,
                CategoryId = categories["sport-shoes"].Id,
                Type = DiscountType.Percentage,
                Value = 10,
                StartDate = now.AddDays(-3),
                EndDate = now.AddMonths(1),
                IsActive = true
            },
            new Discount
            {
                Name = "ترحيب تيلا",
                Code = "TELLA10",
                Target = DiscountTarget.AllStore,
                Type = DiscountType.Percentage,
                Value = 10,
                MinimumOrderAmount = 700,
                StartDate = now.AddDays(-5),
                EndDate = now.AddMonths(3),
                IsActive = true
            },
            new Discount
            {
                Name = "خصم الطلبات الكبيرة",
                Code = "SAVE150",
                Target = DiscountTarget.AllStore,
                Type = DiscountType.FixedAmount,
                Value = 150,
                MinimumOrderAmount = 1500,
                StartDate = now.AddDays(-5),
                EndDate = now.AddMonths(3),
                IsActive = true
            },
            new Discount
            {
                Name = "عرض المنتج المميز",
                Code = "FEATURE20",
                Target = DiscountTarget.Product,
                ProductId = products.First(p => p.IsFeatured).Id,
                Type = DiscountType.Percentage,
                Value = 20,
                StartDate = now.AddDays(-2),
                EndDate = now.AddMonths(1),
                IsActive = true
            });

        await context.SaveChangesAsync();
    }

    private static async Task SeedEngagementAsync(ApplicationDbContext context, List<ApplicationUser> customers, List<Product> products)
    {
        var reviewComments = new[]
        {
            "مقاس مريح وخامة كويسة جدًا.",
            "شكله أحلى من الصور بصراحة.",
            "اللون قريب جدًا من الصورة على الموقع.",
            "قطعة عملية للاستخدام اليومي.",
            "التوصيل سريع والتغليف كان حلو."
        };

        for (var i = 0; i < customers.Count; i++)
        {
            context.WishlistItems.Add(new WishlistItem { UserId = customers[i].Id, ProductId = products[(i * 7) % products.Count].Id });
            context.WishlistItems.Add(new WishlistItem { UserId = customers[i].Id, ProductId = products[(i * 7 + 3) % products.Count].Id });

            context.Reviews.Add(new Review
            {
                UserId = customers[i].Id,
                ProductId = products[(i * 5 + 1) % products.Count].Id,
                Rating = 4 + (i % 2),
                Comment = reviewComments[i % reviewComments.Length],
                IsApproved = true,
                IsVerifiedPurchase = i % 3 != 0
            });
        }

        await context.SaveChangesAsync();
    }

    private static async Task SeedOrdersAsync(ApplicationDbContext context, DemoUsers users, List<Product> products)
    {
        var admin = await context.Users.FirstAsync(u => u.Email == DevAdminEmail);
        var statuses = new[]
        {
            OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Processing,
            OrderStatus.Shipped, OrderStatus.Delivered, OrderStatus.Cancelled
        };

        for (var i = 0; i < 12; i++)
        {
            var customer = users.Customers[i % users.Customers.Count];
            var product = products[(i * 6) % products.Count];
            var variant = product.Variants.First(v => !v.IsDeleted && v.IsActive);
            var quantity = 1 + (i % 2);
            var subtotal = (product.BasePrice + variant.PriceModifier) * quantity;
            var discount = i % 4 == 0 ? Math.Round(subtotal * 0.10m, 2) : 0;
            var status = statuses[i % statuses.Length];
            var order = new Order
            {
                UserId = customer.Id,
                ShippingStreet = $"عمارة {20 + i}, شارع تجريبي",
                ShippingCity = i % 2 == 0 ? "القاهرة" : "الجيزة",
                ShippingGovernorate = i % 2 == 0 ? "القاهرة" : "الجيزة",
                ShippingNotes = "طلب تجريبي للاختبار",
                CustomerPhone = customer.PhoneNumber,
                SubTotal = subtotal,
                DiscountAmount = discount,
                CouponCode = discount > 0 ? "TELLA10" : null,
                CouponDiscountAmount = discount,
                Total = subtotal - discount,
                Status = status,
                DeliveryCode = status is OrderStatus.Shipped or OrderStatus.Delivered ? $"{2000 + i}" : null,
                IsCodeVerified = status == OrderStatus.Delivered,
                AdminNotes = "طلب تجريبي"
            };
            order.Items.Add(new OrderItem
            {
                ProductId = product.Id,
                VariantId = variant.Id,
                ProductName = product.Name,
                Color = variant.Color,
                Size = variant.Size,
                ImageUrl = product.Images.FirstOrDefault(i => i.IsMain)?.ImageUrl ?? product.Images.First().ImageUrl,
                UnitPrice = product.BasePrice + variant.PriceModifier,
                Quantity = quantity
            });
            order.StatusHistory.Add(new OrderStatusHistory
            {
                OldStatus = OrderStatus.Pending,
                NewStatus = status,
                Notes = "حالة تجريبية",
                ChangedByUserId = admin.Id
            });

            if (status is OrderStatus.Shipped or OrderStatus.Delivered)
            {
                order.DeliveryAssignment = new DeliveryAssignment
                {
                    DeliveryUserId = users.DeliveryUsers[i % users.DeliveryUsers.Count].Id,
                    Status = status == OrderStatus.Delivered ? DeliveryAssignmentStatus.Delivered : DeliveryAssignmentStatus.OnTheWay,
                    DeliveredAt = status == OrderStatus.Delivered ? DateTime.UtcNow.AddDays(-1) : null,
                    Notes = "تعيين توصيل تجريبي"
                };
            }

            context.Orders.Add(order);
        }

        foreach (var adminUser in await context.Users.Where(u => u.Email == DevAdminEmail).ToListAsync())
        {
            context.Notifications.Add(new Notification
            {
                UserId = adminUser.Id,
                Title = "البيانات التجريبية جاهزة",
                Message = "تم تجهيز كتالوج المنتجات والطلبات ومندوبي التوصيل التجريبيين لمتجر تيلا.",
                Type = NotificationType.NewOrder,
                Link = "/Admin/AdminDashboard"
            });
        }

        await context.SaveChangesAsync();
    }

    private static List<ProductSpec> BuildProductSpecs()
    {
        var palette = new[]
        {
            new ColorSpec("أسود", "black", "#111827"), new ColorSpec("أبيض", "white", "#F8FAFC"), new ColorSpec("كحلي", "navy", "#1E3A8A"),
            new ColorSpec("زيتي", "olive", "#556B2F"), new ColorSpec("بيج", "beige", "#D6B98C"), new ColorSpec("عنابي", "burgundy", "#7F1D1D"),
            new ColorSpec("سماوي", "sky", "#7DD3FC"), new ColorSpec("وردي", "rose", "#F4A7B9"), new ColorSpec("رمادي", "gray", "#6B7280"),
            new ColorSpec("بني فاتح", "tan", "#B7791F"), new ColorSpec("أخضر", "green", "#15803D"), new ColorSpec("أحمر", "red", "#DC2626")
        };

        var specs = new List<ProductSpec>();
        void AddMany(string categoryKey, string prefix, int count, decimal startPrice, SizeType sizeType, string[] sizes, Season season, decimal step = 35, decimal modifier = 0)
        {
            for (var i = 1; i <= count; i++)
            {
                var colors = new List<ColorSpec>
                {
                    palette[(i + categoryKey.Length) % palette.Length],
                    palette[(i * 3 + prefix.Length) % palette.Length]
                };
                specs.Add(new ProductSpec(
                    categoryKey,
                    $"{prefix} {i:00}",
                    startPrice + (i % 8) * step,
                    sizeType,
                    sizes,
                    colors.DistinctBy(c => c.Name).ToList(),
                    season,
                    modifier));
            }
        }

        AddMany("men-tshirts", "تيشيرت أساسي", 7, 420, SizeType.Letters, new[] { "S", "M", "L", "XL" }, Season.Summer);
        AddMany("men-shirts", "قميص أكسفورد", 5, 680, SizeType.Letters, new[] { "S", "M", "L", "XL", "XXL" }, Season.AllSeason);
        AddMany("men-pants", "بنطلون شينو سليم", 5, 850, SizeType.Numbers, new[] { "30", "32", "34", "36" }, Season.AllSeason);
        AddMany("men-jackets", "جاكيت خفيف", 4, 1250, SizeType.Letters, new[] { "M", "L", "XL" }, Season.Winter);
        AddMany("men-formal", "بليزر كلاسيك", 4, 1950, SizeType.Letters, new[] { "M", "L", "XL", "XXL" }, Season.AllSeason);
        AddMany("women-dresses", "فستان ميدي", 7, 980, SizeType.Letters, new[] { "XS", "S", "M", "L" }, Season.Summer);
        AddMany("women-tops", "بلوزة ناعمة", 5, 540, SizeType.Letters, new[] { "XS", "S", "M", "L", "XL" }, Season.AllSeason);
        AddMany("women-pants", "بنطلون مخصّر", 5, 890, SizeType.Numbers, new[] { "28", "30", "32", "34" }, Season.AllSeason);
        AddMany("women-jackets", "جاكيت قصير", 4, 1320, SizeType.Letters, new[] { "S", "M", "L" }, Season.Winter);
        AddMany("women-formal", "طقم رسمي", 4, 1750, SizeType.Letters, new[] { "S", "M", "L", "XL" }, Season.AllSeason);
        AddMany("kids-boys", "طقم ولادي", 4, 450, SizeType.Kids, new[] { "2Y", "4Y", "6Y", "8Y" }, Season.AllSeason);
        AddMany("kids-girls", "طقم بناتي", 4, 470, SizeType.Kids, new[] { "2Y", "4Y", "6Y", "8Y" }, Season.AllSeason);
        AddMany("kids-baby", "طقم بيبي", 4, 390, SizeType.Kids, new[] { "6M", "12M", "18M", "24M" }, Season.AllSeason);
        AddMany("men-shoes", "سنيكر جلد", 4, 1350, SizeType.Numbers, new[] { "40", "41", "42", "43", "44" }, Season.AllSeason);
        AddMany("women-shoes", "لوفر يومي", 4, 1280, SizeType.Numbers, new[] { "37", "38", "39", "40", "41" }, Season.AllSeason);
        AddMany("sport-shoes", "حذاء جري رياضي", 4, 1490, SizeType.Numbers, new[] { "38", "39", "40", "41", "42", "43", "44" }, Season.AllSeason);
        AddMany("kids-shoes", "سنيكر أطفال", 4, 720, SizeType.Numbers, new[] { "28", "30", "32", "34" }, Season.AllSeason);
        AddMany("bags", "شنطة سيتي", 3, 790, SizeType.FreeSize, new[] { "مقاس واحد" }, Season.AllSeason);
        AddMany("belts", "حزام كلاسيك", 3, 360, SizeType.FreeSize, new[] { "مقاس واحد" }, Season.AllSeason);
        AddMany("caps", "كاب قطن", 3, 290, SizeType.FreeSize, new[] { "مقاس واحد" }, Season.Summer);
        AddMany("wallets", "محفظة سليم", 3, 430, SizeType.FreeSize, new[] { "مقاس واحد" }, Season.AllSeason);
        AddMany("men-sport", "طقم تدريب رجالي", 5, 920, SizeType.Letters, new[] { "S", "M", "L", "XL" }, Season.AllSeason);
        AddMany("women-sport", "طقم رياضي حريمي", 5, 940, SizeType.Letters, new[] { "XS", "S", "M", "L" }, Season.AllSeason);

        return specs;
    }

    private static string NormalizeSku(string value)
        => new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private sealed record DemoUsers(List<ApplicationUser> Customers, List<ApplicationUser> DeliveryUsers);
    private sealed record DemoImageUrls(string MainImageUrl, string? SecondImageUrl)
    {
        public static DemoImageUrls Empty { get; } = new(string.Empty, null);
    }

    #endregion

    // Name = اسم اللون الظاهر للعميل بالعربي. EnglishKey = يُستخدم داخليًا فقط لتوليد الـ SKU وروابط بحث الصور.
    private sealed record ColorSpec(string Name, string EnglishKey, string Hex);
    private sealed record ProductSpec(
        string CategoryKey,
        string Name,
        decimal Price,
        SizeType SizeType,
        string[] Sizes,
        List<ColorSpec> Colors,
        Season Season,
        decimal PriceModifier);
}


