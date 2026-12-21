using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// Drops the mark that kept a catalog page safe from an import of Habbo's catalogue
/// (<c>catalog_pages.safe_from_imports</c>): the import is gone, a catalogue comes as a plugin's
/// content, and the hotel's ledger of what each plugin gave is what keeps a page staff changed
/// as theirs.
/// </summary>
public partial class DropCatalogPageSafeFromImports : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "safe_from_imports", table: "catalog_pages");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "safe_from_imports",
            table: "catalog_pages",
            type: "tinyint(1)",
            nullable: false,
            defaultValue: false
        );
    }
}
