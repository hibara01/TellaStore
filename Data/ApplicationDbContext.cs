using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TellaStore.Models.Entities;

namespace TellaStore.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options) { }

    public DbSet<Category> Categories { get; set; }
    public DbSet<Product> Products { get; set; }
    public DbSet<ProductVariant> ProductVariants { get; set; }
    public DbSet<ProductImage> ProductImages { get; set; }
    public DbSet<Address> Addresses { get; set; }
    public DbSet<Order> Orders { get; set; }
    public DbSet<OrderItem> OrderItems { get; set; }
    public DbSet<OrderStatusHistory> OrderStatusHistories { get; set; }
    public DbSet<DeliveryAssignment> DeliveryAssignments { get; set; }
    public DbSet<WishlistItem> WishlistItems { get; set; }
    public DbSet<Review> Reviews { get; set; }
    public DbSet<Discount> Discounts { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<SiteAppearanceSettings> SiteAppearanceSettings { get; set; }

    // Paymob — سجل محاولات الدفع وأحداث الـWebhook
    public DbSet<PaymentTransaction> PaymentTransactions { get; set; }
    public DbSet<WebhookEvent> WebhookEvents { get; set; }

    // P4 — Shipping engine
    public DbSet<ShippingZone> ShippingZones { get; set; }
    public DbSet<ShippingMethod> ShippingMethods { get; set; }

    // Phase 1 — Shipping configuration / governorates / audit
    public DbSet<ShippingZoneGovernorate> ShippingZoneGovernorates { get; set; }
    public DbSet<ShippingConfiguration> ShippingConfigurations { get; set; }
    public DbSet<ShippingAuditLog> ShippingAuditLogs { get; set; }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>()
            .Property(u => u.IsAvailable)
            .HasDefaultValue(true);

        builder.Entity<ApplicationUser>()
            .Property(u => u.MaxActiveOrders)
            .HasDefaultValue(5);

        // ── Global Soft Delete Filters ────────────────────────────────────────────
        // Automatically exclude soft-deleted records from all queries.
        builder.Entity<Product>().HasQueryFilter(p => !p.IsDeleted);
        builder.Entity<Category>().HasQueryFilter(c => !c.IsDeleted);
        builder.Entity<ProductVariant>().HasQueryFilter(v => !v.IsDeleted);
        builder.Entity<Order>().HasQueryFilter(o => !o.IsDeleted);
        builder.Entity<OrderItem>().HasQueryFilter(oi => !oi.IsDeleted);
        builder.Entity<OrderStatusHistory>().HasQueryFilter(osh => !osh.IsDeleted);
        builder.Entity<DeliveryAssignment>().HasQueryFilter(da => !da.IsDeleted);
        builder.Entity<ProductImage>().HasQueryFilter(pi => !pi.IsDeleted);
        builder.Entity<Review>().HasQueryFilter(r => !r.IsDeleted);
        builder.Entity<Notification>().HasQueryFilter(n => !n.IsDeleted);
        builder.Entity<WishlistItem>().HasQueryFilter(w => !w.IsDeleted);
        // P1 FIX: كانت ناقصة رغم وجود IsDeleted — أي FindAsync/استعلام مباشر
        // عليها كان يمكن أن يعيد صفوفًا محذوفة.
        builder.Entity<Address>().HasQueryFilter(a => !a.IsDeleted);
        builder.Entity<Discount>().HasQueryFilter(d => !d.IsDeleted);
        builder.Entity<SiteAppearanceSettings>().HasQueryFilter(s => !s.IsDeleted);
        builder.Entity<PaymentTransaction>().HasQueryFilter(p => !p.IsDeleted);
        builder.Entity<WebhookEvent>().HasQueryFilter(w => !w.IsDeleted);

        // P4 — Shipping entities query filters
        builder.Entity<ShippingZone>().HasQueryFilter(z => !z.IsDeleted);
        builder.Entity<ShippingMethod>().HasQueryFilter(m => !m.IsDeleted);
        // Phase 1 — matching filter على الروابط حتى لا تُرجع محافظات مناطق محذوفة ناعمًا.
        builder.Entity<ShippingZoneGovernorate>()
            .HasQueryFilter(g => !g.ShippingZone.IsDeleted);

        // Phase 1 — Shipping configuration is a singleton row; the key is never generated.
        builder.Entity<ShippingConfiguration>()
            .Property(c => c.Id)
            .ValueGeneratedNever();
        builder.Entity<ShippingConfiguration>()
            .HasIndex(c => c.UpdatedAt);

        // ── Unique Indexes (Partial — تتجاهل الصفوف المحذوفة ناعمًا) ──────────────
        // P1 FIX: بدون الفلتر `IsDeleted = false` كان إعادة استخدام Slug/SKU/Code/Email
        // لصف محذوف ناعمًا يفشل بـDbUpdateException رغم أن الفحص في الكود يمرّ.
        const string NotDeleted = "[IsDeleted] = 0";
        builder.Entity<Product>().HasIndex(p => p.Slug).IsUnique().HasFilter(NotDeleted);
        builder.Entity<Category>().HasIndex(c => c.Slug).IsUnique().HasFilter(NotDeleted);
        builder.Entity<ProductVariant>().HasIndex(v => v.SKU).IsUnique().HasFilter(NotDeleted);
        builder.Entity<WishlistItem>().HasIndex(w => new { w.UserId, w.ProductId }).IsUnique().HasFilter(NotDeleted);
        builder.Entity<Review>().HasIndex(r => new { r.UserId, r.ProductId }).IsUnique().HasFilter(NotDeleted);
        builder.Entity<Discount>()
            .HasIndex(d => d.Code)
            .IsUnique()
            .HasFilter("[Code] IS NOT NULL AND [IsDeleted] = 0");
        // P1 FIX: مفتاح Idempotency فريد لكل مستخدم — خط الدفاع الأخير ضد الطلبات المكررة.
        builder.Entity<Order>()
            .HasIndex(o => new { o.UserId, o.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL");

        // ── Paymob — الفهارس الفريدة تمنع تكرار المحاولات/الأحداث ──────────────
        builder.Entity<PaymentTransaction>()
            .HasIndex(p => p.SpecialReference)
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
        builder.Entity<PaymentTransaction>()
            .HasIndex(p => p.IntentionId)
            .IsUnique()
            .HasFilter("[IntentionId] IS NOT NULL AND [IsDeleted] = 0");
        builder.Entity<PaymentTransaction>()
            .HasIndex(p => p.ProviderOrderId)
            .IsUnique()
            .HasFilter("[ProviderOrderId] IS NOT NULL AND [IsDeleted] = 0");
        builder.Entity<PaymentTransaction>()
            .HasIndex(p => p.ProviderTransactionId);
        builder.Entity<PaymentTransaction>()
            .HasIndex(p => new { p.OrderId, p.Status });
        builder.Entity<WebhookEvent>()
            .HasIndex(w => w.EventKey)
            .IsUnique();
        builder.Entity<WebhookEvent>()
            .HasIndex(w => w.OrderId);
        builder.Entity<WebhookEvent>()
            .HasIndex(w => w.ReceivedAt);

        // تخدم طلبات الدفع المعلقة (Cleanup) ولوحة الأدمن.
        builder.Entity<Order>()
            .HasIndex(o => o.PaymobOrderId);
        builder.Entity<Order>()
            .HasIndex(o => new { o.PaymentMethod, o.IsPaid, o.Status, o.CreatedAt });

        // ── Performance Indexes ───────────────────────────────────────────────────
        // Speed up common admin/customer queries.
        // E2: Database Indexes for Orders (Status, UserId, Phone)
        builder.Entity<Order>()
            .HasIndex(o => new { o.Status, o.CreatedAt });
        builder.Entity<Order>()
            .HasIndex(o => new { o.UserId, o.CreatedAt });
        builder.Entity<Order>()
            .HasIndex(o => o.CustomerPhone);
        // E2: Database Indexes for Notifications (UserId, IsRead, CreatedAt)
        builder.Entity<Notification>()
            .HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });
        builder.Entity<Notification>()
            .HasIndex(n => new { n.UserId, n.CreatedAt }).IsDescending(false, true);
        builder.Entity<Discount>()
            .HasIndex(d => new { d.IsActive, d.StartDate, d.EndDate });
        builder.Entity<ProductVariant>()
            .HasIndex(v => new { v.ProductId, v.Stock });
        builder.Entity<Review>()
            .HasIndex(r => new { r.ProductId, r.IsApproved, r.CreatedAt }).IsDescending(false, false, true);

        // P2 (D3/D4) — فهارس تسريع البحث والفلترة على الكتالوج.
        // فهرس على BasePrice لتحسين فلترة السعر (MinPrice/MaxPrice) والفرز.
        builder.Entity<Product>().HasIndex(p => p.BasePrice);
        // فهرس على CachedAverageRating لتحسين فرز top_rated.
        builder.Entity<Product>().HasIndex(p => p.CachedAverageRating);
        // D4 — فهارس على Color/Size للـ ProductVariant (تُستخدمان في الفلترة الجانبية).
        builder.Entity<ProductVariant>().HasIndex(v => v.Color);
        builder.Entity<ProductVariant>().HasIndex(v => v.Size);

        // P4 — فهارس الشحن: العرض النشط مرتّب حسب SortOrder.
        builder.Entity<ShippingZone>().HasIndex(z => new { z.IsActive, z.SortOrder });
        builder.Entity<ShippingMethod>().HasIndex(m => new { m.IsActive, m.SortOrder });

        // Phase 1 — Shipping zone governorates: composite key + one zone per governorate.
        builder.Entity<ShippingZoneGovernorate>()
            .HasKey(g => new { g.ShippingZoneId, g.Governorate });
        builder.Entity<ShippingZoneGovernorate>()
            .HasIndex(g => g.Governorate)
            .IsUnique();
        builder.Entity<ShippingZoneGovernorate>()
            .HasOne(g => g.ShippingZone)
            .WithMany(z => z.Governorates)
            .HasForeignKey(g => g.ShippingZoneId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<ShippingAuditLog>()
            .HasIndex(a => a.CreatedAt);

        // P1 FIX — فهارس مسارات حقيقية كانت تفتقدها:
        // طلبات المندوب: (DeliveryUserId, Status).
        builder.Entity<DeliveryAssignment>().HasIndex(d => new { d.DeliveryUserId, d.Status });
        // الكتالوج: تفعيل/مميز/موسم/الأكثر مبيعًا.
        builder.Entity<Product>().HasIndex(p => new { p.IsActive, p.IsFeatured });
        builder.Entity<Product>().HasIndex(p => new { p.IsActive, p.Season });
        builder.Entity<Product>().HasIndex(p => p.CachedSalesCount);

        // ── Cascade Delete Rules ──────────────────────────────────────────────────
        // P4 — Shipping relationships
        builder.Entity<ShippingMethod>()
            .HasOne(m => m.ShippingZone)
            .WithMany(z => z.Methods)
            .HasForeignKey(m => m.ShippingZoneId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.Entity<OrderItem>()
            .HasOne(oi => oi.Order)
            .WithMany(o => o.Items)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<OrderItem>()
            .HasOne(oi => oi.Product)
            .WithMany()
            .HasForeignKey(oi => oi.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<OrderItem>()
            .HasOne(oi => oi.Variant)
            .WithMany(v => v.OrderItems)
            .HasForeignKey(oi => oi.VariantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<OrderStatusHistory>()
            .HasOne(h => h.Order)
            .WithMany(o => o.StatusHistory)
            .HasForeignKey(h => h.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        // PostgreSQL: avoid multiple cascade paths (Order/User → DeliveryAssignment)
        builder.Entity<DeliveryAssignment>()
            .HasOne(d => d.Order)
            .WithOne(o => o.DeliveryAssignment)
            .HasForeignKey<DeliveryAssignment>(d => d.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        // محاولات الدفع تُحذف مع الطلب (Soft delete مستخدم في التطبيق، لكن Cascade
        // يمنع بقاء صفوف يتيمة لو حدث حذف فعلي في المستقبل).
        builder.Entity<PaymentTransaction>()
            .HasOne(p => p.Order)
            .WithMany(o => o.PaymentTransactions)
            .HasForeignKey(p => p.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Entity<DeliveryAssignment>()
            .HasOne(d => d.DeliveryUser)
            .WithMany()
            .HasForeignKey(d => d.DeliveryUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<OrderStatusHistory>()
            .HasOne(h => h.ChangedByUser)
            .WithMany()
            .HasForeignKey(h => h.ChangedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<Product>()
            .HasOne(p => p.Category)
            .WithMany(c => c.Products)
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<ProductVariant>()
            .HasOne(v => v.Product)
            .WithMany(p => p.Variants)
            .HasForeignKey(v => v.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        // When variant is deleted, don't delete its images — just set VariantId to null
        builder.Entity<ProductImage>()
            .HasOne(pi => pi.Product)
            .WithMany(p => p.Images)
            .HasForeignKey(pi => pi.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<ProductImage>()
            .HasOne(pi => pi.Variant)
            .WithMany(v => v.Images)
            .HasForeignKey(pi => pi.VariantId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Entity<WishlistItem>()
            .HasOne(w => w.Product)
            .WithMany()
            .HasForeignKey(w => w.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Review>()
            .HasOne(r => r.Product)
            .WithMany(p => p.Reviews)
            .HasForeignKey(r => r.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Discount>()
            .HasOne(d => d.Product)
            .WithMany(p => p.Discounts)
            .HasForeignKey(d => d.ProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Discount>()
            .HasOne(d => d.Category)
            .WithMany()
            .HasForeignKey(d => d.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    // Auto-update timestamps on save
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var entries = ChangeTracker.Entries()
            .Where(e => e.Entity is BaseEntity &&
                (e.State == EntityState.Added || e.State == EntityState.Modified));

        foreach (var entry in entries)
        {
            ((BaseEntity)entry.Entity).UpdatedAt = DateTime.UtcNow;
            if (entry.State == EntityState.Added)
                ((BaseEntity)entry.Entity).CreatedAt = DateTime.UtcNow;
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}

