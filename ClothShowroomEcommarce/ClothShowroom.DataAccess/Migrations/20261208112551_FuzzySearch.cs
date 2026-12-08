using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class FuzzySearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MatchedTerm",
                table: "SearchLogs",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "WasFuzzy",
                table: "SearchLogs",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SearchKeywords",
                table: "Products",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: false,
                defaultValue: "");

            // Seed alternate spellings for the existing catalogue. Owners can edit these per product.
            migrationBuilder.Sql(@"
UPDATE p SET p.SearchKeywords = v.Keywords
FROM Products p
JOIN Categories c ON c.Id = p.CategoryId
JOIN (VALUES
    ('mens-panjabi', N'panjabi, punjabi, panjabee, panjab, পাঞ্জাবি, পাঞ্জাবী, kurta, festive'),
    ('mens-shirt', N'shirt, shart, formal, শার্ট, office'),
    ('mens-pant', N'pant, pants, trouser, trousers, denim, jeans, প্যান্ট, জিন্স'),
    ('mens-t-shirt', N't-shirt, tshirt, tee, t shirt, টি-শার্ট'),
    ('mens-polo', N'polo, collar, t-shirt, tshirt, tee'),
    ('mens-jacket', N'jacket, jaket, jakit, coat, জ্যাকেট'),
    ('womens-kurti', N'kurti, kurtee, kurtis, কুর্তি, kurta'),
    ('womens-saree', N'saree, sharee, sari, shari, শাড়ি, শাড়ী, jamdani'),
    ('womens-three-piece', N'three piece, threepiece, three-piece, set, suit, থ্রি পিস'),
    ('womens-dress', N'dress, frock, gown, ড্রেস'),
    ('kids-frock', N'frock, dress, kids, children, baby, শিশু'),
    ('kids-t-shirt', N't-shirt, tshirt, tee, kids, children, baby'),
    ('kids-pant', N'pant, pants, chino, trouser, kids, children'),
    ('accessories-shawl', N'shawl, shal, scarf, skarf, wrap, শাল, স্কার্ফ'),
    ('accessories-scarf', N'scarf, skarf, shawl, wrap, স্কার্ফ'),
    ('accessories-belt', N'belt, বেল্ট, leather'),
    ('accessories-bag', N'bag, tote, ব্যাগ, handbag')
) v(Slug, Keywords) ON v.Slug = c.Slug
WHERE p.SearchKeywords IS NULL OR p.SearchKeywords = '';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MatchedTerm",
                table: "SearchLogs");

            migrationBuilder.DropColumn(
                name: "WasFuzzy",
                table: "SearchLogs");

            migrationBuilder.DropColumn(
                name: "SearchKeywords",
                table: "Products");
        }
    }
}
