using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261219010000_AddTeacherAvailabilitySlots")]
public partial class AddTeacherAvailabilitySlots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TeacherAvailabilitySlots",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClassroomId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StartAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                EndAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                IsBooked = table.Column<bool>(type: "bit", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                LessonAssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                LessonSessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TeacherAvailabilitySlots", x => x.Id);
                table.ForeignKey("FK_TeacherAvailabilitySlots_Branches_BranchId", x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_TeacherAvailabilitySlots_Classrooms_ClassroomId", x => x.ClassroomId, "Classrooms", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_TeacherAvailabilitySlots_LessonAssignments_LessonAssignmentId", x => x.LessonAssignmentId, "LessonAssignments", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_TeacherAvailabilitySlots_LessonSessions_LessonSessionId", x => x.LessonSessionId, "LessonSessions", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_TeacherAvailabilitySlots_Teachers_TeacherId", x => x.TeacherId, "Teachers", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_TeacherAvailabilitySlots_BranchId", table: "TeacherAvailabilitySlots", column: "BranchId");
        migrationBuilder.CreateIndex(name: "IX_TeacherAvailabilitySlots_ClassroomId_StartAtUtc_EndAtUtc", table: "TeacherAvailabilitySlots", columns: new[] { "ClassroomId", "StartAtUtc", "EndAtUtc" }, unique: true, filter: "[IsActive] = 1");
        migrationBuilder.CreateIndex(name: "IX_TeacherAvailabilitySlots_LessonAssignmentId", table: "TeacherAvailabilitySlots", column: "LessonAssignmentId");
        migrationBuilder.CreateIndex(name: "IX_TeacherAvailabilitySlots_LessonSessionId", table: "TeacherAvailabilitySlots", column: "LessonSessionId", unique: true, filter: "[LessonSessionId] IS NOT NULL");
        migrationBuilder.CreateIndex(name: "IX_TeacherAvailabilitySlots_TeacherId_StartAtUtc_EndAtUtc", table: "TeacherAvailabilitySlots", columns: new[] { "TeacherId", "StartAtUtc", "EndAtUtc" }, unique: true, filter: "[IsActive] = 1");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "TeacherAvailabilitySlots");
    }
}
