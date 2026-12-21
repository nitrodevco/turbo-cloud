using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// A Habbo file's directions are now its visualization's, as room directions, where they were its
/// logic's, in degrees (<c>HabboFurnitureAssetEntity.Directions</c>). The rows read before forget
/// theirs, and the next import reads their files again before it takes anything in; until then
/// Use Habbo's values has no directions to give, and a definition keeps the ones it has.
/// </summary>
public partial class ReadFurnitureDirectionsFromVisualization : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE `habbo_furniture_assets`
            SET `directions` = NULL
            WHERE `directions` IS NOT NULL
            """
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
