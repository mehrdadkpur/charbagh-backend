using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Charbagh.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConfigureDecimalPrecision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LessonAssignments_Books_BookId1",
                table: "LessonAssignments");

            migrationBuilder.DropForeignKey(
                name: "FK_TeacherInstruments_Instruments_InstrumentId1",
                table: "TeacherInstruments");

            migrationBuilder.DropIndex(
                name: "IX_TeacherInstruments_InstrumentId1",
                table: "TeacherInstruments");

            migrationBuilder.DropIndex(
                name: "IX_LessonAssignments_BookId1",
                table: "LessonAssignments");

            migrationBuilder.DropColumn(
                name: "InstrumentId1",
                table: "TeacherInstruments");

            migrationBuilder.DropColumn(
                name: "BookId1",
                table: "LessonAssignments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "InstrumentId1",
                table: "TeacherInstruments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BookId1",
                table: "LessonAssignments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeacherInstruments_InstrumentId1",
                table: "TeacherInstruments",
                column: "InstrumentId1");

            migrationBuilder.CreateIndex(
                name: "IX_LessonAssignments_BookId1",
                table: "LessonAssignments",
                column: "BookId1");

            migrationBuilder.AddForeignKey(
                name: "FK_LessonAssignments_Books_BookId1",
                table: "LessonAssignments",
                column: "BookId1",
                principalTable: "Books",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TeacherInstruments_Instruments_InstrumentId1",
                table: "TeacherInstruments",
                column: "InstrumentId1",
                principalTable: "Instruments",
                principalColumn: "Id");
        }
    }
}
