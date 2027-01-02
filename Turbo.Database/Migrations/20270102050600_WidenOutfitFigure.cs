using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <inheritdoc />
    public partial class WidenOutfitFigure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            Resize(migrationBuilder, from: 100, to: 279);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            Resize(migrationBuilder, from: 279, to: 100);

        /// <summary>A saved outfit holds as long a figure as a player may wear.</summary>
        private static void Resize(MigrationBuilder migrationBuilder, int from, int to) =>
            migrationBuilder
                .AlterColumn<string>(
                    name: "figure",
                    table: "player_outfits",
                    type: $"varchar({to})",
                    maxLength: to,
                    nullable: false,
                    oldClrType: typeof(string),
                    oldType: $"varchar({from})",
                    oldMaxLength: from
                )
                .Annotation("MySql:CharSet", "utf8mb4")
                .OldAnnotation("MySql:CharSet", "utf8mb4");
    }
}
