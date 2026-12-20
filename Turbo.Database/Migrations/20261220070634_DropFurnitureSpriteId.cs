using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Turbo.Database.Migrations;

/// <summary>
/// To the client a furni's number is its definition's id from here on, so <c>sprite_id</c>
/// goes. The client reads the numbers fresh from the furnidata; what the hotel stored of the
/// old ones is rewritten first, each to the definition that had that sprite (the oldest of
/// several, as the server read them), or to 0, which is no definition, where none had it:
/// <list type="bullet">
/// <item>what a wired chest's log says went in and out (<c>wired_chest_transaction_entries</c>);</item>
/// <item>the furni a reward track prize draws (<c>reward_track_prizes.reward_type_id</c>), which
/// for a sprite no definition had becomes the furni the prize gives;</item>
/// <item>the furni a wired contract asks and gives (the <c>wired_contract</c> section of a furni's
/// extra data);</item>
/// <item>the number a wired box compares a furni's <c>@class_id</c> with.</item>
/// </list>
/// What a furni chest shows above itself is emptied: the chest writes it again from what it
/// holds when its room loads.
/// <para>
/// A migration that failed is run again, and these numbers cannot be rewritten twice. So the
/// rewriting is one transaction, which ends by replacing the old numbers it worked from
/// (<c>furniture_sprite_ids</c>) with a mark that it is done; run again, it finds the mark and
/// changes nothing.
/// </para>
/// <para>
/// A hotel with no furniture yet is rewritten too: the Introduction track an earlier migration
/// seeds names its furni prizes by Habbo's numbers, which would be read as definition ids of
/// whatever furniture the hotel gets later. They become 0, and staff pick each prize's furni.
/// </para>
/// </summary>
public partial class DropFurnitureSpriteId : Migration
{
    // furniture_definitions.type: a floor item is 0, a wall item 1.
    private const int FLOOR = 0;
    private const int WALL = 1;

    // reward_track_prizes.product_type: a wall furni is 0, a floor furni 1.
    private const int WALL_PRIZE = 0;
    private const int FLOOR_PRIZE = 1;

    // How many alternatives of a contract's give side, and lines of a side, are looked through:
    // far above what the editor makes (3 and 5).
    private const int CONTRACT_RULES = 10;
    private const int CONTRACT_NODES = 20;

    // The row that says the numbers were rewritten; no definition is of this type.
    private const int DONE = -1;

    // A furni's extra data, or an empty object where it holds none that reads: JSON_EXTRACT
    // fails the whole statement on text that is not JSON.
    private const string DOC =
        "CASE WHEN JSON_VALID(f.`extra_data`) THEN f.`extra_data` ELSE '{}' END";

    // The mark is not there: the numbers are not yet rewritten.
    private static readonly string PENDING =
        $"NOT EXISTS (SELECT 1 FROM `furniture_sprite_ids` done WHERE done.`type` = {DONE})";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            CREATE TABLE IF NOT EXISTS `furniture_sprite_ids` (
                `type` int NOT NULL,
                `sprite_id` int NOT NULL,
                `id` int NOT NULL,
                PRIMARY KEY (`type`, `sprite_id`)
            );
            """
        );
        migrationBuilder.Sql(
            "CREATE TABLE IF NOT EXISTS `furniture_sprite_contracts` (`id` int NOT NULL PRIMARY KEY);"
        );

        migrationBuilder.Sql("START TRANSACTION;");

        // Filled only when empty: once rewritten it holds the mark, and stays as it is.
        migrationBuilder.Sql(
            """
            INSERT INTO `furniture_sprite_ids` (`type`, `sprite_id`, `id`)
            SELECT d.`type`, d.`sprite_id`, MIN(d.`id`)
            FROM `furniture_definitions` d
            WHERE NOT EXISTS (
                SELECT 1 FROM (SELECT 1 FROM `furniture_sprite_ids` LIMIT 1) already
            )
            GROUP BY d.`type`, d.`sprite_id`;
            """
        );

        migrationBuilder.Sql(
            $"""
            UPDATE `wired_chest_transaction_entries` e
            LEFT JOIN `furniture_sprite_ids` m
                ON m.`sprite_id` = e.`type_id`
                AND m.`type` = CASE WHEN e.`is_wall_item` THEN {WALL} ELSE {FLOOR} END
            SET e.`type_id` = COALESCE(m.`id`, 0)
            WHERE e.`is_coins` = 0 AND {PENDING};
            """
        );

        migrationBuilder.Sql(
            $"""
            UPDATE `reward_track_prizes` p
            LEFT JOIN `furniture_sprite_ids` m
                ON m.`sprite_id` = {Number("p.`reward_type_id`")}
                AND m.`type` = CASE WHEN p.`product_type` = {WALL_PRIZE} THEN {WALL} ELSE {FLOOR} END
            SET p.`reward_type_id` = CAST(COALESCE(m.`id`, p.`furniture_definition_id`, 0) AS CHAR)
            WHERE p.`product_type` IN ({WALL_PRIZE}, {FLOOR_PRIZE}) AND {PENDING};
            """
        );

        // The furni with a contract, found once: each line of a contract is its own statement.
        migrationBuilder.Sql(
            $"""
            INSERT IGNORE INTO `furniture_sprite_contracts` (`id`)
            SELECT f.`id` FROM `furniture` f
            WHERE f.`extra_data` LIKE '%"wired_contract"%' AND {PENDING};
            """
        );

        const string contract = "$.wired_contract.Contract.Definition";

        for (var node = 0; node < CONTRACT_NODES; node++)
        {
            migrationBuilder.Sql(ContractNode($"{contract}.YouGet.Nodes[{node}].ItemType"));

            for (var rule = 0; rule < CONTRACT_RULES; rule++)
                migrationBuilder.Sql(
                    ContractNode($"{contract}.YouGive[{rule}].Nodes[{node}].ItemType")
                );
        }

        // wf_cnd_var_val_match compares with a number when param 2 is off, and holds it in 3
        // and 4; wf_slc_furni_with_var when param 1 is 1, in 2 and 3.
        migrationBuilder.Sql(ClassIdOperand("wf_cnd_var_val_match", mode: 2, literal: 0, high: 3));
        migrationBuilder.Sql(ClassIdOperand("wf_slc_furni_with_var", mode: 1, literal: 1, high: 2));

        migrationBuilder.Sql(
            $"""
            UPDATE `furniture` f
            JOIN `furniture_definitions` chest
                ON chest.`id` = f.`definition_id`
                AND chest.`logic` IN ('wired_chest_furni', 'wired_chest_coins')
            SET f.`extra_data` = JSON_SET(f.`extra_data`, '$.stuff.Data.visuals', '')
            WHERE JSON_UNQUOTE(JSON_EXTRACT({DOC}, '$.stuff.Data.visuals')) <> '' AND {PENDING};
            """
        );

        migrationBuilder.Sql("DELETE FROM `furniture_sprite_contracts`;");
        migrationBuilder.Sql("DELETE FROM `furniture_sprite_ids`;");
        migrationBuilder.Sql(
            $"INSERT INTO `furniture_sprite_ids` (`type`, `sprite_id`, `id`) VALUES ({DONE}, 0, 0);"
        );
        migrationBuilder.Sql("COMMIT;");

        migrationBuilder.DropIndex(
            name: "IX_furniture_definitions_sprite_id_type_category",
            table: "furniture_definitions"
        );

        migrationBuilder.DropColumn(name: "sprite_id", table: "furniture_definitions");

        migrationBuilder.Sql("DROP TABLE IF EXISTS `furniture_sprite_contracts`;");
        migrationBuilder.Sql("DROP TABLE IF EXISTS `furniture_sprite_ids`;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "sprite_id",
            table: "furniture_definitions",
            type: "int",
            nullable: false,
            defaultValue: 0
        );

        // The numbers stored since are definition ids, so each definition's sprite is its id.
        migrationBuilder.Sql("UPDATE `furniture_definitions` SET `sprite_id` = `id`;");

        migrationBuilder.CreateIndex(
            name: "IX_furniture_definitions_sprite_id_type_category",
            table: "furniture_definitions",
            columns: new[] { "sprite_id", "type", "category" },
            unique: true
        );
    }

    /// <summary>
    /// The number a text holds, or NULL where it holds none: an UPDATE that converts 'abc' to a
    /// number fails under strict mode. A sprite is an int, so the ten digits one can have are
    /// all it reads; the old numbers are then found by their key.
    /// </summary>
    private static string Number(string text) =>
        $"CASE WHEN {text} REGEXP '^[0-9]{{1,10}}$' THEN CAST({text} AS SIGNED) END";

    /// <summary>One line of a contract, whose furni is <c>{ IsWallItem, TypeId, LegacyPosterId }</c>.</summary>
    private static string ContractNode(string itemType)
    {
        var typeId = $"JSON_UNQUOTE(JSON_EXTRACT({DOC}, '{itemType}.TypeId'))";
        var isWall = $"JSON_UNQUOTE(JSON_EXTRACT({DOC}, '{itemType}.IsWallItem'))";

        return $"""
            UPDATE `furniture` f
            JOIN `furniture_sprite_contracts` c ON c.`id` = f.`id`
            LEFT JOIN `furniture_sprite_ids` m
                ON m.`sprite_id` = {Number(typeId)}
                AND m.`type` = CASE WHEN {isWall} = 'true' THEN {WALL} ELSE {FLOOR} END
            SET f.`extra_data` = JSON_SET(f.`extra_data`, '{itemType}.TypeId', COALESCE(m.`id`, 0))
            WHERE {typeId} IS NOT NULL AND {PENDING};
            """;
    }

    /// <summary>
    /// The number a box of <paramref name="logic"/> compares <c>@class_id</c> (variable -101)
    /// with: the low word of a 64-bit operand whose high word is 0. A box does not say whether
    /// it means a floor or a wall furni, so a floor furni of the sprite is taken first.
    /// </summary>
    private static string ClassIdOperand(string logic, int mode, int literal, int high)
    {
        string Param(int index) =>
            $"JSON_UNQUOTE(JSON_EXTRACT({DOC}, '$.wired.IntParams[{index}]'))";

        var low = Param(high + 1);

        return $"""
            UPDATE `furniture` f
            JOIN `furniture_definitions` box
                ON box.`id` = f.`definition_id` AND box.`logic` = '{logic}'
            LEFT JOIN `furniture_sprite_ids` on_floor
                ON on_floor.`type` = {FLOOR}
                AND on_floor.`sprite_id` = {Number(low)}
            LEFT JOIN `furniture_sprite_ids` on_wall
                ON on_wall.`type` = {WALL}
                AND on_wall.`sprite_id` = {Number(low)}
            SET f.`extra_data` = JSON_SET(
                f.`extra_data`,
                '$.wired.IntParams[{high + 1}]',
                COALESCE(on_floor.`id`, on_wall.`id`, 0)
            )
            WHERE JSON_UNQUOTE(JSON_EXTRACT({DOC}, '$.wired.VariableIds[0]')) = '-101'
                AND {Param(mode)} = '{literal}'
                AND {Param(high)} = '0'
                AND {low} IS NOT NULL
                AND {PENDING};
            """;
    }
}
