using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives Habbo's counters, one <c>furniture_counter_clock</c> to the client, the three logics
    /// the server has for them: <c>up_counter</c> (counts up, runs no game), <c>game_up_counter</c>
    /// (counts up, runs the room's game) and <c>game_timer</c> (counts down from a time of its
    /// own, runs the room's game). Before, each wired counter was a logic under its own
    /// classname, the two upward football counters were <c>game_upcounter</c>, and the timers
    /// were told by their classnames when a room loaded, their <c>logic</c> column left at the
    /// default. A definition is matched by its name or a colour variant of it (<c>name*1</c>).
    /// Only a definition on the default logic, on the logic it had before, or already on its
    /// own, is changed, so running it again changes nothing and staff choices stand.
    /// <para>
    /// A timer's times are its definition's custom params now ("30,60,120,180,300,600" in
    /// Sulake's furni data), where they were written in the server; a timer with none gets
    /// those.
    /// </para>
    /// <para>
    /// Down puts each definition back on the logic it had, the timers on the default one. The
    /// custom params stay: nothing records which were empty, and they are Sulake's own.
    /// Data only: the model is unchanged, so there is no designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261212120000_ConsolidateCounterLogics")]
    public partial class ConsolidateCounterLogics : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string UP_COUNTER = "up_counter";
        private const string GAME_UP_COUNTER = "game_up_counter";
        private const string GAME_TIMER = "game_timer";
        private const string TIMER_DURATIONS = "30,60,120,180,300,600";

        /// <summary>Its classname, its logic, and the logic it had before, which Down gives back.</summary>
        private static readonly (string Name, string Logic, string Was)[] MAPPINGS =
        [
            ("wf_upcounter1", UP_COUNTER, "wf_upcounter1"),
            ("wf_upcounter2", UP_COUNTER, "wf_upcounter2"),
            ("wf_game_upcounter1", GAME_UP_COUNTER, "wf_game_upcounter1"),
            ("wf_game_upcounter2", GAME_UP_COUNTER, "wf_game_upcounter2"),
            ("fball_c26_counterup", GAME_UP_COUNTER, "game_upcounter"),
            ("fball_c26_standlesscounterup", GAME_UP_COUNTER, "game_upcounter"),
            ("bb_counter", GAME_TIMER, DEFAULT_LOGIC),
            ("es_counter", GAME_TIMER, DEFAULT_LOGIC),
            ("fball_counter", GAME_TIMER, DEFAULT_LOGIC),
            ("fball_c26_standlesscounter", GAME_TIMER, DEFAULT_LOGIC),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, logic, was) in MAPPINGS)
            {
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{logic}' WHERE {Named(name)} AND `logic` IN ('{DEFAULT_LOGIC}', '{was}', '{logic}');"
                );

                if (logic == GAME_TIMER)
                    migrationBuilder.Sql(
                        $"UPDATE `furniture_definitions` SET `custom_params` = '{TIMER_DURATIONS}' WHERE {Named(name)} AND `logic` = '{logic}' AND (`custom_params` IS NULL OR `custom_params` = '');"
                    );
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, logic, was) in MAPPINGS)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{was}' WHERE {Named(name)} AND `logic` = '{logic}';"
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
