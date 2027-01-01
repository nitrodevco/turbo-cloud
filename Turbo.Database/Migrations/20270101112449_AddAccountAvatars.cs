using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// Client build 153's several avatars for one person: the player whose account another avatar is in
/// (<c>players.account_player_id</c>). Null for every row there is, so each is an account of its
/// own, as it was.
/// </summary>
public partial class AddAccountAvatars : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "account_player_id",
            table: "players",
            type: "int",
            nullable: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_players_account_player_id",
            table: "players",
            column: "account_player_id"
        );

        migrationBuilder.AddForeignKey(
            name: "FK_players_players_account_player_id",
            table: "players",
            column: "account_player_id",
            principalTable: "players",
            principalColumn: "id",
            onDelete: ReferentialAction.SetNull
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_players_players_account_player_id",
            table: "players"
        );

        migrationBuilder.DropIndex(name: "IX_players_account_player_id", table: "players");

        migrationBuilder.DropColumn(name: "account_player_id", table: "players");
    }
}
