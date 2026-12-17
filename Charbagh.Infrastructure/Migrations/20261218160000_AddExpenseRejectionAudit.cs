using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261218160000_AddExpenseRejectionAudit")]
public partial class AddExpenseRejectionAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "RejectedByUserId", table: "Expenses",
            type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "RejectedAt", table: "Expenses",
            type: "datetime2", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "RejectedByUserId", table: "Expenses");
        migrationBuilder.DropColumn(name: "RejectedAt", table: "Expenses");
    }
}
