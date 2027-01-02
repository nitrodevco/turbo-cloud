using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// A clothing piece of the hotel's own gets a name (<c>figure_sets.name</c>), which a content
    /// pack calls it by: its number is this hotel's alone. Those the hotel has already are named
    /// for the bundle they are drawn from, and one no bundle draws as clothing; Habbo's have none.
    /// </summary>
    public partial class NameClothingPieces : Migration
    {
        /// <summary>A piece, as <c>habbo_figure_records.kind</c> writes it.</summary>
        private const int PIECE = 2;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder
                .AddColumn<string>(
                    name: "name",
                    table: "figure_sets",
                    type: "varchar(160)",
                    maxLength: 160,
                    nullable: true
                )
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.Sql(
                $"""
                UPDATE `figure_sets` s
                LEFT JOIN (
                    SELECT l.`set_id`, MIN(p.`library`) AS `library`
                    FROM `figure_set_parts` l
                    JOIN `figure_parts` p ON p.`id` = l.`part_id`
                    WHERE p.`library` IS NOT NULL
                    GROUP BY l.`set_id`
                ) d ON d.`set_id` = s.`id`
                LEFT JOIN `habbo_figure_records` h
                    ON h.`kind` = {PIECE} AND h.`figure_id` = s.`id`
                SET s.`name` = CONCAT(COALESCE(LOWER(d.`library`), 'clothing'), '-', s.`id`)
                WHERE h.`id` IS NULL;
                """
            );

            migrationBuilder.CreateIndex(
                name: "IX_figure_sets_name",
                table: "figure_sets",
                column: "name",
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_figure_sets_name", table: "figure_sets");

            migrationBuilder.DropColumn(name: "name", table: "figure_sets");
        }
    }
}
