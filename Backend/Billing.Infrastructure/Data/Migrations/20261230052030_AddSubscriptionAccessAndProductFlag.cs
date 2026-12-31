using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionAccessAndProductFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AccessConfirmedAtUtc",
                table: "software_subscriptions",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccessNotes",
                table: "software_subscriptions",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "AccessStatus",
                table: "software_subscriptions",
                type: "varchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Inactive")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeactivatedAtUtc",
                table: "software_subscriptions",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExternalApplicationId",
                table: "software_subscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExternalReference",
                table: "software_subscriptions",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<bool>(
                name: "IsSubscriptionEnabled",
                table: "Products",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_software_subscriptions_TenantId_AccessStatus",
                table: "software_subscriptions",
                columns: new[] { "TenantId", "AccessStatus" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_software_subscriptions_TenantId_AccessStatus",
                table: "software_subscriptions");

            migrationBuilder.DropColumn(
                name: "AccessConfirmedAtUtc",
                table: "software_subscriptions");

            migrationBuilder.DropColumn(
                name: "AccessNotes",
                table: "software_subscriptions");

            migrationBuilder.DropColumn(
                name: "AccessStatus",
                table: "software_subscriptions");

            migrationBuilder.DropColumn(
                name: "DeactivatedAtUtc",
                table: "software_subscriptions");

            migrationBuilder.DropColumn(
                name: "ExternalApplicationId",
                table: "software_subscriptions");

            migrationBuilder.DropColumn(
                name: "ExternalReference",
                table: "software_subscriptions");

            migrationBuilder.DropColumn(
                name: "IsSubscriptionEnabled",
                table: "Products");
        }
    }
}
