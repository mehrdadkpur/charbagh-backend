using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261218230000_AddVerifiedGuardianConsentToUsers")]
public partial class AddVerifiedGuardianConsentToUsers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "GuardianFirstName", table: "Users", type: "nvarchar(100)", maxLength: 100, nullable: true);
        migrationBuilder.AddColumn<string>(name: "GuardianLastName", table: "Users", type: "nvarchar(100)", maxLength: 100, nullable: true);
        migrationBuilder.AddColumn<string>(name: "GuardianMobile", table: "Users", type: "nvarchar(20)", maxLength: 20, nullable: true);
        migrationBuilder.AddColumn<int>(name: "GuardianGender", table: "Users", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "GuardianRelationship", table: "Users", type: "int", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "GuardianMobileVerifiedAt", table: "Users", type: "datetime2", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "GuardianFirstName", table: "Users");
        migrationBuilder.DropColumn(name: "GuardianLastName", table: "Users");
        migrationBuilder.DropColumn(name: "GuardianMobile", table: "Users");
        migrationBuilder.DropColumn(name: "GuardianGender", table: "Users");
        migrationBuilder.DropColumn(name: "GuardianRelationship", table: "Users");
        migrationBuilder.DropColumn(name: "GuardianMobileVerifiedAt", table: "Users");
    }
}
