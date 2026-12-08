using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddServicePricingPlansAndQuotationPlanFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BillingCycle",
                table: "QuotationItems",
                type: "varchar(32)",
                maxLength: 32,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "CustomDurationDays",
                table: "QuotationItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServicePlanId",
                table: "QuotationItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BillingCycle",
                table: "InvoiceItems",
                type: "varchar(32)",
                maxLength: 32,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "CustomDurationDays",
                table: "InvoiceItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ServicePlanId",
                table: "InvoiceItems",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ServicePricingPlans",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    ServiceId = table.Column<int>(type: "int", nullable: false),
                    BillingCycle = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false, defaultValue: "INR")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TaxRateId = table.Column<int>(type: "int", nullable: true),
                    TaxCategory = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Status = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false, defaultValue: "Active")
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServicePricingPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServicePricingPlans_Products_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ServicePricingPlans_TaxRates_TaxRateId",
                        column: x => x.TaxRateId,
                        principalTable: "TaxRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServicePricingPlans_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ServicePricingPlans_ServiceId_BillingCycle_CurrencyCode",
                table: "ServicePricingPlans",
                columns: new[] { "ServiceId", "BillingCycle", "CurrencyCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServicePricingPlans_TaxRateId",
                table: "ServicePricingPlans",
                column: "TaxRateId");

            migrationBuilder.CreateIndex(
                name: "IX_ServicePricingPlans_TenantId_ServiceId",
                table: "ServicePricingPlans",
                columns: new[] { "TenantId", "ServiceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServicePricingPlans");

            migrationBuilder.DropColumn(
                name: "BillingCycle",
                table: "QuotationItems");

            migrationBuilder.DropColumn(
                name: "CustomDurationDays",
                table: "QuotationItems");

            migrationBuilder.DropColumn(
                name: "ServicePlanId",
                table: "QuotationItems");

            migrationBuilder.DropColumn(
                name: "BillingCycle",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "CustomDurationDays",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "ServicePlanId",
                table: "InvoiceItems");
        }
    }
}
