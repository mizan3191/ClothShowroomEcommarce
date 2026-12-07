using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class PageAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AllowedPages",
                table: "Users",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(
                "UPDATE Users SET AllowedPages = '*' WHERE Role = 'Admin';");

            migrationBuilder.Sql(
                "UPDATE Users SET AllowedPages = 'dashboard,online-orders,counter-orders,pos,chat,products,categories,customers,payments' WHERE Role = 'Manager';");

            migrationBuilder.Sql(
                "UPDATE Users SET AllowedPages = 'dashboard,counter-orders,pos,chat' WHERE Role = 'Cashier';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowedPages",
                table: "Users");
        }
    }
}
