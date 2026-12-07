using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantDocumentPreferencesAndQuotationTemplateSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TemplateConfigJson",
                table: "Quotations",
                type: "longtext",
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<int>(
                name: "TemplateId",
                table: "Quotations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TemplateVersionId",
                table: "Quotations",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "tenantdocumentpreferences",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    InvoiceTemplateId = table.Column<int>(type: "int", nullable: true),
                    InvoiceUseProtectedDefault = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: true),
                    QuotationTemplateId = table.Column<int>(type: "int", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedBy = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenantdocumentpreferences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tenantdocumentpreferences_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_tenantdocumentpreferences_TenantId",
                table: "tenantdocumentpreferences",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenantdocumentpreferences");

            migrationBuilder.DropColumn(
                name: "TemplateConfigJson",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "TemplateId",
                table: "Quotations");

            migrationBuilder.DropColumn(
                name: "TemplateVersionId",
                table: "Quotations");
        }
    }
}
