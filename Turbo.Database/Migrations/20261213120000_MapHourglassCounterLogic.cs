using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives the Hourglass Counter (<c>wf_upcounter2</c>) the <c>hourglass_counter</c> logic.
    /// It had the Small Wired Counter's (<c>up_counter</c>), whose state is the seconds counted;
    /// the hourglass has no digits, and its state is where its clock is (0 at rest, 1 running,
    /// 2 held). A definition is matched by its name or a colour variant of it (<c>name*1</c>).
    /// Only a definition on the default logic, on <c>up_counter</c> or on the logic of its
    /// classname is changed, so running it again changes nothing and staff choices stand. The
    /// seconds a placed hourglass kept as its state are put to 0 by the logic when its room
    /// loads.
    /// <para>
    /// Down puts the definition back on <c>up_counter</c>. Data only: the model is unchanged, so
    /// there is no designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261213120000_MapHourglassCounterLogic")]
    public partial class MapHourglassCounterLogic : Migration
    {
        private const string NAME = "wf_upcounter2";
        private const string DEFAULT_LOGIC = "default_floor";
        private const string UP_COUNTER = "up_counter";
        private const string HOURGLASS_COUNTER = "hourglass_counter";

        /// <summary>
        /// The definition by its name, or a colour variant of it (<c>name*1</c>): what comes
        /// before its <c>*</c> is the name. <c>SUBSTR</c> rather than <c>LIKE</c>, where the
        /// name's <c>_</c> would match any character.
        /// </summary>
        private static readonly string NAMED =
            $"(`name` = '{NAME}' OR SUBSTR(`name`, 1, {NAME.Length + 1}) = '{NAME}*')";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"UPDATE `furniture_definitions` SET `logic` = '{HOURGLASS_COUNTER}' WHERE {NAMED} AND `logic` IN ('{DEFAULT_LOGIC}', '{UP_COUNTER}', '{NAME}');"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"UPDATE `furniture_definitions` SET `logic` = '{UP_COUNTER}' WHERE {NAMED} AND `logic` = '{HOURGLASS_COUNTER}';"
            );
        }
    }
}
