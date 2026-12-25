using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// What each kept build of a gamedata file was made from (<c>GamedataBuildEntity.MadeFrom</c>);
/// null for the builds there are, so each file is built once more and then found again.
/// </summary>
public partial class AddGamedataBuildMadeFrom : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder
            .AddColumn<string>(
                name: "made_from",
                table: "gamedata_builds",
                type: "varchar(40)",
                maxLength: 40,
                nullable: true
            )
            .Annotation("MySql:CharSet", "utf8mb4");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "made_from", table: "gamedata_builds");
    }
}
