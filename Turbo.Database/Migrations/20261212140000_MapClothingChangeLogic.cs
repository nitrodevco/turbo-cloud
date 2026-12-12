using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives Habbo's football gate (<c>fball_gate</c>, or a colour variant of it,
    /// <c>fball_gate*1</c>) the <c>clothing_change</c> logic, which is what the gamedata import
    /// gives a new definition from its client logic, <c>furniture_clothing_change</c>. The room
    /// gave a gate left on the default logic that logic by its classname; it no longer does, so
    /// such a definition would be plain furniture. Only a definition still on the default logic
    /// is changed, so running it again changes nothing and staff choices stand.
    /// <para>
    /// Down puts the gate back on the default logic, whether or not this migration moved it:
    /// nothing records which. Data only: the model is unchanged, so there is no designer
    /// snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261212140000_MapClothingChangeLogic")]
    public partial class MapClothingChangeLogic : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string LOGIC = "clothing_change";

        // SUBSTR rather than LIKE, where the name's _ would match any character.
        private const string NAMED =
            "(`name` = 'fball_gate' OR SUBSTR(`name`, 1, 11) = 'fball_gate*')";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(
                $"UPDATE `furniture_definitions` SET `logic` = '{LOGIC}' WHERE {NAMED} AND `logic` = '{DEFAULT_LOGIC}';"
            );

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql(
                $"UPDATE `furniture_definitions` SET `logic` = '{DEFAULT_LOGIC}' WHERE {NAMED} AND `logic` = '{LOGIC}';"
            );
    }
}
