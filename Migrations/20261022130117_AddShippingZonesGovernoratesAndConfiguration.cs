using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TellaStore.Migrations
{
    /// <inheritdoc />
    public partial class AddShippingZonesGovernoratesAndConfiguration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "EstimatedDaysMax",
                table: "ShippingZones",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EstimatedDaysMin",
                table: "ShippingZones",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShippingAuditLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EntityType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<int>(type: "int", nullable: true),
                    Action = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    OldValuesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    NewValuesJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AdminUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingAuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShippingConfigurations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    DefaultCost = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    FreeShippingThreshold = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DefaultMethodName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DefaultEstimatedDaysMin = table.Column<int>(type: "int", nullable: false),
                    DefaultEstimatedDaysMax = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingConfigurations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ShippingZoneGovernorates",
                columns: table => new
                {
                    ShippingZoneId = table.Column<int>(type: "int", nullable: false),
                    Governorate = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingZoneGovernorates", x => new { x.ShippingZoneId, x.Governorate });
                    table.ForeignKey(
                        name: "FK_ShippingZoneGovernorates_ShippingZones_ShippingZoneId",
                        column: x => x.ShippingZoneId,
                        principalTable: "ShippingZones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShippingAuditLogs_CreatedAt",
                table: "ShippingAuditLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingConfigurations_UpdatedAt",
                table: "ShippingConfigurations",
                column: "UpdatedAt");

            // Phase 1 — نقل المحافظات القديمة (عمود نصي) إلى الجدول الجديد قبل حذف العمود.
            // ROW_NUMBER يضمن عدم تكرار المحافظة عبر أكثر من منطقة (الفهرس الفريد).
            migrationBuilder.Sql(@"
                ;WITH [RawGovernorates] AS
                (
                    SELECT z.[Id] AS [ShippingZoneId],
                           LTRIM(RTRIM(s.[value])) AS [Governorate]
                    FROM [ShippingZones] AS z
                    CROSS APPLY STRING_SPLIT(z.[Governorates], N',') AS s
                    WHERE LTRIM(RTRIM(s.[value])) <> N''
                ),
                [UniqueGovernorates] AS
                (
                    SELECT [ShippingZoneId], [Governorate],
                           ROW_NUMBER() OVER (PARTITION BY [Governorate] ORDER BY [ShippingZoneId]) AS [rn]
                    FROM [RawGovernorates]
                )
                INSERT INTO [ShippingZoneGovernorates] ([ShippingZoneId], [Governorate])
                SELECT [ShippingZoneId], [Governorate]
                FROM [UniqueGovernorates]
                WHERE [rn] = 1;");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingZoneGovernorates_Governorate",
                table: "ShippingZoneGovernorates",
                column: "Governorate",
                unique: true);

            migrationBuilder.DropColumn(
                name: "ExtraCost",
                table: "ShippingZones");

            migrationBuilder.DropColumn(
                name: "Governorates",
                table: "ShippingZones");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ExtraCost",
                table: "ShippingZones",
                type: "decimal(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Governorates",
                table: "ShippingZones",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            // إعادة المحافظات إلى العمود النصي قبل إسقاط الجدول.
            migrationBuilder.Sql(@"
                UPDATE z
                SET z.[Governorates] = STUFF((
                    SELECT N',' + g.[Governorate]
                    FROM [ShippingZoneGovernorates] AS g
                    WHERE g.[ShippingZoneId] = z.[Id]
                    ORDER BY g.[Governorate]
                    FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 1, N'')
                FROM [ShippingZones] AS z;");

            migrationBuilder.DropTable(
                name: "ShippingAuditLogs");

            migrationBuilder.DropTable(
                name: "ShippingConfigurations");

            migrationBuilder.DropTable(
                name: "ShippingZoneGovernorates");

            migrationBuilder.DropColumn(
                name: "EstimatedDaysMax",
                table: "ShippingZones");

            migrationBuilder.DropColumn(
                name: "EstimatedDaysMin",
                table: "ShippingZones");
        }
    }
}
