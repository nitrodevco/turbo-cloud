using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// What a player picked to reach on an achievement resolution furni, and by when: one row per
/// furni (<c>PlayerResolutionEntity</c>). New and empty.
/// </summary>
public partial class AddPlayerResolutions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .CreateTable(
                name: "player_resolutions",
                columns: table => new
                {
                    item_id = table.Column<int>(type: "int", nullable: false),
                    player_id = table.Column<int>(type: "int", nullable: false),
                    achievement_id = table.Column<int>(type: "int", nullable: false),
                    level = table.Column<int>(type: "int", nullable: false),
                    badge_code = table
                        .Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ends_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    reached_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_player_resolutions", x => x.item_id);
                    table.ForeignKey(
                        name: "FK_player_resolutions_furniture_item_id",
                        column: x => x.item_id,
                        principalTable: "furniture",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_player_resolutions_players_player_id",
                        column: x => x.player_id,
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_player_resolutions_player_id_achievement_id",
            table: "player_resolutions",
            columns: new[] { "player_id", "achievement_id" }
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "player_resolutions");
    }
}
