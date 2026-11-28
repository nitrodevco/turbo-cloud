using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// A figure set a player owns keeps the number and series size of the limited clothing furni
    /// it was bound from, for the collectibles the room's user packets list
    /// (<c>avatar_collectibles</c>). Both default to 0, "not numbered": every row there is stays
    /// as it was.
    /// </summary>
    public partial class AddFigureSetSerialNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "serial_number",
                table: "player_figure_sets",
                type: "int",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<int>(
                name: "series_size",
                table: "player_figure_sets",
                type: "int",
                nullable: false,
                defaultValue: 0
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "serial_number", table: "player_figure_sets");

            migrationBuilder.DropColumn(name: "series_size", table: "player_figure_sets");
        }
    }
}
