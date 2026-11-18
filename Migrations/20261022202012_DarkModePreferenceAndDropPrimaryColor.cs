using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TellaStore.Migrations
{
    /// <inheritdoc />
    public partial class DarkModePreferenceAndDropPrimaryColor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DarkModePreference",
                table: "SiteAppearanceSettings",
                type: "nvarchar(8)",
                maxLength: 8,
                nullable: false,
                defaultValue: "light");

            migrationBuilder.Sql(
                "UPDATE [SiteAppearanceSettings] SET [DarkModePreference] = CASE WHEN [IsDarkMode] = 1 THEN 'dark' ELSE 'light' END;");

            migrationBuilder.DropColumn(
                name: "IsDarkMode",
                table: "SiteAppearanceSettings");

            migrationBuilder.DropColumn(
                name: "PrimaryColor",
                table: "SiteAppearanceSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDarkMode",
                table: "SiteAppearanceSettings",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(
                "UPDATE [SiteAppearanceSettings] SET [IsDarkMode] = CASE WHEN [DarkModePreference] = 'dark' THEN 1 ELSE 0 END;");

            migrationBuilder.DropColumn(
                name: "DarkModePreference",
                table: "SiteAppearanceSettings");

            migrationBuilder.AddColumn<string>(
                name: "PrimaryColor",
                table: "SiteAppearanceSettings",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");
        }
    }
}
