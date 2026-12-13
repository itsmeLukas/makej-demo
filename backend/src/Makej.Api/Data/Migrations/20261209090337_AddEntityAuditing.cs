using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Makej.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEntityAuditing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "JobTasks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "Jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""
            UPDATE "JobTasks"
            SET "UpdatedAt" = "CreatedAt";
            """);

            migrationBuilder.Sql("""
            UPDATE "Jobs"
            SET "UpdatedAt" = "CreatedAt";
            """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "UpdatedAt",
                table: "JobTasks",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true
            );

            migrationBuilder.AlterColumn<DateTime>(
                name: "UpdatedAt",
                table: "Jobs",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "JobTasks");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Jobs");
        }
    }
}
