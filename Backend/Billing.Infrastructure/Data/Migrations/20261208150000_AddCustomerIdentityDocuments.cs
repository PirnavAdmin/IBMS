using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    public partial class AddCustomerIdentityDocuments : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(name: "IdentityDocumentContentType", table: "Customers", type: "varchar(128)", maxLength: 128, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(name: "IdentityDocumentCountry", table: "Customers", type: "varchar(128)", maxLength: 128, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(name: "IdentityDocumentName", table: "Customers", type: "varchar(256)", maxLength: 256, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<string>(name: "IdentityDocumentPath", table: "Customers", type: "varchar(512)", maxLength: 512, nullable: true).Annotation("MySql:CharSet", "utf8mb4");
            migrationBuilder.AddColumn<long>(name: "IdentityDocumentSizeBytes", table: "Customers", type: "bigint", nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "IdentityDocumentContentType", table: "Customers");
            migrationBuilder.DropColumn(name: "IdentityDocumentCountry", table: "Customers");
            migrationBuilder.DropColumn(name: "IdentityDocumentName", table: "Customers");
            migrationBuilder.DropColumn(name: "IdentityDocumentPath", table: "Customers");
            migrationBuilder.DropColumn(name: "IdentityDocumentSizeBytes", table: "Customers");
        }
    }
}
