using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261218190000_KeepRevisionEnrollmentRequestsActive")]
public partial class KeepRevisionEnrollmentRequestsActive : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_EnrollmentRequests_StudentId_InstrumentId",
            table: "EnrollmentRequests");

        migrationBuilder.CreateIndex(
            name: "IX_EnrollmentRequests_StudentId_InstrumentId",
            table: "EnrollmentRequests",
            columns: new[] { "StudentId", "InstrumentId" },
            unique: true,
            filter: "[Status] IN (1, 2, 3, 5)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_EnrollmentRequests_StudentId_InstrumentId",
            table: "EnrollmentRequests");

        migrationBuilder.CreateIndex(
            name: "IX_EnrollmentRequests_StudentId_InstrumentId",
            table: "EnrollmentRequests",
            columns: new[] { "StudentId", "InstrumentId" },
            unique: true,
            filter: "[Status] IN (1, 2, 3)");
    }
}
