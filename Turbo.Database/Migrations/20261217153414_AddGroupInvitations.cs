using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The open group invitations (<c>GuildInvitationEntity</c>), new and empty, and three player
/// settings of client build 140: who may invite the player to a group (friends), their keyboard
/// (QWERTY) and how loud wired sounds are (100). Players who are there already get the defaults.
/// </summary>
public partial class AddGroupInvitations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "group_invitation_mode",
            table: "player_settings",
            type: "int",
            nullable: false,
            defaultValue: 0
        );

        migrationBuilder.AddColumn<int>(
            name: "keyboard_layout",
            table: "player_settings",
            type: "int",
            nullable: false,
            defaultValue: 0
        );

        migrationBuilder.AddColumn<int>(
            name: "wired_volume",
            table: "player_settings",
            type: "int",
            nullable: false,
            defaultValue: 100
        );

        migrationBuilder
            .CreateTable(
                name: "guild_invitations",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    guild_id = table.Column<int>(type: "int", nullable: false),
                    player_id = table.Column<int>(type: "int", nullable: false),
                    inviter_id = table.Column<int>(type: "int", nullable: true),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guild_invitations", x => x.id);
                    table.ForeignKey(
                        name: "FK_guild_invitations_guilds_guild_id",
                        column: x => x.guild_id,
                        principalTable: "guilds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_guild_invitations_players_inviter_id",
                        column: x => x.inviter_id,
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_guild_invitations_players_player_id",
                        column: x => x.player_id,
                        principalTable: "players",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_guild_invitations_guild_id_player_id",
            table: "guild_invitations",
            columns: new[] { "guild_id", "player_id" },
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_guild_invitations_inviter_id",
            table: "guild_invitations",
            column: "inviter_id"
        );

        migrationBuilder.CreateIndex(
            name: "IX_guild_invitations_player_id",
            table: "guild_invitations",
            column: "player_id"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "guild_invitations");

        migrationBuilder.DropColumn(name: "group_invitation_mode", table: "player_settings");

        migrationBuilder.DropColumn(name: "keyboard_layout", table: "player_settings");

        migrationBuilder.DropColumn(name: "wired_volume", table: "player_settings");
    }
}
