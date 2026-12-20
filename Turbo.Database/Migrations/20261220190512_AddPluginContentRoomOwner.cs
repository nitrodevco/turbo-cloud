using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// Whose a plugin's rooms become (<c>PluginContentEntity.RoomOwner</c>): the player staff named
/// as they installed it, kept so a room that waited for its furni, or one a later version adds,
/// becomes the same player's. Null for every plugin there is: none has given a room yet.
/// </summary>
public partial class AddPluginContentRoomOwner : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .AddColumn<string>(
                name: "room_owner",
                table: "plugin_content",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true
            )
            .Annotation("MySql:CharSet", "utf8mb4");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "room_owner", table: "plugin_content");
    }
}
