using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations;

[DbContext(typeof(CharbaghDbContext))]
[Migration("20261224230000_AddLessonContentAttachments")]
public partial class AddLessonContentAttachments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LessonContentAttachments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LessonContentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StorageKey = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                OriginalFileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                UploadedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UploadedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LessonContentAttachments", x => x.Id);
                table.ForeignKey("FK_LessonContentAttachments_LessonContents_LessonContentId",
                    x => x.LessonContentId, "LessonContents", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_LessonContentAttachments_Users_UploadedByUserId",
                    x => x.UploadedByUserId, "Users", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_LessonContentAttachments_StorageKey",
            table: "LessonContentAttachments", column: "StorageKey", unique: true);
        migrationBuilder.CreateIndex(name: "IX_LessonContentAttachments_LessonContentId_UploadedAtUtc",
            table: "LessonContentAttachments", columns: new[] { "LessonContentId", "UploadedAtUtc" });
        migrationBuilder.CreateIndex(name: "IX_LessonContentAttachments_UploadedByUserId",
            table: "LessonContentAttachments", column: "UploadedByUserId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "LessonContentAttachments");
    }
}
