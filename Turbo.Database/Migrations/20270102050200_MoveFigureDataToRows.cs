using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// The hotel's figure data becomes rows of its own - palettes, colours, kinds of clothing,
/// pieces with their parts, and the parts a library draws - where it was one JSON record each
/// (<c>gamedata_figure_records</c>). Every colour, piece and part keeps the number it has, so
/// every saved figure fits as it did; the one exception is a colour whose number another
/// palette's colour has too, which gets one of the hotel's own (from 5000), as a figure names a
/// colour by its number alone from here on.
/// <list type="bullet">
/// <item>A part is a row once, whoever names it: the pieces that draw it refer to that row.</item>
/// <item>The parts Habbo's figure map listed under a clothing library (<c>asset_bundles.map_entries</c>)
/// are that library's, the first library by name where Habbo lists one under two. A library of
/// the hotel's own had no entries kept; the server reads its file the first time it starts.</item>
/// <item>The parts Habbo's records name are marked Habbo's (<c>habbo_id</c>), which is how a
/// later release finds them.</item>
/// <item>Habbo's record of a colour or a piece is told which row it became
/// (<c>habbo_figure_records.figure_id</c>).</item>
/// </list>
/// The clothing libraries' <c>map_entries</c> are left as they are, and nothing reads them
/// after this.
/// <para>
/// A migration that failed is run again from its first statement. The new tables are made
/// afresh each time and filled from the records, which are dropped last; a run that finds the
/// records gone stops at its first statement, before anything is dropped.
/// </para>
/// </summary>
public partial class MoveFigureDataToRows : Migration
{
    // gamedata_figure_records.kind and habbo_figure_records.kind.
    private const int COLOR = 0;
    private const int SET_TYPE = 1;
    private const int SET = 2;

    // asset_bundles.kind: a clothing library.
    private const int FIGURE_BUNDLE = 3;

    // A record's fields, or an empty object where its text does not read as JSON: a JSON
    // function fails the whole statement on text that is not. Such a record was no part of the
    // figure data before either.
    private const string RECORD = "CASE WHEN JSON_VALID(r.`data`) THEN r.`data` ELSE '{}' END";

    private const string ENTRIES =
        "CASE WHEN JSON_VALID(b.`map_entries`) THEN b.`map_entries` ELSE '[]' END";

    // A key that is a number, and a colour's key (palette/id): nine digits are all that is read,
    // which an int always holds.
    private const string A_NUMBER = "'^[0-9]{1,9}$'";
    private const string A_COLOR_KEY = "'^[0-9]{1,9}/[0-9]{1,9}$'";

    private const string DIGITS =
        "(SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 "
        + "UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9)";

    // The tables this migration makes, those that refer to another first.
    private static readonly string[] MADE =
    [
        "figure_set_parts",
        "figure_sets",
        "figure_set_types",
        "figure_colors",
        "figure_palettes",
        "figure_parts",
        "figure_migration_numbers",
        "figure_migration_colors",
        "figure_migration_moved_colors",
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Fails when the records are gone, which is a run after this migration finished but
        // was not recorded: the rows below are then all there is, and must not be dropped.
        migrationBuilder.Sql("SELECT 1 FROM `gamedata_figure_records` LIMIT 1;");

        foreach (var table in MADE)
            migrationBuilder.Sql($"DROP TABLE IF EXISTS `{table}`;");

        migrationBuilder
            .CreateTable(
                name: "figure_palettes",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_figure_palettes", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "figure_parts",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    type = table
                        .Column<string>(type: "varchar(8)", maxLength: 8, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    part_id = table.Column<int>(type: "int", nullable: false),
                    library = table
                        .Column<string>(type: "varchar(128)", maxLength: 128, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    file_id = table.Column<int>(type: "int", nullable: true),
                    habbo_id = table.Column<int>(type: "int", nullable: true),
                    listed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_figure_parts", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "figure_sets",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false),
                    type = table
                        .Column<string>(type: "varchar(8)", maxLength: 8, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    gender = table
                        .Column<string>(type: "varchar(1)", maxLength: 1, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    club = table.Column<int>(type: "int", nullable: false),
                    colorable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    selectable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    preselectable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    sellable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    hidden_layers = table
                        .Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    name = table
                        .Column<string>(type: "varchar(160)", maxLength: 160, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_figure_sets", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "figure_colors",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false),
                    palette_id = table.Column<int>(type: "int", nullable: false),
                    sort_index = table.Column<int>(type: "int", nullable: false),
                    club = table.Column<int>(type: "int", nullable: false),
                    selectable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    hex = table
                        .Column<string>(type: "varchar(6)", maxLength: 6, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_figure_colors", x => x.id);
                    table.ForeignKey(
                        name: "FK_figure_colors_figure_palettes_palette_id",
                        column: x => x.palette_id,
                        principalTable: "figure_palettes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "figure_set_types",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    type = table
                        .Column<string>(type: "varchar(8)", maxLength: 8, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    palette_id = table.Column<int>(type: "int", nullable: false),
                    mand_m_0 = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    mand_f_0 = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    mand_m_1 = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    mand_f_1 = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_figure_set_types", x => x.id);
                    table.ForeignKey(
                        name: "FK_figure_set_types_figure_palettes_palette_id",
                        column: x => x.palette_id,
                        principalTable: "figure_palettes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder
            .CreateTable(
                name: "figure_set_parts",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    set_id = table.Column<int>(type: "int", nullable: false),
                    part_id = table.Column<int>(type: "int", nullable: false),
                    position = table.Column<int>(type: "int", nullable: false),
                    colorable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    layer_index = table.Column<int>(type: "int", nullable: false),
                    color_index = table.Column<int>(type: "int", nullable: false),
                    palette_map_id = table.Column<int>(type: "int", nullable: true),
                    breed = table.Column<int>(type: "int", nullable: true),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_figure_set_parts", x => x.id);
                    table.ForeignKey(
                        name: "FK_figure_set_parts_figure_parts_part_id",
                        column: x => x.part_id,
                        principalTable: "figure_parts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict
                    );
                    table.ForeignKey(
                        name: "FK_figure_set_parts_figure_sets_set_id",
                        column: x => x.set_id,
                        principalTable: "figure_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_figure_colors_palette_id",
            table: "figure_colors",
            column: "palette_id"
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_parts_library",
            table: "figure_parts",
            column: "library"
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_parts_type_habbo_id",
            table: "figure_parts",
            columns: new[] { "type", "habbo_id" }
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_parts_type_part_id",
            table: "figure_parts",
            columns: new[] { "type", "part_id" },
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_set_parts_part_id",
            table: "figure_set_parts",
            column: "part_id"
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_set_parts_set_id_position",
            table: "figure_set_parts",
            columns: new[] { "set_id", "position" }
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_set_types_palette_id",
            table: "figure_set_types",
            column: "palette_id"
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_set_types_type",
            table: "figure_set_types",
            column: "type",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_sets_name",
            table: "figure_sets",
            column: "name",
            unique: true
        );

        migrationBuilder.CreateIndex(
            name: "IX_figure_sets_type",
            table: "figure_sets",
            column: "type"
        );

        // The places in a list, to read a JSON array row by row: 0 to 9999, far past the longest
        // (a library lists some hundreds of parts, a piece some tens).
        migrationBuilder.Sql(
            "CREATE TABLE `figure_migration_numbers` (`n` int NOT NULL PRIMARY KEY);"
        );
        migrationBuilder.Sql(
            $"""
            INSERT INTO `figure_migration_numbers` (`n`)
            SELECT a.d + 10 * b.d + 100 * c.d + 1000 * e.d
            FROM {DIGITS} a CROSS JOIN {DIGITS} b CROSS JOIN {DIGITS} c CROSS JOIN {DIGITS} e;
            """
        );

        migrationBuilder.Sql(
            $"""
            INSERT INTO `figure_palettes` (`id`)
            SELECT p.`id` FROM (
                SELECT {Number("$.palette")} AS `id` FROM `gamedata_figure_records` r
                WHERE r.`kind` = {COLOR}
                UNION
                SELECT {Number("$.paletteid")} FROM `gamedata_figure_records` r
                WHERE r.`kind` = {SET_TYPE}
            ) p
            WHERE p.`id` IS NOT NULL;
            """
        );

        // The colours as they are, then the number each gets: its own, unless a colour of a
        // palette before its own has that number.
        migrationBuilder.Sql(
            """
            CREATE TABLE `figure_migration_colors` (
                `palette` int NOT NULL,
                `id` int NOT NULL,
                `sort_index` int NOT NULL,
                `club` int NOT NULL,
                `selectable` tinyint(1) NOT NULL,
                `hex` varchar(6) NOT NULL,
                PRIMARY KEY (`palette`, `id`)
            );
            """
        );
        migrationBuilder.Sql(
            $"""
            INSERT IGNORE INTO `figure_migration_colors`
                (`palette`, `id`, `sort_index`, `club`, `selectable`, `hex`)
            SELECT
                {Number("$.palette")},
                {Number("$.id")},
                COALESCE({Number("$.index")}, 0),
                COALESCE({Number("$.club")}, 0),
                {Flag("$.selectable")},
                {Text("$.hex")}
            FROM `gamedata_figure_records` r
            WHERE r.`kind` = {COLOR}
                AND {Number("$.palette")} IS NOT NULL
                AND {Number("$.id")} IS NOT NULL
                AND {Text("$.hex")} IS NOT NULL;
            """
        );
        migrationBuilder.Sql(
            """
            CREATE TABLE `figure_migration_moved_colors` (
                `palette` int NOT NULL,
                `id` int NOT NULL,
                `new_id` int NOT NULL,
                PRIMARY KEY (`palette`, `id`)
            );
            """
        );
        migrationBuilder.Sql(
            """
            INSERT INTO `figure_migration_moved_colors` (`palette`, `id`, `new_id`)
            SELECT c.`palette`, c.`id`, highest.`id` + ROW_NUMBER() OVER (ORDER BY c.`palette`, c.`id`)
            FROM `figure_migration_colors` c
            CROSS JOIN (
                SELECT COALESCE(MAX(`id`), 4999) AS `id` FROM `figure_migration_colors`
                WHERE `id` BETWEEN 5000 AND 9999
            ) highest
            WHERE EXISTS (
                SELECT 1 FROM `figure_migration_colors` earlier
                WHERE earlier.`id` = c.`id` AND earlier.`palette` < c.`palette`
            );
            """
        );
        migrationBuilder.Sql(
            """
            INSERT INTO `figure_colors` (`id`, `palette_id`, `sort_index`, `club`, `selectable`, `hex`)
            SELECT COALESCE(m.`new_id`, c.`id`), c.`palette`, c.`sort_index`, c.`club`, c.`selectable`, c.`hex`
            FROM `figure_migration_colors` c
            LEFT JOIN `figure_migration_moved_colors` m
                ON m.`palette` = c.`palette` AND m.`id` = c.`id`;
            """
        );

        migrationBuilder.Sql(
            $"""
            INSERT IGNORE INTO `figure_set_types`
                (`type`, `palette_id`, `mand_m_0`, `mand_f_0`, `mand_m_1`, `mand_f_1`)
            SELECT
                {Text("$.type")},
                {Number("$.paletteid")},
                {Flag("$.mand_m_0")},
                {Flag("$.mand_f_0")},
                {Flag("$.mand_m_1")},
                {Flag("$.mand_f_1")}
            FROM `gamedata_figure_records` r
            WHERE r.`kind` = {SET_TYPE}
                AND {Text("$.type")} IS NOT NULL
                AND {Number("$.paletteid")} IS NOT NULL;
            """
        );

        // A piece's hidden layers are a list of part types, kept as one text with commas.
        migrationBuilder.Sql(
            $"""
            INSERT INTO `figure_sets`
                (`id`, `type`, `gender`, `club`, `colorable`, `selectable`, `preselectable`, `sellable`, `hidden_layers`)
            SELECT
                CAST(r.`record_key` AS SIGNED),
                {Text("$.type")},
                {Text("$.gender")},
                COALESCE({Number("$.club")}, 0),
                {Flag("$.colorable")},
                {Flag("$.selectable")},
                {Flag("$.preselectable")},
                {Flag("$.sellable")},
                LEFT(REPLACE(REPLACE(REPLACE(REPLACE(
                    COALESCE(JSON_EXTRACT({RECORD}, '$.hiddenlayers'), '[]'),
                    '[', ''), ']', ''), '"', ''), ' ', ''), 255)
            FROM `gamedata_figure_records` r
            WHERE {Piece()};
            """
        );

        // The parts Habbo's figure map lists under a library, each under the first that lists it.
        migrationBuilder.Sql(
            $"""
            INSERT INTO `figure_parts` (`type`, `part_id`, `library`, `file_id`, `habbo_id`, `listed`)
            SELECT e.`type`, e.`part_id`, MIN(e.`library`), e.`part_id`, e.`part_id`, 1
            FROM (
                SELECT
                    b.`name` AS `library`,
                    {Entry("type")} AS `type`,
                    {Whole(Entry("id"))} AS `part_id`
                FROM `asset_bundles` b
                JOIN `figure_migration_numbers` n ON n.`n` < JSON_LENGTH({ENTRIES})
                WHERE b.`kind` = {FIGURE_BUNDLE} AND b.`map_entries` IS NOT NULL
            ) e
            WHERE e.`part_id` IS NOT NULL AND CHAR_LENGTH(e.`type`) BETWEEN 1 AND 8
            GROUP BY e.`type`, e.`part_id`;
            """
        );

        // The parts Habbo's pieces name, which are Habbo's whether or not a library draws them
        // yet; then those only the hotel's own pieces name.
        migrationBuilder.Sql(PartsNamed("habbo_figure_records", habbo: true));
        migrationBuilder.Sql(PartsNamed("gamedata_figure_records", habbo: false));

        migrationBuilder.Sql(
            $"""
            INSERT INTO `figure_set_parts`
                (`set_id`, `part_id`, `position`, `colorable`, `layer_index`, `color_index`, `palette_map_id`, `breed`)
            SELECT
                CAST(r.`record_key` AS SIGNED),
                p.`id`,
                n.`n`,
                {Flag(Part("colorable"))},
                COALESCE({Whole(Part("index"))}, 0),
                COALESCE({Whole(Part("colorindex"))}, 0),
                {Whole(Part("palettemapid"))},
                {Whole(Part("breed"))}
            FROM `gamedata_figure_records` r
            JOIN `figure_migration_numbers` n ON n.`n` < JSON_LENGTH({RECORD}, '$.parts')
            JOIN `figure_parts` p
                ON p.`type` = {Part("type")} AND p.`part_id` = {Whole(Part("id"))}
            WHERE {Piece()};
            """
        );

        migrationBuilder.AddColumn<int>(
            name: "figure_id",
            table: "habbo_figure_records",
            type: "int",
            nullable: true
        );

        // The row Habbo's record of a piece became has its number; of a colour, its number or
        // the one it was given above. A key is read as a number only where it is one: under
        // strict mode a cast of anything else fails the statement, also on a row the WHERE
        // leaves out.
        migrationBuilder.Sql(
            $"""
            UPDATE `habbo_figure_records` h
            SET h.`figure_id` = {Whole("h.`record_key`")}
            WHERE h.`kind` = {SET};
            """
        );
        migrationBuilder.Sql(
            $"""
            UPDATE `habbo_figure_records` h
            LEFT JOIN `figure_migration_moved_colors` m
                ON m.`palette` = {Whole(KeyPiece(1))} AND m.`id` = {Whole(KeyPiece(-1))}
            SET h.`figure_id` = COALESCE(m.`new_id`, {Whole(KeyPiece(-1))})
            WHERE h.`kind` = {COLOR} AND h.`record_key` REGEXP {A_COLOR_KEY};
            """
        );

        // A piece of the hotel's own gets a name, which a content pack calls it by: its number is
        // this hotel's alone. It is named for the library it is drawn from, and one no library
        // draws as clothing.
        migrationBuilder.Sql(
            $"""
            UPDATE `figure_sets` s
            LEFT JOIN (
                SELECT l.`set_id`, MIN(p.`library`) AS `library`
                FROM `figure_set_parts` l
                JOIN `figure_parts` p ON p.`id` = l.`part_id`
                WHERE p.`library` IS NOT NULL
                GROUP BY l.`set_id`
            ) d ON d.`set_id` = s.`id`
            LEFT JOIN `habbo_figure_records` h ON h.`kind` = {SET} AND h.`figure_id` = s.`id`
            SET s.`name` = CONCAT(COALESCE(LOWER(d.`library`), 'clothing'), '-', s.`id`)
            WHERE h.`id` IS NULL;
            """
        );

        migrationBuilder.Sql("DROP TABLE IF EXISTS `figure_migration_moved_colors`;");
        migrationBuilder.Sql("DROP TABLE IF EXISTS `figure_migration_colors`;");
        migrationBuilder.Sql("DROP TABLE IF EXISTS `figure_migration_numbers`;");

        migrationBuilder.DropTable(name: "gamedata_figure_records");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The records are made again empty: the rows are not turned back into them.
        migrationBuilder.DropTable(name: "figure_colors");

        migrationBuilder.DropTable(name: "figure_set_parts");

        migrationBuilder.DropTable(name: "figure_set_types");

        migrationBuilder.DropTable(name: "figure_parts");

        migrationBuilder.DropTable(name: "figure_sets");

        migrationBuilder.DropTable(name: "figure_palettes");

        migrationBuilder.DropColumn(name: "figure_id", table: "habbo_figure_records");

        migrationBuilder
            .CreateTable(
                name: "gamedata_figure_records",
                columns: table => new
                {
                    id = table
                        .Column<int>(type: "int", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    created_at = table
                        .Column<DateTime>(type: "datetime(6)", nullable: false)
                        .Annotation(
                            "MySql:ValueGenerationStrategy",
                            MySqlValueGenerationStrategy.IdentityColumn
                        ),
                    data = table
                        .Column<string>(type: "longtext", maxLength: 512, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    record_group = table
                        .Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    record_key = table
                        .Column<string>(
                            type: "varchar(32)",
                            maxLength: 32,
                            nullable: false,
                            collation: "utf8mb4_bin"
                        )
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    kind = table.Column<int>(type: "int", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gamedata_figure_records", x => x.id);
                }
            )
            .Annotation("MySql:CharSet", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_gamedata_figure_records_kind_record_group",
            table: "gamedata_figure_records",
            columns: new[] { "kind", "record_group" }
        );

        migrationBuilder.CreateIndex(
            name: "IX_gamedata_figure_records_kind_record_key",
            table: "gamedata_figure_records",
            columns: new[] { "kind", "record_key" },
            unique: true
        );
    }

    /// <summary>A field of the record <c>r</c> as text; NULL where it has none.</summary>
    private static string Text(string path) => $"JSON_UNQUOTE(JSON_EXTRACT({RECORD}, '{path}'))";

    /// <summary>A field of the record <c>r</c> as a whole number; NULL where it has none or it is no number.</summary>
    private static string Number(string path) => Whole(Text(path));

    /// <summary>
    /// A text as a whole number, or NULL where it is none: converting 'abc' fails the whole
    /// statement under strict mode. Nine digits are all it reads, which an int always holds.
    /// </summary>
    private static string Whole(string text) =>
        $"CASE WHEN {text} REGEXP '^-?[0-9]{{1,9}}$' THEN CAST({text} AS SIGNED) END";

    /// <summary>The palette (1) or the number (-1) in the key of Habbo's record <c>h</c> of a colour, as text.</summary>
    private static string KeyPiece(int piece) => $"SUBSTRING_INDEX(h.`record_key`, '/', {piece})";

    /// <summary>A flag, from a field of the record <c>r</c> or from a text: on only where it says <c>true</c>.</summary>
    private static string Flag(string pathOrText) =>
        $"COALESCE({(pathOrText.StartsWith('$') ? Text(pathOrText) : pathOrText)} = 'true', 0)";

    /// <summary>A field of the part at place <c>n</c> in the pieces of the record <c>r</c>, as text.</summary>
    private static string Part(string field) =>
        $"JSON_UNQUOTE(JSON_EXTRACT({RECORD}, CONCAT('$.parts[', n.`n`, '].{field}')))";

    /// <summary>A field of the entry at place <c>n</c> in the map entries of the bundle <c>b</c>, as text.</summary>
    private static string Entry(string field) =>
        $"JSON_UNQUOTE(JSON_EXTRACT({ENTRIES}, CONCAT('$[', n.`n`, '].{field}')))";

    /// <summary>The record <c>r</c> is a piece the tables can hold: its key is its number, and it says what kind of clothing it is.</summary>
    private static string Piece() =>
        $"r.`kind` = {SET} AND r.`record_key` REGEXP {A_NUMBER} "
        + $"AND {Text("$.type")} IS NOT NULL AND {Text("$.gender")} IS NOT NULL";

    /// <summary>
    /// A row for each part the pieces of a table's records name and no row is yet. Habbo's are
    /// marked Habbo's, as are those of them a library was already listed for.
    /// </summary>
    private static string PartsNamed(string table, bool habbo) => $"""
        INSERT INTO `figure_parts` (`type`, `part_id`, `library`, `file_id`, `habbo_id`, `listed`)
        SELECT named.`type`, named.`part_id`, NULL, NULL, {(habbo ? "named.`part_id`" : "NULL")}, 0
        FROM (
            SELECT DISTINCT {Part("type")} AS `type`, {Whole(Part("id"))} AS `part_id`
            FROM `{table}` r
            JOIN `figure_migration_numbers` n ON n.`n` < JSON_LENGTH({RECORD}, '$.parts')
            WHERE r.`kind` = {SET}
        ) named
        WHERE named.`part_id` IS NOT NULL
            AND CHAR_LENGTH(named.`type`) BETWEEN 1 AND 8
            AND NOT EXISTS (
                SELECT 1 FROM `figure_parts` p
                WHERE p.`type` = named.`type` AND p.`part_id` = named.`part_id`
            );
        """;
}
