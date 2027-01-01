using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The recycler's prize table as rows: its levels with their odds (<c>RecyclerLevelEntity</c>)
/// and the furni of each (<c>RecyclerPrizeEntity</c>), where it was a list in the server's
/// settings with a table in code behind it. Both start empty, so the recycler is closed until the
/// hotel has the table of <c>scripts/sql/fresh-start/recycler.sql</c> or levels of its own; a hotel
/// that had set <c>Turbo:Catalog:Recycler:PrizeLevels</c> enters them again
/// (<c>docs/upgrading.md</c>).
/// </summary>
public partial class AddRecyclerPrizes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .CreateTable(
                name: "recycler_levels",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    level = table.Column<int>(type: "int", nullable: false),
                    odds = table.Column<int>(type: "int", nullable: false),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recycler_levels", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "recycler_prizes",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    level = table.Column<int>(type: "int", nullable: false),
                    furni = table
                        .Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_recycler_prizes", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_recycler_levels_level",
            table: "recycler_levels",
            column: "level",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_recycler_prizes_level_furni",
            table: "recycler_prizes",
            columns: new[] { "level", "furni" },
            unique: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "recycler_levels");

        migrationBuilder.DropTable(name: "recycler_prizes");
    }
}
