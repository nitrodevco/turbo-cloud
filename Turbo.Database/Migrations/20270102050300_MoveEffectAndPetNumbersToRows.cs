using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// An avatar effect and a pet type become rows of their own (<c>avatar_effects</c>,
/// <c>pet_types</c>), each under the number it has, where the numbers that load a bundle were a
/// list on the bundle's row (<c>asset_bundles.ids</c>). No number changes, so every effect a
/// player owns, every pet and every breed means what it did.
/// <list type="bullet">
/// <item>An effect bundle is one effect: the first number of its list, under the first bundle by
/// name where two list one. The client loads a library for the first effect its map lists it
/// under and skips it for any other, so a second number never drew anything.</item>
/// <item>A pet type is a place in the hotel's published list (<c>renderer.petTypes</c>): each
/// place where a pet bundle is named is that bundle's type, which is also where a pet of the
/// hotel's own had its place and nowhere else.</item>
/// <item>A place of a pet bundle's own list that the published list names no pet at is that
/// bundle's type too (Habbo's gnome is 26 and 27). One the list names another pet at stays
/// that pet's.</item>
/// <item>A bundle's list came from Habbo's maps alone, so a row at a number its bundle's list
/// names is marked Habbo's (<c>habbo_id</c>), which is how a later sync finds it.</item>
/// <item>A length staff saved for an effect in the panel (<c>Turbo:Effects:DurationOverrides</c>)
/// moves to the effect's row. The settings this replaces go: that one, and the two highest
/// effect ids (<c>Turbo:Effects:MaxEffectId</c>, <c>Turbo:Wired:MaxEffectId</c>).</item>
/// <item><c>asset_bundles.map_entries</c> keeps only what is no numbered effect (a dance): a
/// numbered effect's entry is its row now, and a clothing library's were its parts' rows already.</item>
/// </list>
/// A library uploaded by the hotel had no list; the server reads its file the first time it
/// starts and gives it its row.
/// <para>
/// A migration that failed is run again from its first statement. The new tables are made
/// afresh each time and filled from the lists, which are dropped last; a run that finds the
/// lists gone stops at its first statement, before anything is dropped.
/// </para>
/// </summary>
public partial class MoveEffectAndPetNumbersToRows : Migration
{
    // asset_bundles.kind.
    private const int EFFECT_BUNDLE = 1;
    private const int PET_BUNDLE = 2;
    private const int FIGURE_BUNDLE = 3;

    // A bundle's list as the server wrote it: whole numbers between commas. Nine digits are all
    // that is read, which an int always holds.
    private const string A_LIST = "'^[0-9]{1,9}(,[0-9]{1,9})*$'";
    private const string A_NUMBER = "'^[0-9]{1,9}$'";

    private const string PET_TYPES_VARIABLE = "renderer.petTypes";
    private const string DURATIONS_SETTING = "Turbo:Effects:DurationOverrides";

    // The hotel's published list of pet types, or an empty one where its text does not read as
    // JSON: a JSON function fails the whole statement on text that is not.
    private const string PUBLISHED = "CASE WHEN JSON_VALID(v.`value`) THEN v.`value` ELSE '[]' END";

    // The lengths staff saved, by effect number, or none where the text does not read as JSON.
    private const string DURATIONS = "CASE WHEN JSON_VALID(s.`value`) THEN s.`value` ELSE '{}' END";

    private const string DIGITS =
        "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 "
        + "UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";

    // The tables this migration makes.
    private static readonly string[] MADE =
    [
        "avatar_effects",
        "pet_types",
        "asset_migration_numbers",
    ];

    // The settings the rows replace.
    private static readonly string[] SETTINGS_GONE =
    [
        DURATIONS_SETTING,
        "Turbo:Effects:MaxEffectId",
        "Turbo:Wired:MaxEffectId",
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Fails when the lists are gone, which is a run after this migration finished but was
        // not recorded: the rows below are then all there is, and must not be dropped.
        migrationBuilder.Sql("SELECT `ids` FROM `asset_bundles` LIMIT 1;");

        foreach (var table in MADE)
            migrationBuilder.Sql($"DROP TABLE IF EXISTS `{table}`;");

        migrationBuilder
            .CreateTable(
                name: "avatar_effects",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false),
                    library = table
                        .Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    habbo_id = table.Column<int>(type: "int", nullable: true),
                    duration_seconds = table.Column<int>(type: "int", nullable: true),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_avatar_effects", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "pet_types",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false),
                    library = table
                        .Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    habbo_id = table.Column<int>(type: "int", nullable: true),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pet_types", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_avatar_effects_habbo_id",
            table: "avatar_effects",
            column: "habbo_id",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_avatar_effects_library",
            table: "avatar_effects",
            column: "library",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_pet_types_habbo_id",
            table: "pet_types",
            column: "habbo_id",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_pet_types_library",
            table: "pet_types",
            column: "library"
        );

        // The places in a list, to read one row by row: 0 to 9999, far past the longest (Habbo
        // has some tens of pet types).
        migrationBuilder.Sql(
            "CREATE TABLE `asset_migration_numbers` (`n` int NOT NULL PRIMARY KEY);"
        );
        migrationBuilder.Sql(
            $"""
            INSERT INTO `asset_migration_numbers` (`n`)
            SELECT a.d + 10 * b.d + 100 * c.d + 1000 * e.d
            FROM {DIGITS} a CROSS JOIN {DIGITS} b CROSS JOIN {DIGITS} c CROSS JOIN {DIGITS} e;
            """
        );

        // An effect bundle's effect: the first number of its list, and the first bundle by name
        // where two bundles list one. Zero is no effect. A list is cast only inside the CASE
        // that found it to be one: the server may weigh a condition on the number before the
        // one on the list, and a cast of text that is no number fails the whole statement.
        migrationBuilder.Sql(
            $"""
            INSERT INTO `avatar_effects` (`id`, `library`, `habbo_id`)
            SELECT f.`id`, MIN(f.`library`), f.`id`
            FROM (
                SELECT
                    b.`name` AS `library`,
                    CASE
                        WHEN b.`ids` REGEXP {A_LIST}
                            THEN CAST(SUBSTRING_INDEX(b.`ids`, ',', 1) AS SIGNED)
                        ELSE 0
                    END AS `id`
                FROM `asset_bundles` b
                WHERE b.`kind` = {EFFECT_BUNDLE}
            ) f
            WHERE f.`id` > 0
            GROUP BY f.`id`;
            """
        );

        // The lengths staff saved in the panel, kept whole as a map of effect number to seconds.
        migrationBuilder.Sql(
            $"""
            UPDATE `avatar_effects` e
            JOIN `server_settings` s ON s.`setting_path` = '{DURATIONS_SETTING}'
            SET e.`duration_seconds` =
                CASE WHEN {Duration()} REGEXP {A_NUMBER} THEN CAST({Duration()} AS SIGNED) END
            WHERE {Duration()} REGEXP {A_NUMBER};
            """
        );

        // The hotel's published list first, as a place it set stays as it set it: each place
        // where a pet bundle is named is that bundle's type, and Habbo's where the bundle's own
        // list names the place too.
        migrationBuilder.Sql(
            $"""
            INSERT INTO `pet_types` (`id`, `library`, `habbo_id`)
            SELECT
                n.`n`,
                MIN(b.`name`),
                MAX(CASE WHEN FIND_IN_SET(n.`n`, b.`ids`) > 0 THEN n.`n` END)
            FROM `gamedata_variables` v
            JOIN `asset_migration_numbers` n ON n.`n` < JSON_LENGTH({PUBLISHED})
            JOIN `asset_bundles` b
                ON b.`kind` = {PET_BUNDLE} AND b.`name` = {Published()}
            WHERE v.`variable_key` = '{PET_TYPES_VARIABLE}'
            GROUP BY n.`n`;
            """
        );

        // Then every place of a pet bundle's list that the published list did not give: a type
        // never published yet, under the first bundle by name where two list one. A place the
        // hotel's list names another pet at is left to it, also where the hotel has no bundle
        // of that pet; the next sync gives Habbo's a free one.
        migrationBuilder.Sql(
            $"""
            INSERT INTO `pet_types` (`id`, `library`, `habbo_id`)
            SELECT p.`id`, MIN(p.`library`), p.`id`
            FROM (
                SELECT
                    b.`name` AS `library`,
                    CASE
                        WHEN b.`ids` REGEXP {A_LIST}
                            THEN CAST(
                                SUBSTRING_INDEX(SUBSTRING_INDEX(b.`ids`, ',', n.`n` + 1), ',', -1)
                                AS SIGNED
                            )
                    END AS `id`
                FROM `asset_bundles` b
                JOIN `asset_migration_numbers` n
                    ON n.`n` <= CHAR_LENGTH(b.`ids`) - CHAR_LENGTH(REPLACE(b.`ids`, ',', ''))
                WHERE b.`kind` = {PET_BUNDLE}
            ) p
            LEFT JOIN `pet_types` t ON t.`id` = p.`id`
            WHERE p.`id` IS NOT NULL
                AND t.`id` IS NULL
                AND NOT EXISTS (
                    SELECT 1
                    FROM `gamedata_variables` v
                    WHERE v.`variable_key` = '{PET_TYPES_VARIABLE}'
                        AND JSON_TYPE({PublishedAt("p.`id`")}) = 'STRING'
                        AND JSON_UNQUOTE({PublishedAt("p.`id`")}) <> ''
                )
            GROUP BY p.`id`;
            """
        );

        migrationBuilder.Sql("DROP TABLE IF EXISTS `asset_migration_numbers`;");

        // What is left in map_entries is what no row says: a dance library's entries.
        migrationBuilder.Sql(
            $"""
            UPDATE `asset_bundles`
            SET `map_entries` = NULL
            WHERE `map_entries` IS NOT NULL
                AND (`kind` = {FIGURE_BUNDLE} OR (`kind` = {EFFECT_BUNDLE} AND `ids` IS NOT NULL));
            """
        );

        foreach (var setting in SETTINGS_GONE)
            migrationBuilder.Sql(
                $"DELETE FROM `server_settings` WHERE `setting_path` = '{setting}';"
            );

        migrationBuilder.DropColumn(name: "ids", table: "asset_bundles");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The lists are made again empty: the rows are not turned back into them.
        migrationBuilder.DropTable(name: "avatar_effects");

        migrationBuilder.DropTable(name: "pet_types");

        migrationBuilder
            .AddColumn<string>(
                name: "ids",
                table: "asset_bundles",
                type: "varchar(1024)",
                maxLength: 1024,
                nullable: true
            )
            .Annotation("MySql:CharSet", "utf8mb4");
    }

    /// <summary>The length the setting <c>s</c> holds for the effect <c>e</c>, as text; NULL where it has none.</summary>
    private static string Duration() =>
        $"JSON_UNQUOTE(JSON_EXTRACT({DURATIONS}, CONCAT('$.\"', e.`id`, '\"')))";

    /// <summary>The name at place <c>n</c> of the published list of the variable <c>v</c>.</summary>
    private static string Published() => $"JSON_UNQUOTE({PublishedAt("n.`n`")})";

    /// <summary>What the published list of the variable <c>v</c> has at a place; NULL past its end.</summary>
    private static string PublishedAt(string place) =>
        $"JSON_EXTRACT({PUBLISHED}, CONCAT('$[', {place}, ']'))";
}
