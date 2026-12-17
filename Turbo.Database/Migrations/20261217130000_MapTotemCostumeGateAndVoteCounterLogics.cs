using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives the pieces of Habbo's two totems (the 2009 one, <c>totem_leg</c>, <c>totem_head</c>
    /// and <c>totem_planet</c>, and the Jungle Totem, <c>lt_r26_totem1</c> to <c>3</c>), its
    /// Costume Gate and its Vote Counter the logics the server has for them now; all were plain
    /// furniture. A definition is matched by its name or a colour variant of it (<c>name*1</c>).
    /// Only one still on the default logic, or on the name of its class, is changed, so running it
    /// again changes nothing and staff choices stand.
    /// <para>
    /// Down puts them back on the default logic. Data only: the model is unchanged, so there is no
    /// designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261217130000_MapTotemCostumeGateAndVoteCounterLogics")]
    public partial class MapTotemCostumeGateAndVoteCounterLogics : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";

        /// <summary>Its classname and the logic it gets.</summary>
        private static readonly (string Name, string Logic)[] MAPPINGS =
        [
            ("totem_leg", "totem_leg"),
            ("totem_head", "totem_head"),
            ("totem_planet", "totem_planet"),
            ("lt_r26_totem1", "totem_leg"),
            ("lt_r26_totem2", "totem_head"),
            ("lt_r26_totem3", "totem_planet"),
            ("costume_gate", "costume_gate"),
            ("vote_count_add", "vote_counter"),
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
                    $"UPDATE `furniture_definitions` SET `logic` = '{DEFAULT_LOGIC}' WHERE {Named(name)} AND `logic` = '{logic}';"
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
