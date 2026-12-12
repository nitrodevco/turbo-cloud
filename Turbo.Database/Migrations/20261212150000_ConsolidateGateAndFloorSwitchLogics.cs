using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives the Glass Door (<c>wf_glassdoor</c>) and the Wall Of Flame (<c>wf_firegate</c>) the
    /// <c>gate</c> logic, and the two floor switches (<c>wf_floor_switch1</c>,
    /// <c>wf_floor_switch2</c>) the one <c>wf_floor_switch</c>. Before, each was a logic under
    /// its own classname: the two doors a class of their own that did what a gate does, the
    /// second switch an empty subclass of the first. A definition is matched by its name or a
    /// colour variant of it (<c>name*1</c>). Only a definition on the default logic, on the
    /// logic of its classname, or already on its new one, is changed, so running it again
    /// changes nothing and staff choices stand.
    /// <para>
    /// Down puts each definition back on the logic of its classname. Data only: the model is
    /// unchanged, so there is no designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261212150000_ConsolidateGateAndFloorSwitchLogics")]
    public partial class ConsolidateGateAndFloorSwitchLogics : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string GATE = "gate";
        private const string FLOOR_SWITCH = "wf_floor_switch";

        /// <summary>Its classname, which was its logic and is what Down gives back, and its logic.</summary>
        private static readonly (string Name, string Logic)[] MAPPINGS =
        [
            ("wf_glassdoor", GATE),
            ("wf_firegate", GATE),
            ("wf_floor_switch1", FLOOR_SWITCH),
            ("wf_floor_switch2", FLOOR_SWITCH),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, logic) in MAPPINGS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{logic}' WHERE {Named(name)} AND `logic` IN ('{DEFAULT_LOGIC}', '{name}');"
                );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, logic) in MAPPINGS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{name}' WHERE {Named(name)} AND `logic` = '{logic}';"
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
