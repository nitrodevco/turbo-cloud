using System.Linq;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives Habbo's group gate (<c>gld_gate</c>) and its pressure, ring and arrow plates the
    /// logics the server has for them now. The gate was on the plain <c>gate</c> logic (its
    /// furnidata category), which lets anyone through once someone with rights opens it, or on
    /// <c>guild_customized</c> (its client logic), which nobody could open; the plates were plain
    /// furniture. A definition is matched by its name or a colour variant of it (<c>name*1</c>).
    /// Only one still on the default logic, on one of those, or on the name of its class is
    /// changed, so running it again changes nothing and staff choices stand.
    /// <para>
    /// A gate bought while it was a plain one holds no group, so it admits nobody; the group is
    /// the purchase's to name.
    /// </para>
    /// <para>
    /// Down puts the gate back on <c>gate</c>, whichever of the three it was on, and the plates on
    /// the default logic. Data only: the model is unchanged, so there is no designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261217120000_MapGuildGateAndPressurePlateLogics")]
    public partial class MapGuildGateAndPressurePlateLogics : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string GATE = "gate";
        private const string PRESSURE_PLATE = "pressure_plate";

        /// <summary>Its classname, the logic it gets, the ones it may be on instead, and the one Down gives back.</summary>
        private static readonly (
            string Name,
            string Logic,
            string[] Replaces,
            string RevertsTo
        )[] MAPPINGS =
        [
            ("gld_gate", "gld_gate", [DEFAULT_LOGIC, GATE, "guild_customized"], GATE),
            ("wf_pressureplate", PRESSURE_PLATE, [DEFAULT_LOGIC], DEFAULT_LOGIC),
            ("wf_ringplate", PRESSURE_PLATE, [DEFAULT_LOGIC], DEFAULT_LOGIC),
            ("wf_arrowplate", PRESSURE_PLATE, [DEFAULT_LOGIC], DEFAULT_LOGIC),
            ("wf_arrowplate_8dir", PRESSURE_PLATE, [DEFAULT_LOGIC], DEFAULT_LOGIC),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, logic, replaces, _) in MAPPINGS)
            {
                var from = string.Join(", ", replaces.Append(name).Select(x => $"'{x}'"));

                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{logic}' WHERE {Named(name)} AND `logic` IN ({from});"
                );
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, logic, _, revertsTo) in MAPPINGS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{revertsTo}' WHERE {Named(name)} AND `logic` = '{logic}';"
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
