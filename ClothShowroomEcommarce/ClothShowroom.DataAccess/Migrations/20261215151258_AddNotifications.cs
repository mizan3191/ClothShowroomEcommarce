using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261215151258_AddNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "CustomerId",
            table: "ChatConversations",
            type: "int",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Notifications",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                RecipientType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                RecipientUserId = table.Column<int>(type: "int", nullable: true),
                CustomerId = table.Column<int>(type: "int", nullable: true),
                VisitorKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Kind = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                Url = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                OrderId = table.Column<int>(type: "int", nullable: true),
                ChatConversationId = table.Column<int>(type: "int", nullable: true),
                IsRead = table.Column<bool>(type: "bit", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Notifications", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_RecipientType_CustomerId_IsRead_CreatedAt",
            table: "Notifications",
            columns: new[] { "RecipientType", "CustomerId", "IsRead", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_RecipientType_IsRead_CreatedAt",
            table: "Notifications",
            columns: new[] { "RecipientType", "IsRead", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_RecipientType_VisitorKey_IsRead_CreatedAt",
            table: "Notifications",
            columns: new[] { "RecipientType", "VisitorKey", "IsRead", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Notifications");

        migrationBuilder.DropColumn(
            name: "CustomerId",
            table: "ChatConversations");
    }
}
