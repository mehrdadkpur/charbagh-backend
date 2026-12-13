using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261213100000_LinkEnrollmentRequestsToLessonAssignments")]
public partial class LinkEnrollmentRequestsToLessonAssignments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "LessonAssignmentId",
            table: "EnrollmentRequests",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_EnrollmentRequests_LessonAssignmentId",
            table: "EnrollmentRequests",
            column: "LessonAssignmentId",
            unique: true,
            filter: "[LessonAssignmentId] IS NOT NULL");

        migrationBuilder.AddForeignKey(
            name: "FK_EnrollmentRequests_LessonAssignments_LessonAssignmentId",
            table: "EnrollmentRequests",
            column: "LessonAssignmentId",
            principalTable: "LessonAssignments",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_EnrollmentRequests_LessonAssignments_LessonAssignmentId",
            table: "EnrollmentRequests");

        migrationBuilder.DropIndex(
            name: "IX_EnrollmentRequests_LessonAssignmentId",
            table: "EnrollmentRequests");

        migrationBuilder.DropColumn(
            name: "LessonAssignmentId",
            table: "EnrollmentRequests");
    }
}
