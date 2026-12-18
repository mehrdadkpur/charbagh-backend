using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261219030000_AddEnrollmentVisitAndIntake")]
public partial class AddEnrollmentVisitAndIntake : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(name: "VisitStartAtUtc", table: "EnrollmentRequests", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "VisitEndAtUtc", table: "EnrollmentRequests", type: "datetime2", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "VisitClassroomId", table: "EnrollmentRequests", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "IntakeCompletedAt", table: "EnrollmentRequests", type: "datetime2", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_EnrollmentRequests_VisitClassroomId", table: "EnrollmentRequests", column: "VisitClassroomId");
        migrationBuilder.AddForeignKey(name: "FK_EnrollmentRequests_Classrooms_VisitClassroomId", table: "EnrollmentRequests", column: "VisitClassroomId", principalTable: "Classrooms", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_EnrollmentRequests_Classrooms_VisitClassroomId", table: "EnrollmentRequests");
        migrationBuilder.DropIndex(name: "IX_EnrollmentRequests_VisitClassroomId", table: "EnrollmentRequests");
        migrationBuilder.DropColumn(name: "VisitStartAtUtc", table: "EnrollmentRequests");
        migrationBuilder.DropColumn(name: "VisitEndAtUtc", table: "EnrollmentRequests");
        migrationBuilder.DropColumn(name: "VisitClassroomId", table: "EnrollmentRequests");
        migrationBuilder.DropColumn(name: "IntakeCompletedAt", table: "EnrollmentRequests");
    }
}
