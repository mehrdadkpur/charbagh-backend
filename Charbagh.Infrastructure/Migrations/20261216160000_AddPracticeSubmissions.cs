using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261216160000_AddPracticeSubmissions")]
public partial class AddPracticeSubmissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SubmissionText", table: "PracticeAssignments",
            type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "AttachmentKey", table: "PracticeAssignments",
            type: "nvarchar(200)", maxLength: 200, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "AttachmentOriginalName", table: "PracticeAssignments",
            type: "nvarchar(255)", maxLength: 255, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "AttachmentContentType", table: "PracticeAssignments",
            type: "nvarchar(120)", maxLength: 120, nullable: true);
        migrationBuilder.AddColumn<long>(
            name: "AttachmentSizeBytes", table: "PracticeAssignments",
            type: "bigint", nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "SubmittedAt", table: "PracticeAssignments",
            type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<int>(
            name: "SubmissionStatus", table: "PracticeAssignments",
            type: "int", nullable: false, defaultValue: 1);
        migrationBuilder.AddColumn<string>(
            name: "TeacherFeedback", table: "PracticeAssignments",
            type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<DateTime>(
            name: "ReviewedAt", table: "PracticeAssignments",
            type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<Guid>(
            name: "ReviewedByUserId", table: "PracticeAssignments",
            type: "uniqueidentifier", nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_PracticeAssignments_SubmissionStatus",
            table: "PracticeAssignments",
            column: "SubmissionStatus");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PracticeAssignments_SubmissionStatus",
            table: "PracticeAssignments");

        migrationBuilder.DropColumn(name: "SubmissionText", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "AttachmentKey", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "AttachmentOriginalName", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "AttachmentContentType", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "AttachmentSizeBytes", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "SubmittedAt", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "SubmissionStatus", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "TeacherFeedback", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "ReviewedAt", table: "PracticeAssignments");
        migrationBuilder.DropColumn(name: "ReviewedByUserId", table: "PracticeAssignments");
    }
}
