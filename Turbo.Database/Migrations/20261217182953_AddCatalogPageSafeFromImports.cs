using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// Whether an import of Habbo's catalogue leaves a page as it is
/// (<c>CatalogPageEntity.SafeFromImports</c>). No page is until staff say so.
/// </summary>
public partial class AddCatalogPageSafeFromImports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "safe_from_imports",
            table: "catalog_pages",
            type: "tinyint(1)",
            nullable: false,
            defaultValue: false
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "safe_from_imports", table: "catalog_pages");
    }
}
