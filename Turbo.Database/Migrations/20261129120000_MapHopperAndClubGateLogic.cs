using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives Habbo's HC Gate, HC Room Hopper and Costume Hopper the logics the server has for
    /// them, each registered under its classname (<c>vip_gate</c>, <c>vip_hopper</c>,
    /// <c>hween12_costume_hopper</c>), which is how the gamedata import gives them to a new
    /// definition. The gate was on the plain <c>gate</c> logic (its furnidata category), which
    /// lets anyone through once someone with rights opens it. The hoppers were plain furniture,
    /// or on <c>random_teleport</c> (the Banzai teleporter's, which moves a player within the
    /// room), which the import read from their client logic, <c>furniture_random_teleport</c>.
    /// Only a definition still on the default logic, on that one, or already on its own, is
    /// changed, so running it again changes nothing and staff choices stand. Down puts the gate
    /// back on <c>gate</c> and the hoppers on the default logic. Data only: the model is
    /// unchanged, so there is no designer snapshot.
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261129120000_MapHopperAndClubGateLogic")]
    public partial class MapHopperAndClubGateLogic : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";

        /// <summary>Its classname and logic, the logic it may be on instead, and the one Down gives back.</summary>
        private static readonly (string Name, string Replaces, string RevertsTo)[] MAPPINGS =
        [
            ("vip_gate", "gate", "gate"),
            ("vip_hopper", "random_teleport", DEFAULT_LOGIC),
            ("hween12_costume_hopper", "random_teleport", DEFAULT_LOGIC),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, replaces, _) in MAPPINGS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{name}' WHERE `name` = '{name}' AND `logic` IN ('{DEFAULT_LOGIC}', '{replaces}', '{name}');"
                );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, _, revertsTo) in MAPPINGS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{revertsTo}' WHERE `name` = '{name}' AND `logic` = '{name}';"
                );
        }
    }
}
