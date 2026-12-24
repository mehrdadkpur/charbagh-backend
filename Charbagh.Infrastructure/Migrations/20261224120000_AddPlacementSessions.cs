using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261224120000_AddPlacementSessions")]
public partial class AddPlacementSessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PlacementSessions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EnrollmentRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClassroomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StartAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                EndAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                AssessedLevel = table.Column<int>(type: "int", nullable: true),
                AssessmentNotes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                ReviewNotes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                ScheduledByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AssessedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlacementSessions", x => x.Id);
                table.ForeignKey("FK_PlacementSessions_Classrooms_ClassroomId", x => x.ClassroomId, "Classrooms", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_PlacementSessions_EnrollmentRequests_EnrollmentRequestId", x => x.EnrollmentRequestId, "EnrollmentRequests", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_PlacementSessions_Teachers_TeacherId", x => x.TeacherId, "Teachers", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_PlacementSessions_ClassroomId_StartAtUtc_EndAtUtc", table: "PlacementSessions", columns: new[] { "ClassroomId", "StartAtUtc", "EndAtUtc" });
        migrationBuilder.CreateIndex(name: "IX_PlacementSessions_EnrollmentRequestId", table: "PlacementSessions", column: "EnrollmentRequestId", unique: true, filter: "[Status] IN (1, 2, 4)");
        migrationBuilder.CreateIndex(name: "IX_PlacementSessions_TeacherId_StartAtUtc_EndAtUtc", table: "PlacementSessions", columns: new[] { "TeacherId", "StartAtUtc", "EndAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "PlacementSessions");
    }
}
