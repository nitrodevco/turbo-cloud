using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The setup link of the hotel's owner is nobody's until they have picked their username on it
/// (<c>AdminSetupLinkEntity.PlayerEntityId</c>).
/// </summary>
public partial class LetASetupLinkBeNobodys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<int>(
            name: "player_id",
            table: "admin_setup_links",
            type: "int",
            nullable: true,
            oldClrType: typeof(int),
            oldType: "int"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Links nobody has opened yet, which the column can't hold any more: a new one is one command.
        migrationBuilder.Sql("DELETE FROM `admin_setup_links` WHERE `player_id` IS NULL;");

        migrationBuilder.AlterColumn<int>(
            name: "player_id",
            table: "admin_setup_links",
            type: "int",
            nullable: false,
            defaultValue: 0,
            oldClrType: typeof(int),
            oldType: "int",
            oldNullable: true
        );
    }
}
