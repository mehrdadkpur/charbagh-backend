using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261219020000_AddClassroomToLessonSessions")]
public partial class AddClassroomToLessonSessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "ClassroomId", table: "LessonSessions", type: "uniqueidentifier", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_LessonSessions_ClassroomId", table: "LessonSessions", column: "ClassroomId");
        migrationBuilder.AddForeignKey(name: "FK_LessonSessions_Classrooms_ClassroomId", table: "LessonSessions", column: "ClassroomId", principalTable: "Classrooms", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_LessonSessions_Classrooms_ClassroomId", table: "LessonSessions");
        migrationBuilder.DropIndex(name: "IX_LessonSessions_ClassroomId", table: "LessonSessions");
        migrationBuilder.DropColumn(name: "ClassroomId", table: "LessonSessions");
    }
}
