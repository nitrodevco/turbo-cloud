using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The furni a Builders Club upgrade adds to what a member may borrow
/// (<c>CatalogProductEntity.FurniLimitIncrease</c>); zero for every product there is.
/// </summary>
public partial class AddCatalogProductFurniLimitIncrease : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "furni_limit_increase",
            table: "catalog_products",
            type: "int",
            nullable: false,
            defaultValue: 0
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "furni_limit_increase", table: "catalog_products");
    }
}
