using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261218150000_AddExpenseBudgetsAndRecurrences")]
public partial class AddExpenseBudgetsAndRecurrences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ExpenseBudgets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Category = table.Column<int>(type: "int", nullable: false),
                Year = table.Column<int>(type: "int", nullable: false),
                Month = table.Column<int>(type: "int", nullable: false),
                LimitAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExpenseBudgets", x => x.Id);
                table.ForeignKey("FK_ExpenseBudgets_Branches_BranchId", x => x.BranchId,
                    "Branches", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "ExpenseRecurrences",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Category = table.Column<int>(type: "int", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Frequency = table.Column<int>(type: "int", nullable: false),
                NextDueDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                EndDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LastGeneratedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ExpenseRecurrences", x => x.Id);
                table.ForeignKey("FK_ExpenseRecurrences_Branches_BranchId", x => x.BranchId,
                    "Branches", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddColumn<Guid>(
            name: "RecurrenceId", table: "Expenses", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "RecurrencePeriodKey", table: "Expenses", type: "nvarchar(20)", maxLength: 20, nullable: true);

        migrationBuilder.CreateIndex("IX_ExpenseBudgets_BranchId_Category_Year_Month",
            "ExpenseBudgets", new[] { "BranchId", "Category", "Year", "Month" }, unique: true);
        migrationBuilder.CreateIndex("IX_ExpenseRecurrences_BranchId_IsActive_NextDueDate",
            "ExpenseRecurrences", new[] { "BranchId", "IsActive", "NextDueDate" });
        migrationBuilder.CreateIndex("IX_Expenses_RecurrenceId_RecurrencePeriodKey",
            "Expenses", new[] { "RecurrenceId", "RecurrencePeriodKey" }, unique: true,
            filter: "[RecurrenceId] IS NOT NULL AND [RecurrencePeriodKey] IS NOT NULL");

        migrationBuilder.AddForeignKey(
            name: "FK_Expenses_ExpenseRecurrences_RecurrenceId",
            table: "Expenses", column: "RecurrenceId",
            principalTable: "ExpenseRecurrences", principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey("FK_Expenses_ExpenseRecurrences_RecurrenceId", "Expenses");
        migrationBuilder.DropIndex("IX_Expenses_RecurrenceId_RecurrencePeriodKey", "Expenses");
        migrationBuilder.DropColumn("RecurrenceId", "Expenses");
        migrationBuilder.DropColumn("RecurrencePeriodKey", "Expenses");
        migrationBuilder.DropTable("ExpenseBudgets");
        migrationBuilder.DropTable("ExpenseRecurrences");
    }
}
