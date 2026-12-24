using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261224220000_AddLessonCardexes")]
public partial class AddLessonCardexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LessonCardexes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LessonSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                CompletedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                SessionFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                InvoiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LessonCardexes", x => x.Id);
                table.ForeignKey("FK_LessonCardexes_Invoices_InvoiceId", x => x.InvoiceId, "Invoices", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_LessonCardexes_LessonSessions_LessonSessionId", x => x.LessonSessionId, "LessonSessions", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_LessonCardexes_Users_CompletedByUserId", x => x.CompletedByUserId, "Users", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "LessonCardexAudits",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LessonCardexId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                PerformedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LessonCardexAudits", x => x.Id);
                table.ForeignKey("FK_LessonCardexAudits_LessonCardexes_LessonCardexId", x => x.LessonCardexId, "LessonCardexes", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_LessonCardexAudits_Users_PerformedByUserId", x => x.PerformedByUserId, "Users", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_LessonCardexes_LessonSessionId", table: "LessonCardexes", column: "LessonSessionId", unique: true);
        migrationBuilder.CreateIndex(name: "IX_LessonCardexes_InvoiceId", table: "LessonCardexes", column: "InvoiceId", unique: true, filter: "[InvoiceId] IS NOT NULL");
        migrationBuilder.CreateIndex(name: "IX_LessonCardexes_CompletedByUserId", table: "LessonCardexes", column: "CompletedByUserId");
        migrationBuilder.CreateIndex(name: "IX_LessonCardexes_Status", table: "LessonCardexes", column: "Status");
        migrationBuilder.CreateIndex(name: "IX_LessonCardexAudits_LessonCardexId_OccurredAtUtc", table: "LessonCardexAudits", columns: new[] { "LessonCardexId", "OccurredAtUtc" });
        migrationBuilder.CreateIndex(name: "IX_LessonCardexAudits_PerformedByUserId", table: "LessonCardexAudits", column: "PerformedByUserId");

        migrationBuilder.Sql("""
            INSERT INTO [LessonCardexes]
                ([Id], [LessonSessionId], [Status], [CompletedAtUtc], [CompletedByUserId], [SessionFee], [InvoiceId], [CreatedAt], [UpdatedAt])
            SELECT NEWID(), [Id], 1, NULL, NULL, NULL, NULL, SYSUTCDATETIME(), NULL
            FROM [LessonSessions] AS sessions
            WHERE NOT EXISTS (
                SELECT 1 FROM [LessonCardexes] AS cardexes
                WHERE cardexes.[LessonSessionId] = sessions.[Id]
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "LessonCardexAudits");
        migrationBuilder.DropTable(name: "LessonCardexes");
    }
}
