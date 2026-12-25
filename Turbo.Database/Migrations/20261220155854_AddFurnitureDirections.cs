using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The room directions a furniture can face, from its asset file: a Habbo file's
/// (<c>HabboFurnitureAssetEntity.Directions</c>) and a definition's
/// (<c>FurnitureDefinitionEntity.Directions</c>), which the next import fills in. A file read before
/// has none until that import reads it again.
/// </summary>
public partial class AddFurnitureDirections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .AddColumn<string>(
                name: "directions",
                table: "habbo_furniture_assets",
                type: "longtext",
                nullable: true
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .AddColumn<string>(
                name: "directions",
                table: "furniture_definitions",
                type: "longtext",
                nullable: true
            )
            .Annotation("MySql:CharSet", "utf8mb4");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "directions", table: "habbo_furniture_assets");

        migrationBuilder.DropColumn(name: "directions", table: "furniture_definitions");
    }
}
