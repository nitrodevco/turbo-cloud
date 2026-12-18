using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// The room background (<c>ads_background</c>) and the 300 billboard (<c>ads_mpu_300</c>)
    /// stack nothing on top of them, as Habbo sends them (stack height 0.0; ours was 1, so
    /// backgrounds stacked on one tile climbed a tile each and their images moved). A definition is
    /// matched by its name or its colour variants (<c>name*1</c>), and only a height still the one
    /// this replaces is changed. Their logics are the stock table's (<c>StockFurnitureLogics</c>).
    /// Data only: the model is unchanged, so there is no designer snapshot.
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261021100000_MapRoomBrandingAndTonerLogic")]
    public partial class MapRoomBrandingAndTonerLogic : Migration
    {
        private static readonly (string Name, string Was, string Height)[] HEIGHTS =
        [
            ("ads_background", "1.0", "0.0"),
            ("ads_mpu_300", "1.0", "0.0"),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, was, height) in HEIGHTS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `stack_height` = {height} WHERE {Named(name)} AND `stack_height` = {was};"
                );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, was, height) in HEIGHTS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `stack_height` = {was} WHERE {Named(name)} AND `stack_height` = {height};"
                );
        }

        /// <summary>The definition by its name, or its colour variants (<c>name*1</c>).</summary>
        private static string Named(string name) =>
            $"(`name` = '{name}' OR (`name` LIKE '%*%' AND SUBSTRING_INDEX(`name`, '*', 1) = '{name}'))";
    }
}
