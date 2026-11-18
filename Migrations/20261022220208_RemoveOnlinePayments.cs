using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TellaStore.Migrations
{
    /// <inheritdoc />
    public partial class RemoveOnlinePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // قبل حذف بيانات الدفع: ألغِ طلبات الكارت المعلّقة غير المدفوعة
            // وأعِد المخزون واستهلاك الكوبون الخاص بها.
            migrationBuilder.Sql(@"
UPDATE pv
SET pv.Stock = pv.Stock + reserved.Quantity
FROM ProductVariants AS pv
INNER JOIN (
    SELECT oi.VariantId, SUM(oi.Quantity) AS Quantity
    FROM OrderItems AS oi
    INNER JOIN Orders AS o ON o.Id = oi.OrderId
    WHERE o.PaymentMethod = 1 AND o.IsPaid = 0 AND o.Status = 0
    GROUP BY oi.VariantId
) AS reserved ON reserved.VariantId = pv.Id;

UPDATE d
SET d.UsageCount = CASE WHEN d.UsageCount >= c.UsageCount THEN d.UsageCount - c.UsageCount ELSE 0 END
FROM Discounts AS d
INNER JOIN (
    SELECT UPPER(LTRIM(RTRIM(o.CouponCode))) AS Code, COUNT(*) AS UsageCount
    FROM Orders AS o
    WHERE o.PaymentMethod = 1 AND o.IsPaid = 0 AND o.Status = 0
      AND o.CouponCode IS NOT NULL AND o.CouponDiscountAmount > 0
    GROUP BY UPPER(LTRIM(RTRIM(o.CouponCode)))
) AS c ON d.Code = c.Code
WHERE d.IsDeleted = 0;

INSERT INTO OrderStatusHistories (OrderId, OldStatus, NewStatus, Notes, ChangedByUserId, CreatedAt, UpdatedAt, IsDeleted)
SELECT o.Id, 0, 5, N'إلغاء تلقائي: تمت إزالة الدفع الإلكتروني، وتمت استعادة المخزون.', NULL, SYSUTCDATETIME(), SYSUTCDATETIME(), 0
FROM Orders AS o
WHERE o.PaymentMethod = 1 AND o.IsPaid = 0 AND o.Status = 0;

UPDATE Orders
SET Status = 5, UpdatedAt = SYSUTCDATETIME()
WHERE PaymentMethod = 1 AND IsPaid = 0 AND Status = 0;
");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PaymentMethod_IsPaid_Status_CreatedAt",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_PaymobOrderId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "IsPaid",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymobOrderId",
                table: "Orders");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPaid",
                table: "Orders",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PaymentMethod",
                table: "Orders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "PaymobOrderId",
                table: "Orders",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PaymentMethod_IsPaid_Status_CreatedAt",
                table: "Orders",
                columns: new[] { "PaymentMethod", "IsPaid", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PaymobOrderId",
                table: "Orders",
                column: "PaymobOrderId");
        }
    }
}
