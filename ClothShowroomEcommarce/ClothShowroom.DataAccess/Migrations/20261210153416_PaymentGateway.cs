using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261210153416_PaymentGateway : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "GatewayPaymentId",
            table: "Orders",
            type: "nvarchar(120)",
            maxLength: 120,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            name: "IX_Orders_GatewayPaymentId",
            table: "Orders",
            column: "GatewayPaymentId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Orders_GatewayPaymentId",
            table: "Orders");

        migrationBuilder.DropColumn(
            name: "GatewayPaymentId",
            table: "Orders");
    }
}
