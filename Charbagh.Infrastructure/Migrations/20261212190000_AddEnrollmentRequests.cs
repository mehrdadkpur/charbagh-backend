using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261212190000_AddEnrollmentRequests")]
public partial class AddEnrollmentRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "EnrollmentRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InstrumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TeacherId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ExperienceLevel = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                PreferredSchedule = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewNotes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EnrollmentRequests", x => x.Id);
                table.ForeignKey("FK_EnrollmentRequests_Students_StudentId", x => x.StudentId, "Students", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_EnrollmentRequests_Instruments_InstrumentId", x => x.InstrumentId, "Instruments", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_EnrollmentRequests_Teachers_TeacherId", x => x.TeacherId, "Teachers", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_EnrollmentRequests_StudentId_InstrumentId",
            "EnrollmentRequests", new[] { "StudentId", "InstrumentId" }, unique: true,
            filter: "[Status] IN (1, 2, 3)");
        migrationBuilder.CreateIndex("IX_EnrollmentRequests_InstrumentId", "EnrollmentRequests", "InstrumentId");
        migrationBuilder.CreateIndex("IX_EnrollmentRequests_TeacherId", "EnrollmentRequests", "TeacherId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("EnrollmentRequests");
    }
}
