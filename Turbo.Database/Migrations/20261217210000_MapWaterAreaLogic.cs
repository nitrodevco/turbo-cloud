using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives the water furni the water's logic, <c>furniture_water_area</c>: every furni whose
    /// visualization is <c>furniture_water_area</c>, the beach line's pools to the Stellar galaxy
    /// water. The client knows them only as multistate, so the server had them from a list of
    /// classnames in the room settings, which held four of the fifteen. A definition is matched by
    /// its name or a colour variant of it (<c>name*1</c>). Only one still on the default logic is
    /// changed, so running it again changes nothing and staff choices stand.
    /// <para>
    /// Down puts them back on the default logic. Data only: the model is unchanged, so there is no
    /// designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261217210000_MapWaterAreaLogic")]
    public partial class MapWaterAreaLogic : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string LOGIC = "furniture_water_area";

        private static readonly string[] NAMES =
        [
            "bw_nt_water_2",
            "bw_water_1",
            "bw_water_2",
            "dream_c24_waterfloor",
            "hween10_pond",
            "hween_c15_sdwater",
            "jp_c22_water",
            "jungle_c16_watertile",
            "seaside_c26_rainbowwater",
            "stackable_water",
            "stellar_c23_galaxywater",
            "sunsetcafe_c20_shallow",
            "thai_c21_crystalwater",
            "val13_water",
            "val15_water",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            Move(migrationBuilder, DEFAULT_LOGIC, LOGIC);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            Move(migrationBuilder, LOGIC, DEFAULT_LOGIC);

        private static void Move(MigrationBuilder migrationBuilder, string from, string to)
        {
            foreach (var name in NAMES)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{to}' WHERE {Named(name)} AND `logic` = '{from}';"
                );
        }

        /// <summary>
        /// The definition by its name, or a colour variant of it (<c>name*1</c>): what comes
        /// before its <c>*</c> is the name. <c>SUBSTR</c> rather than <c>LIKE</c>, where the
        /// name's <c>_</c> would match any character.
        /// </summary>
        private static string Named(string name) =>
            $"(`name` = '{name}' OR SUBSTR(`name`, 1, {name.Length + 1}) = '{name}*')";
    }
}
