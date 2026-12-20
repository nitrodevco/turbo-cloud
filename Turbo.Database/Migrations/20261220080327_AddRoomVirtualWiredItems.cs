using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// A room's virtual wired items (<c>RoomVirtualWiredItemEntity</c>): the wired boxes, antennas
/// and Links that run in it without a furni being placed.
/// </summary>
public partial class AddRoomVirtualWiredItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .CreateTable(
                name: "room_virtual_wired_items",
                columns: table => new
                {
                    room_id = table.Column<int>(type: "int", nullable: false),
                    item_id = table.Column<int>(type: "int", nullable: false),
                    stack_id = table.Column<int>(type: "int", nullable: false),
                    position = table.Column<int>(type: "int", nullable: false),
                    definition_id = table.Column<int>(type: "int", nullable: false),
                    player_id = table.Column<int>(type: "int", nullable: false),
                    extra_data = table
                        .Column<string>(type: "longtext", maxLength: 512, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_room_virtual_wired_items", x => new
                    {
                        x.room_id,
                        x.item_id,
                    });
                    table.ForeignKey(
                        name: "FK_room_virtual_wired_items_furniture_definitions_definition_id",
                        column: x => x.definition_id,
                        principalTable: "furniture_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_room_virtual_wired_items_players_player_id",
                        column: x => x.player_id,
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_room_virtual_wired_items_rooms_room_id",
                        column: x => x.room_id,
                        principalTable: "rooms",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_room_virtual_wired_items_definition_id",
            table: "room_virtual_wired_items",
            column: "definition_id"
        );

        migrationBuilder.CreateIndex(
            name: "IX_room_virtual_wired_items_player_id",
            table: "room_virtual_wired_items",
            column: "player_id"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "room_virtual_wired_items");
    }
}
