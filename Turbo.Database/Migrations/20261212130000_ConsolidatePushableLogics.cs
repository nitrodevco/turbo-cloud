using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;
using Turbo.Database.Furniture;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives the furni a kick rolls, one <c>furniture_pushable</c> to the client, the one logic
    /// the server has for them, <c>pushable</c>: the footballs, the two pucks, the beach ball and
    /// the furni that are a football under another look. Before, the footballs were
    /// <c>football</c>, the ice hockey puck <c>hockey_puck</c> and the Banzai puck
    /// <c>battlebanzai_puck</c>, each told by its classname when a room loaded where its
    /// <c>logic</c> column was the default, and the rest were plain furniture. A definition is
    /// matched by its name or a colour variant of it (<c>name*1</c>), and so is any definition on
    /// one of the three old logics, whatever its name (a hotel's own ball). Only a definition on
    /// the default logic, on an old one, or already on <c>pushable</c>, is changed, so running it
    /// again changes nothing and staff choices stand.
    /// <para>
    /// How far a kick sends one is the first number of its definition's custom params now, where
    /// it was written in the server; a stock one with none gets Sulake's. The Banzai puck is
    /// told from a football by its extra data (<c>StockFurnitureLogics.BANZAI_PUCK</c>), given to
    /// a puck that has none.
    /// </para>
    /// <para>
    /// Down puts the Banzai puck, the ice hockey puck and the footballs back on the logics they
    /// had and the furni that had none on the default one. The custom params and the extra data
    /// stay: nothing records which were empty. Data only: the model is unchanged, so there is no
    /// designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261212130000_ConsolidatePushableLogics")]
    public partial class ConsolidatePushableLogics : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string PUSHABLE = "pushable";
        private const string FOOTBALL = "football";
        private const string HOCKEY_PUCK = "hockey_puck";
        private const string BANZAI_PUCK = "battlebanzai_puck";
        private const string OLD_LOGICS = $"'{FOOTBALL}', '{HOCKEY_PUCK}', '{BANZAI_PUCK}'";
        private const string FOOTBALL_PARAMS = "6,1,0.5,0.5";

        /// <summary>Its classname, the logic Down gives back, and its custom params in Sulake's furni data.</summary>
        private static readonly (string Name, string Was, string CustomParams)[] MAPPINGS =
        [
            ("fball_ball", FOOTBALL, FOOTBALL_PARAMS),
            ("fball_ball2", FOOTBALL, FOOTBALL_PARAMS),
            ("fball_ball3", FOOTBALL, FOOTBALL_PARAMS),
            ("fball_ball4", FOOTBALL, FOOTBALL_PARAMS),
            ("fball_ball5", FOOTBALL, FOOTBALL_PARAMS),
            ("fball_ball6", FOOTBALL, FOOTBALL_PARAMS),
            ("es_puck", HOCKEY_PUCK, "9,0,0.2,0.8"),
            ("bb_puck", BANZAI_PUCK, "6,1,0.5,0.0,0.8"),
            ("bw_bball", DEFAULT_LOGIC, "4,1,0.5,0.1"),
            ("yarn", DEFAULT_LOGIC, FOOTBALL_PARAMS),
            ("wildwest_weed", DEFAULT_LOGIC, FOOTBALL_PARAMS),
            ("xmas_c18_snowfootball", DEFAULT_LOGIC, FOOTBALL_PARAMS),
            ("wisp_c23_lilwisp", DEFAULT_LOGIC, FOOTBALL_PARAMS),
            ("disco_c26_glitterball", DEFAULT_LOGIC, FOOTBALL_PARAMS),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The puck first, while its old logic still names it.
            migrationBuilder.Sql(
                $"UPDATE `furniture_definitions` SET `extra_data` = '{StockFurnitureLogics.BANZAI_PUCK}' WHERE (`logic` = '{BANZAI_PUCK}' OR ({Named("bb_puck")} AND `logic` IN ('{DEFAULT_LOGIC}', '{PUSHABLE}'))) AND (`extra_data` IS NULL OR `extra_data` = '');"
            );

            foreach (var (name, _, customParams) in MAPPINGS)
            {
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{PUSHABLE}' WHERE {Named(name)} AND `logic` IN ('{DEFAULT_LOGIC}', {OLD_LOGICS});"
                );
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `custom_params` = '{customParams}' WHERE {Named(name)} AND `logic` = '{PUSHABLE}' AND (`custom_params` IS NULL OR `custom_params` = '');"
                );
            }

            migrationBuilder.Sql(
                $"UPDATE `furniture_definitions` SET `logic` = '{PUSHABLE}' WHERE `logic` IN ({OLD_LOGICS});"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, was, _) in MAPPINGS)
                if (was != FOOTBALL)
                    migrationBuilder.Sql(
                        $"UPDATE `furniture_definitions` SET `logic` = '{was}' WHERE {Named(name)} AND `logic` = '{PUSHABLE}';"
                    );

            // Whatever else is a pushable was a football, by its name or by a hotel's choice.
            migrationBuilder.Sql(
                $"UPDATE `furniture_definitions` SET `logic` = '{FOOTBALL}' WHERE `logic` = '{PUSHABLE}';"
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
