using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261130180000_AddSiteAppearance")]
public partial class AddSiteAppearance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SiteAppearance",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                ActivePaletteId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_SiteAppearance", x => x.Id));

        migrationBuilder.InsertData(
            table: "SiteAppearance",
            columns: new[] { "Id", "ActivePaletteId", "UpdatedAtUtc" },
            values: new object[] { 1, "charbagh-classic", new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc) });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "SiteAppearance");
    }
}
