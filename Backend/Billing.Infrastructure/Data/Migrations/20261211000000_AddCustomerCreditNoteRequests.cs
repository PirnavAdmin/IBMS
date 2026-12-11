using Billing.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations;

[DbContext(typeof(BillingDbContext))]
[Migration("20261211000000_AddCustomerCreditNoteRequests")]
public partial class AddCustomerCreditNoteRequests : Migration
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
            name: "IdempotencyKey",
            table: "CreditNotes",
            type: "varchar(128)",
            maxLength: 128,
            nullable: true)
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_CreditNotes_TenantId_IdempotencyKey",
            table: "CreditNotes",
            columns: new[] { "TenantId", "IdempotencyKey" },
            unique: true);

        migrationBuilder.AddColumn<string>(
            name: "ApprovalRemarks",
            table: "CreditNotes",
            type: "varchar(500)",
            maxLength: 500,
            nullable: true)
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.AddColumn<decimal>(name: "OriginalQuantity", table: "CreditNoteItems", type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m);
        migrationBuilder.AddColumn<decimal>(name: "PreviouslyCreditedQuantity", table: "CreditNoteItems", type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m);
        migrationBuilder.AddColumn<string>(name: "ItemType", table: "CreditNoteItems", type: "varchar(32)", maxLength: 32, nullable: false, defaultValue: "Product").Annotation("MySql:CharSet", "utf8mb4");
        migrationBuilder.AddColumn<string>(name: "ProductCode", table: "CreditNoteItems", type: "varchar(64)", maxLength: 64, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
        migrationBuilder.AddColumn<string>(name: "BillingCycle", table: "CreditNoteItems", type: "varchar(64)", maxLength: 64, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_CreditNotes_TenantId_IdempotencyKey", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "IsCustomerRequest", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "ApprovalRemarks", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "IdempotencyKey", table: "CreditNotes");
        migrationBuilder.DropColumn(name: "OriginalQuantity", table: "CreditNoteItems");
        migrationBuilder.DropColumn(name: "PreviouslyCreditedQuantity", table: "CreditNoteItems");
        migrationBuilder.DropColumn(name: "ItemType", table: "CreditNoteItems");
        migrationBuilder.DropColumn(name: "ProductCode", table: "CreditNoteItems");
        migrationBuilder.DropColumn(name: "BillingCycle", table: "CreditNoteItems");
    }
}
