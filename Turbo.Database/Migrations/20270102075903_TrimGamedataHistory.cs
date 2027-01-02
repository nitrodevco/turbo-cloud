using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// What a change set says of the changes it had once they are deleted for their age: how many, and
/// of which types. Null for every set that has them, which is all of them until the first cleanup.
/// </summary>
public partial class TrimGamedataHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "trimmed_change_count",
            table: "gamedata_change_sets",
            type: "int",
            nullable: true
        );

        migrationBuilder.AddColumn<int>(
            name: "trimmed_record_types",
            table: "gamedata_change_sets",
            type: "int",
            nullable: true
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "trimmed_change_count", table: "gamedata_change_sets");

        migrationBuilder.DropColumn(name: "trimmed_record_types", table: "gamedata_change_sets");
    }
}
