using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Splits the catalog into trees. Every page names the catalog it belongs to, and offers and
    /// products inherit it from their page, so a page is the only row that says which tree
    /// anything is in. Existing pages default to the normal catalog.
    /// </summary>
    public partial class AddBuildersClubCatalogType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "catalog_type",
                table: "catalog_pages",
                type: "int",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.CreateIndex(
                name: "IX_catalog_pages_catalog_type",
                table: "catalog_pages",
                column: "catalog_type"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_catalog_pages_catalog_type",
                table: "catalog_pages"
            );

            migrationBuilder.DropColumn(name: "catalog_type", table: "catalog_pages");
        }
    }
}
