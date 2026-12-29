using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261229073437_AddEditableSiteContent : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "BrandMark",
            table: "ShowroomProfiles",
            type: "nvarchar(2)",
            maxLength: 2,
            nullable: false,
            defaultValue: "C");

        migrationBuilder.AddColumn<string>(
            name: "BrandName",
            table: "ShowroomProfiles",
            type: "nvarchar(60)",
            maxLength: 60,
            nullable: false,
            defaultValue: "CLOTHIQUE");

        migrationBuilder.AddColumn<string>(
            name: "BrandTagline",
            table: "ShowroomProfiles",
            type: "nvarchar(80)",
            maxLength: 80,
            nullable: false,
            defaultValue: "Cloth Showroom");

        migrationBuilder.AddColumn<string>(
            name: "CategoryDescription",
            table: "ShowroomProfiles",
            type: "nvarchar(1000)",
            maxLength: 1000,
            nullable: false,
            defaultValue: "From festive panjabi to everyday kurti, find the pieces that fit your story.");

        migrationBuilder.AddColumn<string>(
            name: "CategoryEyebrow",
            table: "ShowroomProfiles",
            type: "nvarchar(120)",
            maxLength: 120,
            nullable: false,
            defaultValue: "Shop by category");

        migrationBuilder.AddColumn<string>(
            name: "CategoryHeading",
            table: "ShowroomProfiles",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: false,
            defaultValue: "Collections for every wardrobe");

        migrationBuilder.AddColumn<string>(
            name: "FeaturedDescription",
            table: "ShowroomProfiles",
            type: "nvarchar(1000)",
            maxLength: 1000,
            nullable: false,
            defaultValue: "Signature pieces chosen by our showroom stylists.");

        migrationBuilder.AddColumn<string>(
            name: "FeaturedEyebrow",
            table: "ShowroomProfiles",
            type: "nvarchar(120)",
            maxLength: 120,
            nullable: false,
            defaultValue: "Featured edit");

        migrationBuilder.AddColumn<string>(
            name: "FeaturedHeading",
            table: "ShowroomProfiles",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: false,
            defaultValue: "This week's most loved");

        migrationBuilder.AddColumn<string>(
            name: "InvoiceReturnNote",
            table: "ShowroomProfiles",
            type: "nvarchar(300)",
            maxLength: 300,
            nullable: false,
            defaultValue: "Exchange within 7 days with receipt.");

        migrationBuilder.AddColumn<string>(
            name: "InvoiceThanks",
            table: "ShowroomProfiles",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: false,
            defaultValue: "Thank you for shopping with Clothique");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "BrandMark",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "BrandName",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "BrandTagline",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "CategoryDescription",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "CategoryEyebrow",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "CategoryHeading",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "FeaturedDescription",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "FeaturedEyebrow",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "FeaturedHeading",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "InvoiceReturnNote",
            table: "ShowroomProfiles");

        migrationBuilder.DropColumn(
            name: "InvoiceThanks",
            table: "ShowroomProfiles");
    }
}
