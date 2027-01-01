using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Makej.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCrewAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssigneeId",
                table: "JobTasks",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CrewMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Nickname = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CrewMembers", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobTasks_AssigneeId",
                table: "JobTasks",
                column: "AssigneeId");

            migrationBuilder.AddForeignKey(
                name: "FK_JobTasks_CrewMembers_AssigneeId",
                table: "JobTasks",
                column: "AssigneeId",
                principalTable: "CrewMembers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobTasks_CrewMembers_AssigneeId",
                table: "JobTasks");

            migrationBuilder.DropTable(
                name: "CrewMembers");

            migrationBuilder.DropIndex(
                name: "IX_JobTasks_AssigneeId",
                table: "JobTasks");

            migrationBuilder.DropColumn(
                name: "AssigneeId",
                table: "JobTasks");
        }
    }
}
