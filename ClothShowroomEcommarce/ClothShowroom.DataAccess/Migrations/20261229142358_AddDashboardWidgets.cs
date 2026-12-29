using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261229142358_AddDashboardWidgets : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Widgets",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<int>(type: "int", nullable: false),
                WidgetComponentId = table.Column<int>(type: "int", nullable: false),
                WidgetType = table.Column<int>(type: "int", nullable: false),
                WidgetOrder = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Widgets", x => x.Id);
                table.ForeignKey(
                    name: "FK_Widgets_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Widgets_UserId_WidgetComponentId",
            table: "Widgets",
            columns: new[] { "UserId", "WidgetComponentId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Widgets_UserId_WidgetOrder",
            table: "Widgets",
            columns: new[] { "UserId", "WidgetOrder" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Widgets");
    }
}
