using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductExternalApplicationId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ExternalApplicationId",
                table: "Products",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_ExternalApplicationId",
                table: "Products",
                column: "ExternalApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_ExternalApplicationId",
                table: "Products",
                columns: new[] { "TenantId", "ExternalApplicationId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Products_integrationapplications_ExternalApplicationId",
                table: "Products",
                column: "ExternalApplicationId",
                principalTable: "integrationapplications",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Products_integrationapplications_ExternalApplicationId",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_ExternalApplicationId",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_ExternalApplicationId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ExternalApplicationId",
                table: "Products");
        }
    }
}
