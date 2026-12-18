using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations;

[DbContext(typeof(BillingDbContext))]
[Migration("20261218120000_AddCustomerCreditNoteRequestMetadata")]
public partial class AddCustomerCreditNoteRequestMetadata : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsCustomerRequest",
            table: "CreditNotes",
            type: "tinyint(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "CustomerRequestIdempotencyKey",
            table: "CreditNotes",
            type: "varchar(128)",
            maxLength: 128,
            nullable: true)
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.AddColumn<string>(
            name: "ApprovalRemarks",
            table: "CreditNotes",
            type: "varchar(1000)",
            maxLength: 1000,
            nullable: true)
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.AddColumn<string>(
            name: "CustomerAdditionalComments",
            table: "CreditNotes",
            type: "varchar(1000)",
            maxLength: 1000,
            nullable: true)
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.AddColumn<string>(
            name: "RejectionAdditionalRemarks",
            table: "CreditNotes",
            type: "varchar(500)",
            maxLength: 500,
            nullable: true)
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_CreditNotes_TenantId_CustomerId_InvoiceId_CustomerRequestIdempotencyKey",
            table: "CreditNotes",
            columns: new[] { "TenantId", "CustomerId", "InvoiceId", "CustomerRequestIdempotencyKey" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_CreditNotes_TenantId_CustomerId_InvoiceId_CustomerRequestIdempotencyKey",
            table: "CreditNotes");

        migrationBuilder.DropColumn(name: "IsCustomerRequest", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "CustomerRequestIdempotencyKey", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "ApprovalRemarks", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "CustomerAdditionalComments", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "RejectionAdditionalRemarks", table: "CreditNotes");
    }
}
