using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The directions a furniture can face, from its asset file: a Habbo file's as it gives them, in
/// degrees (<c>HabboFurnitureAssetEntity.Directions</c>), and a definition's as room directions
/// (<c>FurnitureDefinitionEntity.Directions</c>), which the next import fills in. A file read
/// before kept everything it said as JSON, so its directions are taken from there.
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

        // MySQL refuses JSON_EXTRACT on text that is not JSON; MariaDB answers null.
        migrationBuilder.Sql(
            """
            UPDATE `habbo_furniture_assets`
            SET `directions` = JSON_EXTRACT(`info`, '$.directions')
            WHERE `error` IS NULL AND JSON_VALID(`info`)
            """
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "directions", table: "habbo_furniture_assets");

        migrationBuilder.DropColumn(name: "directions", table: "furniture_definitions");
    }
}
