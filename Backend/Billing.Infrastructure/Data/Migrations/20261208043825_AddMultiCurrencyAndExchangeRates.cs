using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiCurrencyAndExchangeRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BaseCurrencyCode",
                table: "Tenants",
                type: "varchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "INR")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "BaseCurrencyCode",
                table: "Quotations",
                type: "varchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "INR")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedChargesAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedDiscountAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedSubtotal",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedTaxAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedTotalAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "CurrencyCode",
                table: "Quotations",
                type: "varchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "INR")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "Quotations",
                type: "decimal(18,8)",
                precision: 18,
                scale: 8,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "ExchangeRateProvider",
                table: "Quotations",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "ExchangeRateTimestamp",
                table: "Quotations",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalChargesAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalDiscountAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalSubtotal",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTaxAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTotalAmount",
                table: "Quotations",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalDiscountAmount",
                table: "QuotationItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTaxAmount",
                table: "QuotationItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTotalAmount",
                table: "QuotationItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalUnitPrice",
                table: "QuotationItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "BaseCurrencyCode",
                table: "Invoices",
                type: "varchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "INR")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedChargesAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedDiscountAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedSubtotal",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedTaxAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConvertedTotalAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ExchangeRate",
                table: "Invoices",
                type: "decimal(18,8)",
                precision: 18,
                scale: 8,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<string>(
                name: "ExchangeRateProvider",
                table: "Invoices",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "ExchangeRateTimestamp",
                table: "Invoices",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalChargesAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalDiscountAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalSubtotal",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTaxAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTotalAmount",
                table: "Invoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalDiscountAmount",
                table: "InvoiceItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTaxAmount",
                table: "InvoiceItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalTotalAmount",
                table: "InvoiceItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalUnitPrice",
                table: "InvoiceItems",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "ExchangeRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    BaseCurrency = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    TargetCurrency = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Rate = table.Column<decimal>(type: "decimal(18,8)", precision: 18, scale: 8, nullable: false),
                    Provider = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RetrievedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LastUpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeRates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExchangeRates_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.UpdateData(
                table: "Tenants",
                keyColumn: "Id",
                keyValue: 1,
                column: "BaseCurrencyCode",
                value: "INR");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_TenantId_BaseCurrency_TargetCurrency",
                table: "ExchangeRates",
                columns: new[] { "TenantId", "BaseCurrency", "TargetCurrency" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExchangeRates");

            migrationBuilder.DropColumn(
                name: "BaseCurrencyCode",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "BaseCurrencyCode",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ConvertedChargesAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ConvertedDiscountAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ConvertedSubtotal",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ConvertedTaxAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ConvertedTotalAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "CurrencyCode",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ExchangeRateProvider",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "ExchangeRateTimestamp",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "OriginalChargesAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "OriginalDiscountAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "OriginalSubtotal",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "OriginalTaxAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "OriginalTotalAmount",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "OriginalDiscountAmount",
                table: "QuotationItems");

            migrationBuilder.DropColumn(
                name: "OriginalTaxAmount",
                table: "QuotationItems");

            migrationBuilder.DropColumn(
                name: "OriginalTotalAmount",
                table: "QuotationItems");

            migrationBuilder.DropColumn(
                name: "OriginalUnitPrice",
                table: "QuotationItems");

            migrationBuilder.DropColumn(
                name: "BaseCurrencyCode",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ConvertedChargesAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ConvertedDiscountAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ConvertedSubtotal",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ConvertedTaxAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ConvertedTotalAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ExchangeRate",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ExchangeRateProvider",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ExchangeRateTimestamp",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OriginalChargesAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OriginalDiscountAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OriginalSubtotal",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OriginalTaxAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OriginalTotalAmount",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "OriginalDiscountAmount",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "OriginalTaxAmount",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "OriginalTotalAmount",
                table: "InvoiceItems");

            migrationBuilder.DropColumn(
                name: "OriginalUnitPrice",
                table: "InvoiceItems");
        }
    }
}
