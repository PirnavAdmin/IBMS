using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionTriggerClaimLeasing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_subscription_trigger_events_DeliveryStatus_NextRetryAtUtc",
                table: "subscription_trigger_events");

            migrationBuilder.AddColumn<string>(
                name: "LockedByInstance",
                table: "subscription_trigger_events",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntilUtc",
                table: "subscription_trigger_events",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_subscription_trigger_events_DeliveryStatus_NextRetryAtUtc_Lo~",
                table: "subscription_trigger_events",
                columns: new[] { "DeliveryStatus", "NextRetryAtUtc", "LockedUntilUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_subscription_trigger_events_DeliveryStatus_NextRetryAtUtc_Lo~",
                table: "subscription_trigger_events");

            migrationBuilder.DropColumn(
                name: "LockedByInstance",
                table: "subscription_trigger_events");

            migrationBuilder.DropColumn(
                name: "LockedUntilUtc",
                table: "subscription_trigger_events");

            migrationBuilder.CreateIndex(
                name: "IX_subscription_trigger_events_DeliveryStatus_NextRetryAtUtc",
                table: "subscription_trigger_events",
                columns: new[] { "DeliveryStatus", "NextRetryAtUtc" });
        }
    }
}
