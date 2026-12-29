using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261227080857_AddShowroomProfile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ShowroomProfiles",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                FooterBlurb = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                VisitUsTitle = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Address = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                Phone = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Email = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ShowroomEyebrow = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                ShowroomHeading = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                ShowroomDescription = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                ShowroomImageUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                ShowroomImageId = table.Column<int>(type: "int", nullable: true),
                UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                UpdatedBy = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ShowroomProfiles", x => x.Id);
                table.ForeignKey(
                    name: "FK_ShowroomProfiles_StoredImages_ShowroomImageId",
                    column: x => x.ShowroomImageId,
                    principalTable: "StoredImages",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ShowroomProfiles_ShowroomImageId",
            table: "ShowroomProfiles",
            column: "ShowroomImageId");

        // Give existing Managers the new Showroom Info page, matching the
        // default permissions granted to newly seeded Managers. Admins already
        // hold the wildcard; Cashiers stay without it.
        migrationBuilder.Sql(
            "UPDATE Users SET AllowedPages = CASE WHEN AllowedPages = '' THEN 'showroom-info' " +
            "ELSE AllowedPages + ',showroom-info' END " +
            "WHERE Role = 'Manager' AND AllowedPages <> '*' AND CHARINDEX('showroom-info', AllowedPages) = 0;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "UPDATE Users SET AllowedPages = REPLACE(AllowedPages, ',showroom-info', '') " +
            "WHERE Role = 'Manager' AND AllowedPages <> '*' AND CHARINDEX('showroom-info', AllowedPages) > 0;");

        migrationBuilder.DropTable(
            name: "ShowroomProfiles");
    }
}
