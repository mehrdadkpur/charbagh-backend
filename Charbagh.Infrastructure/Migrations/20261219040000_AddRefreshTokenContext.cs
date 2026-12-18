using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261219040000_AddRefreshTokenContext")]
public partial class AddRefreshTokenContext : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "BranchId", table: "RefreshTokens", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "UserBranchRoleId", table: "RefreshTokens", type: "uniqueidentifier", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_RefreshTokens_BranchId", table: "RefreshTokens", column: "BranchId");
        migrationBuilder.CreateIndex(name: "IX_RefreshTokens_UserBranchRoleId", table: "RefreshTokens", column: "UserBranchRoleId");
        migrationBuilder.AddForeignKey(name: "FK_RefreshTokens_Branches_BranchId", table: "RefreshTokens", column: "BranchId", principalTable: "Branches", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(name: "FK_RefreshTokens_UserBranchRoles_UserBranchRoleId", table: "RefreshTokens", column: "UserBranchRoleId", principalTable: "UserBranchRoles", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(name: "FK_RefreshTokens_Branches_BranchId", table: "RefreshTokens");
        migrationBuilder.DropForeignKey(name: "FK_RefreshTokens_UserBranchRoles_UserBranchRoleId", table: "RefreshTokens");
        migrationBuilder.DropIndex(name: "IX_RefreshTokens_BranchId", table: "RefreshTokens");
        migrationBuilder.DropIndex(name: "IX_RefreshTokens_UserBranchRoleId", table: "RefreshTokens");
        migrationBuilder.DropColumn(name: "BranchId", table: "RefreshTokens");
        migrationBuilder.DropColumn(name: "UserBranchRoleId", table: "RefreshTokens");
    }
}
