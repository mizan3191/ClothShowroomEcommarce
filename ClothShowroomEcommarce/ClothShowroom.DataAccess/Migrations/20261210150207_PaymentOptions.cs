using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261210150207_PaymentOptions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PaymentReference",
            table: "Orders",
            type: "nvarchar(80)",
            maxLength: 80,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "PaymentSender",
            table: "Orders",
            type: "nvarchar(40)",
            maxLength: 40,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<int>(
            name: "RequestedPaymentMethod",
            table: "Orders",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PaymentReference",
            table: "Orders");

        migrationBuilder.DropColumn(
            name: "PaymentSender",
            table: "Orders");

        migrationBuilder.DropColumn(
            name: "RequestedPaymentMethod",
            table: "Orders");
    }
}
