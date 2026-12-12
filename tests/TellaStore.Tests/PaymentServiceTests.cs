using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TellaStore.Data;
using TellaStore.Models.Entities;
using TellaStore.Services;
using TellaStore.Services.Interfaces;
using TellaStore.Services.Paymob;
using Xunit;

namespace TellaStore.Tests;

public sealed class PaymentServiceTests
{
    [Fact]
    public async Task SuccessfulCallback_ConfirmsPendingCardOrder_AndMarksItPaid()
    {
        using var db = new TestDatabase();
        int orderId;
        string specialReference;

        await using (var seed = db.CreateContext())
        {
            var (order, transaction) = await SeedCardOrderAsync(seed);
            orderId = order.Id;
            specialReference = transaction.SpecialReference;
        }

        var notifications = new RecordingNotificationService();
        var cache = new RecordingDashboardCache();

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context, notifications, cache);
            var outcome = await service.ProcessPaymobCallbackAsync(
                BuildCallback(specialReference, 25000, "txn-success-1", "paymob-order-1"));

            Assert.Equal(PaymentCallbackOutcome.Processed, outcome);
        }

        await using var verify = db.CreateContext();
        var stored = await verify.Orders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == orderId);

        Assert.True(stored.IsPaid);
        Assert.NotNull(stored.PaidAt);
        Assert.Equal(OrderStatus.Confirmed, stored.Status);
        Assert.Equal("paymob-order-1", stored.PaymobOrderId);

        var transactionRow = Assert.Single(stored.PaymentTransactions);
        Assert.Equal(PaymentTransactionStatus.Paid, transactionRow.Status);
        Assert.Equal("txn-success-1", transactionRow.ProviderTransactionId);
        Assert.Null(transactionRow.FailureReason);

        Assert.Single(verify.WebhookEvents);
        Assert.Contains(verify.OrderStatusHistories,
            h => h.OrderId == orderId && h.NewStatus == OrderStatus.Confirmed);
        Assert.Contains(notifications.Calls, c => c.Contains("payment-confirmed"));
        Assert.True(cache.Invalidated);
    }

    [Fact]
    public async Task DuplicateCallback_IsProcessedOnlyOnce()
    {
        using var db = new TestDatabase();
        string specialReference;

        await using (var seed = db.CreateContext())
        {
            var (_, transaction) = await SeedCardOrderAsync(seed);
            specialReference = transaction.SpecialReference;
        }

        var callback = BuildCallback(specialReference, 25000, "txn-dup-1", "paymob-order-dup");

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            Assert.Equal(PaymentCallbackOutcome.Processed,
                await service.ProcessPaymobCallbackAsync(callback));
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            Assert.Equal(PaymentCallbackOutcome.Duplicate,
                await service.ProcessPaymobCallbackAsync(callback));
        }

        await using var verify = db.CreateContext();
        Assert.Single(verify.WebhookEvents);
        Assert.Single(verify.OrderStatusHistories.Where(h => h.NewStatus == OrderStatus.Confirmed));
    }

    [Fact]
    public async Task AmountMismatch_DoesNotMarkOrderPaid()
    {
        using var db = new TestDatabase();
        int orderId;
        string specialReference;

        await using (var seed = db.CreateContext())
        {
            var (order, transaction) = await SeedCardOrderAsync(seed);
            orderId = order.Id;
            specialReference = transaction.SpecialReference;
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            var outcome = await service.ProcessPaymobCallbackAsync(
                BuildCallback(specialReference, 100, "txn-mismatch-1", "paymob-order-mismatch"));

            Assert.Equal(PaymentCallbackOutcome.AmountMismatch, outcome);
        }

        await using var verify = db.CreateContext();
        var stored = await verify.Orders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == orderId);

        Assert.False(stored.IsPaid);
        Assert.Null(stored.PaidAt);
        Assert.Equal(OrderStatus.Pending, stored.Status);
        Assert.Equal(PaymentTransactionStatus.Failed, stored.PaymentTransactions.Single().Status);
    }

    [Fact]
    public async Task CurrencyMismatch_DoesNotMarkOrderPaid()
    {
        using var db = new TestDatabase();
        int orderId;
        string specialReference;

        await using (var seed = db.CreateContext())
        {
            var (order, transaction) = await SeedCardOrderAsync(seed);
            orderId = order.Id;
            specialReference = transaction.SpecialReference;
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            var outcome = await service.ProcessPaymobCallbackAsync(
                BuildCallback(specialReference, 25000, "txn-currency-1", "paymob-order-currency", "USD"));

            Assert.Equal(PaymentCallbackOutcome.CurrencyMismatch, outcome);
        }

        await using var verify = db.CreateContext();
        var stored = await verify.Orders.SingleAsync(o => o.Id == orderId);
        Assert.False(stored.IsPaid);
        Assert.Equal(OrderStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task FailedPayment_DoesNotConfirmOrder()
    {
        using var db = new TestDatabase();
        int orderId;
        string specialReference;

        await using (var seed = db.CreateContext())
        {
            var (order, transaction) = await SeedCardOrderAsync(seed);
            orderId = order.Id;
            specialReference = transaction.SpecialReference;
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            var outcome = await service.ProcessPaymobCallbackAsync(
                BuildCallback(specialReference, 25000, "txn-failed-1", "paymob-order-failed", success: false));

            Assert.Equal(PaymentCallbackOutcome.PaymentFailed, outcome);
        }

        await using var verify = db.CreateContext();
        var stored = await verify.Orders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == orderId);

        Assert.False(stored.IsPaid);
        Assert.Equal(OrderStatus.Pending, stored.Status);
        Assert.Equal(PaymentTransactionStatus.Failed, stored.PaymentTransactions.Single().Status);
        Assert.Equal("declined", stored.PaymentTransactions.Single().FailureReason);
    }

    [Fact]
    public async Task PendingCallback_DoesNotConfirmOrder()
    {
        using var db = new TestDatabase();
        int orderId;
        string specialReference;

        await using (var seed = db.CreateContext())
        {
            var (order, transaction) = await SeedCardOrderAsync(seed);
            orderId = order.Id;
            specialReference = transaction.SpecialReference;
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            var outcome = await service.ProcessPaymobCallbackAsync(
                BuildCallback(specialReference, 25000, "txn-pending-1", "paymob-order-pending",
                    success: false, pending: true));

            Assert.Equal(PaymentCallbackOutcome.Processed, outcome);
        }

        await using var verify = db.CreateContext();
        var stored = await verify.Orders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == orderId);

        Assert.False(stored.IsPaid);
        Assert.Equal(OrderStatus.Pending, stored.Status);
        Assert.Equal(PaymentTransactionStatus.Pending, stored.PaymentTransactions.Single().Status);
    }

    [Fact]
    public async Task PaidAfterCancellation_KeepsCancelledStatus_ButMarksPaidAndNotifiesAdmins()
    {
        using var db = new TestDatabase();
        int orderId;
        string specialReference;

        await using (var seed = db.CreateContext())
        {
            var (order, transaction) = await SeedCardOrderAsync(seed, status: OrderStatus.Cancelled);
            orderId = order.Id;
            specialReference = transaction.SpecialReference;
        }

        var notifications = new RecordingNotificationService();

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context, notifications);
            var outcome = await service.ProcessPaymobCallbackAsync(
                BuildCallback(specialReference, 25000, "txn-late-1", "paymob-order-late"));

            Assert.Equal(PaymentCallbackOutcome.PaidAfterCancellation, outcome);
        }

        await using var verify = db.CreateContext();
        var stored = await verify.Orders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == orderId);

        Assert.Equal(OrderStatus.Cancelled, stored.Status);
        Assert.True(stored.IsPaid);
        Assert.Equal(PaymentTransactionStatus.Paid, stored.PaymentTransactions.Single().Status);
        Assert.Contains(verify.OrderStatusHistories,
            h => h.OrderId == orderId && h.Notes!.Contains("استرداد"));
        Assert.Contains(notifications.Calls, c => c.Contains("paid-after-cancellation"));
    }

    [Fact]
    public async Task CancelUnpaidCardOrder_RestocksItemsAndReleasesCoupon()
    {
        using var db = new TestDatabase();
        int orderId;
        int variantId;

        await using (var seed = db.CreateContext())
        {
            var user = NewUser();
            seed.Users.Add(user);

            var category = new Category
            {
                Name = "Test Category",
                Slug = "test-category",
                IsActive = true
            };
            seed.Categories.Add(category);
            await seed.SaveChangesAsync();

            var product = new Product
            {
                Name = "Test Product",
                Slug = "test-product",
                Description = "Test",
                BasePrice = 100,
                CategoryId = category.Id,
                IsActive = true
            };
            seed.Products.Add(product);
            await seed.SaveChangesAsync();

            var variant = new ProductVariant
            {
                ProductId = product.Id,
                Color = "Black",
                Size = "M",
                Stock = 5,
                SKU = "SKU-TEST-1"
            };
            seed.ProductVariants.Add(variant);
            await seed.SaveChangesAsync();

            var discount = new Discount
            {
                Name = "Test Coupon",
                Code = "TELLA10",
                Target = DiscountTarget.AllStore,
                Type = DiscountType.Percentage,
                Value = 10,
                StartDate = DateTime.UtcNow.AddDays(-1),
                EndDate = DateTime.UtcNow.AddDays(1),
                UsageCount = 3,
                MaxUsageCount = 10
            };
            seed.Discounts.Add(discount);

            var transaction = new PaymentTransaction
            {
                SpecialReference = $"TELLA-TEST-{Guid.NewGuid():N}",
                IntentionId = $"intent-{Guid.NewGuid():N}",
                Amount = 250,
                Currency = "EGP",
                Status = PaymentTransactionStatus.Pending
            };

            var order = new Order
            {
                UserId = user.Id,
                ShippingStreet = "1 Test St",
                ShippingCity = "Cairo",
                ShippingGovernorate = "Cairo",
                SubTotal = 250,
                Total = 250,
                Status = OrderStatus.Pending,
                PaymentMethod = PaymentMethod.Card,
                IsPaid = false,
                CouponCode = "tella10",
                Items =
                {
                    new OrderItem
                    {
                        ProductId = product.Id,
                        VariantId = variant.Id,
                        ProductName = product.Name,
                        Color = "Black",
                        Size = "M",
                        UnitPrice = 125,
                        Quantity = 2
                    }
                },
                PaymentTransactions = { transaction }
            };

            seed.Orders.Add(order);
            await seed.SaveChangesAsync();

            orderId = order.Id;
            variantId = variant.Id;
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            var cancelled = await service.CancelUnpaidCardOrderAsync(
                orderId, "اختبار الإلغاء التلقائي", notifyCustomer: true);

            Assert.True(cancelled);
        }

        await using var verify = db.CreateContext();
        var storedOrder = await verify.Orders.Include(o => o.PaymentTransactions)
            .SingleAsync(o => o.Id == orderId);
        var storedVariant = await verify.ProductVariants.SingleAsync(v => v.Id == variantId);
        var storedDiscount = await verify.Discounts.SingleAsync(d => d.Code == "TELLA10");

        Assert.Equal(OrderStatus.Cancelled, storedOrder.Status);
        Assert.Equal(7, storedVariant.Stock);
        Assert.Equal(2, storedDiscount.UsageCount);
        Assert.Equal(PaymentTransactionStatus.Cancelled,
            storedOrder.PaymentTransactions.Single().Status);
    }

    [Fact]
    public async Task CancelUnpaidCardOrder_RefusesPaidOrCodOrders()
    {
        using var db = new TestDatabase();
        int paidCardOrderId;
        int codOrderId;

        await using (var seed = db.CreateContext())
        {
            var (paidOrder, _) = await SeedCardOrderAsync(seed, isPaid: true);
            paidCardOrderId = paidOrder.Id;

            var (codOrder, _) = await SeedCardOrderAsync(seed, card: false);
            codOrderId = codOrder.Id;
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);

            Assert.False(await service.CancelUnpaidCardOrderAsync(
                paidCardOrderId, "no", notifyCustomer: false));
            Assert.False(await service.CancelUnpaidCardOrderAsync(
                codOrderId, "no", notifyCustomer: false));
        }

        await using var verify = db.CreateContext();
        Assert.Equal(OrderStatus.Pending,
            (await verify.Orders.SingleAsync(o => o.Id == paidCardOrderId)).Status);
        Assert.Equal(OrderStatus.Pending,
            (await verify.Orders.SingleAsync(o => o.Id == codOrderId)).Status);
    }

    [Fact]
    public async Task CancelAbandonedCardOrders_OnlyCancelsOldUnpaidPendingCardOrders()
    {
        using var db = new TestDatabase();
        int oldCardOrderId;
        int recentCardOrderId;
        int oldCodOrderId;

        await using (var seed = db.CreateContext())
        {
            var (oldCard, _) = await SeedCardOrderAsync(seed);
            var (recentCard, _) = await SeedCardOrderAsync(seed);
            var (oldCod, _) = await SeedCardOrderAsync(seed, card: false);

            oldCardOrderId = oldCard.Id;
            recentCardOrderId = recentCard.Id;
            oldCodOrderId = oldCod.Id;

            var oldTimestamp = DateTime.UtcNow.AddHours(-2);
            await seed.Orders
                .Where(o => o.Id == oldCardOrderId || o.Id == oldCodOrderId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, oldTimestamp));
        }

        await using (var context = db.CreateContext())
        {
            var service = CreateService(context);
            var cancelled = await service.CancelAbandonedCardOrdersAsync(
                DateTime.UtcNow.AddHours(-1));

            Assert.Equal(1, cancelled);
        }

        await using var verify = db.CreateContext();
        Assert.Equal(OrderStatus.Cancelled,
            (await verify.Orders.SingleAsync(o => o.Id == oldCardOrderId)).Status);
        Assert.Equal(OrderStatus.Pending,
            (await verify.Orders.SingleAsync(o => o.Id == recentCardOrderId)).Status);
        Assert.Equal(OrderStatus.Pending,
            (await verify.Orders.SingleAsync(o => o.Id == oldCodOrderId)).Status);
    }

    private static PaymentService CreateService(
        ApplicationDbContext context,
        INotificationService? notifications = null,
        IDashboardCacheService? cache = null)
        => new(
            context,
            notifications ?? new RecordingNotificationService(),
            cache ?? new RecordingDashboardCache(),
            NullLogger<PaymentService>.Instance);

    private static PaymobCallbackData BuildCallback(
        string specialReference,
        long amountCents,
        string transactionId,
        string paymobOrderId,
        string currency = "EGP",
        bool success = true,
        bool pending = false)
        => new(
            TransactionId: transactionId,
            PaymobOrderId: paymobOrderId,
            MerchantOrderId: specialReference,
            AmountCents: amountCents,
            Currency: currency,
            Success: success,
            Pending: pending,
            FailureReason: success ? null : "declined",
            MaskedPan: "2346",
            SourceType: "card",
            SourceSubType: "MasterCard");

    private static async Task<(Order Order, PaymentTransaction Transaction)> SeedCardOrderAsync(
        ApplicationDbContext context,
        OrderStatus status = OrderStatus.Pending,
        bool isPaid = false,
        bool card = true,
        decimal total = 250)
    {
        var user = NewUser();
        context.Users.Add(user);

        var transaction = new PaymentTransaction
        {
            SpecialReference = $"TELLA-TEST-{Guid.NewGuid():N}",
            IntentionId = $"intent-{Guid.NewGuid():N}",
            Amount = total,
            Currency = "EGP",
            Status = PaymentTransactionStatus.Pending
        };

        var order = new Order
        {
            UserId = user.Id,
            ShippingStreet = "1 Test St",
            ShippingCity = "Cairo",
            ShippingGovernorate = "Cairo",
            SubTotal = total,
            Total = total,
            Status = status,
            PaymentMethod = card ? PaymentMethod.Card : PaymentMethod.CashOnDelivery,
            IsPaid = isPaid,
            PaymentTransactions = { transaction }
        };

        context.Orders.Add(order);
        await context.SaveChangesAsync();

        return (order, transaction);
    }

    private static ApplicationUser NewUser() => new()
    {
        Id = Guid.NewGuid().ToString(),
        UserName = $"user-{Guid.NewGuid():N}@test.local",
        Email = $"user-{Guid.NewGuid():N}@test.local",
        FirstName = "Test",
        LastName = "User",
        EmailConfirmed = true
    };

    private sealed class TestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly DbContextOptions<ApplicationDbContext> _options;

        public TestDatabase()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            _options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(_connection)
                .Options;

            using var context = new ApplicationDbContext(_options);
            context.Database.EnsureCreated();
        }

        public ApplicationDbContext CreateContext() => new(_options);

        public void Dispose() => _connection.Dispose();
    }

    private sealed class RecordingDashboardCache : IDashboardCacheService
    {
        public bool Invalidated { get; private set; }

        public Task<TellaStore.Models.ViewModels.Admin.DashboardViewModel?> GetCachedDashboardDataAsync()
            => Task.FromResult<TellaStore.Models.ViewModels.Admin.DashboardViewModel?>(null);

        public Task<TellaStore.Models.ViewModels.Admin.DashboardViewModel> GetDashboardDataAsync(
            Func<Task<TellaStore.Models.ViewModels.Admin.DashboardViewModel>> dataFetcher)
            => dataFetcher();

        public Task InvalidateDashboardCacheAsync()
        {
            Invalidated = true;
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingNotificationService : INotificationService
    {
        public List<string> Calls { get; } = new();

        public Task CreateNotificationAsync(string userId, string title, string message,
            NotificationType type, string? link = null)
        {
            Calls.Add($"create:{type}:{message}");
            return Task.CompletedTask;
        }

        public Task<List<Notification>> GetUserNotificationsAsync(string userId, int count = 10)
            => Task.FromResult(new List<Notification>());

        public Task<int> GetUnreadCountAsync(string userId) => Task.FromResult(0);

        public Task MarkAsReadAsync(int notificationId, string userId) => Task.CompletedTask;

        public Task MarkAllAsReadAsync(string userId) => Task.CompletedTask;

        public Task NotifyAdminNewOrderAsync(int orderId, string customerName)
        {
            Calls.Add($"admin-new-order:{orderId}");
            return Task.CompletedTask;
        }

        public Task NotifyAdminLowStockAsync(int productId, string productName, int stock)
        {
            Calls.Add($"admin-low-stock:{productId}");
            return Task.CompletedTask;
        }

        public Task NotifyCustomerPaymentConfirmedAsync(string userId, int orderId)
        {
            Calls.Add($"payment-confirmed:{orderId}");
            return Task.CompletedTask;
        }

        public Task NotifyAdminsPaymentAfterCancellationAsync(int orderId, decimal amount)
        {
            Calls.Add($"paid-after-cancellation:{orderId}:{amount}");
            return Task.CompletedTask;
        }

        public Task NotifyAdminPaymentFailedAsync(int orderId, string reason)
        {
            Calls.Add($"payment-failed:{orderId}:{reason}");
            return Task.CompletedTask;
        }

        public Task NotifyCustomerOrderAutoCancelledAsync(string userId, int orderId, string reason)
        {
            Calls.Add($"auto-cancelled:{orderId}");
            return Task.CompletedTask;
        }
    }
}
