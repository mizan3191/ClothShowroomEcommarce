using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClothShowroom.DataAccess.Migrations;

/// <inheritdoc />
public partial class _20261210164824_AiAnalysisPageAccess : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Give every existing Manager the new read-only AI Analysis page.
        // Admins already hold the wildcard; Cashiers stay without it by default.
        migrationBuilder.Sql(
            "UPDATE Users SET AllowedPages = AllowedPages + ',ai-analysis' " +
            "WHERE Role = 'Manager' AND AllowedPages <> '*' AND CHARINDEX('ai-analysis', AllowedPages) = 0;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "UPDATE Users SET AllowedPages = REPLACE(AllowedPages, ',ai-analysis', '') " +
            "WHERE Role = 'Manager' AND CHARINDEX('ai-analysis', AllowedPages) > 0;");
        migrationBuilder.Sql(
            "UPDATE Users SET AllowedPages = REPLACE(AllowedPages, 'ai-analysis,', '') " +
            "WHERE Role = 'Manager' AND CHARINDEX('ai-analysis', AllowedPages) > 0;");
    }
}
