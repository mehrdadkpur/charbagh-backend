using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261214100000_AddPackageSessionCountToLessonAssignments")]
public partial class AddPackageSessionCountToLessonAssignments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "PackageSessionCount",
            table: "LessonAssignments",
            type: "int",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PackageSessionCount",
            table: "LessonAssignments");
    }
}
