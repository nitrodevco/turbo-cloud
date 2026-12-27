using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The purchases whose goods are not handed over yet, so a price is never taken for nothing
/// (<c>OpenChargeEntity</c>).
/// </summary>
public partial class AddOpenCharges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .CreateTable(
                name: "open_charges",
                columns: table => new
                {
                    operation_id = table
                        .Column<string>(type: "varchar(160)", maxLength: 160, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    player_id = table.Column<int>(type: "int", nullable: false),
                    cause = table
                        .Column<string>(type: "varchar(48)", maxLength: 48, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    cause_ref = table
                        .Column<string>(type: "varchar(64)", maxLength: 64, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    actor = table.Column<int>(type: "int", nullable: false),
                    first_seq = table.Column<short>(type: "smallint", nullable: false),
                    price = table
                        .Column<string>(type: "text", maxLength: 512, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    owed = table
                        .Column<string>(type: "text", maxLength: 512, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    handed_over = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    attempted_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_open_charges", x => x.operation_id);
                    table.ForeignKey(
                        name: "FK_open_charges_players_player_id",
                        column: x => x.player_id,
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_open_charges_attempted_at",
            table: "open_charges",
            column: "attempted_at"
        );

        migrationBuilder.CreateIndex(
            name: "IX_open_charges_player_id",
            table: "open_charges",
            column: "player_id"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "open_charges");
    }
}
