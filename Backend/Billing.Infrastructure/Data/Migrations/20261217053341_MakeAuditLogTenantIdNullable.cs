using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Billing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeAuditLogTenantIdNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_audit_logs_Tenants_TenantId",
                table: "audit_logs");

            migrationBuilder.AlterColumn<string>(
                name: "Permissions",
                table: "Users",
                type: "varchar(4000)",
                maxLength: 4000,
                nullable: false,
                defaultValue: "billing.view,billing.create",
                oldClrType: typeof(string),
                oldType: "varchar(1000)",
                oldMaxLength: 1000,
                oldDefaultValue: "billing.view,billing.create")
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AlterColumn<int>(
                name: "TenantId",
                table: "audit_logs",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddForeignKey(
                name: "FK_audit_logs_Tenants_TenantId",
                table: "audit_logs",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_audit_logs_Tenants_TenantId",
                table: "audit_logs");

            migrationBuilder.AlterColumn<string>(
                name: "Permissions",
                table: "Users",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "billing.view,billing.create",
                oldClrType: typeof(string),
                oldType: "varchar(4000)",
                oldMaxLength: 4000,
                oldDefaultValue: "billing.view,billing.create")
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AlterColumn<int>(
                name: "TenantId",
                table: "audit_logs",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_audit_logs_Tenants_TenantId",
                table: "audit_logs",
                column: "TenantId",
                principalTable: "Tenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
