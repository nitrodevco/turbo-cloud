using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives the furni whose height follows their state the logic that does it,
    /// <c>furniture_multiheight</c>. The elevation blocks, stages, stairs, pillars and slopes were
    /// plain furniture and kept the height of their first state; the building blocks that go down
    /// ran it already, by their custom params, and get its name so that the panel does not list
    /// them as furni on the wrong logic. A definition is matched by its name or a colour variant
    /// of it (<c>name*1</c>). Only one still on the default logic is changed, so running it again
    /// changes nothing and staff choices stand.
    /// <para>
    /// Down puts them back on the default logic. Data only: the model is unchanged, so there is no
    /// designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261217190000_MapMultiHeightLogic")]
    public partial class MapMultiHeightLogic : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string LOGIC = "furniture_multiheight";

        private static readonly string[] NAMES =
        [
            // Up.
            "anc_ele_grass",
            "anc_ele_rock",
            "classic3_pillar2",
            "classic3_pillar3",
            "dino_c15_blocks",
            "easter_c20_mountainflats",
            "easter_c20_mountainslopes",
            "easter_c22_rockerydark",
            "easter_c22_rockerylight",
            "eleblock1",
            "eleblock2",
            "eleblock3",
            "eleblock4",
            "eleblock5",
            "eleblock6",
            "eleblock7",
            "eleblock8",
            "eleblock9",
            "elegrass1",
            "elerock1",
            "newbie_eleblock1",
            "newbie_eleblock5",
            "nft_regalblack_c25_pedestal",
            "olympics_c16_pommel",
            "olympus_c25_pillar",
            "pirate_stage",
            "pirate_stage_g",
            "pura_c16_eleblock10",
            "purablk_c16_eleblock",
            "ranch_c26_wheelbarrow",
            "regalblack_c25_pedestal",
            "room_thr15_ramp",
            "room_thr15_stair",
            "santorini_c17_rocks",
            "school_platform",
            "snowb_slope",
            "track12_ele_podium1",
            "track12_ele_podium2",
            "xmas_c22_skislope",
            "bazaar_c17_displaytable",
            "cine_platform",
            "cine_r18_camera",
            "cpunk_c15_stage1",
            "crystal_c26_plinth",
            "dessertcafe_c17_shelf",
            "fball_audbench",
            "fball_audbench2",
            "gothiccafe_c20_shelf",
            "hs_balcony",
            "hs_stage_black",
            "hs_stage_blue",
            "hs_stage_long_black",
            "hs_stage_long_blue",
            "hs_stage_long_pink",
            "hs_stage_pink",
            "hs_stairs_black",
            "hs_stairs_blue",
            "hs_stairs_pink",
            "hween_c17_cavefloor",
            "hween_r17_lichthrone",
            "jungle_c16_stairs",
            "jungle_c16_stairs2",
            "jungle_c16_stairs3",
            "jungle_c16_treestage",
            "jungle_c16_treestage2",
            "jungle_c16_treestage3",
            "newbie_stairs_black",
            "newbie_stairs_pink",
            "nft_cm1_platform",
            "nft_cm2_rocky",
            "nft_h23_xmas_cakestand",
            "nft_h24_cefalu_pillar",
            "nft_h25_collpillar",
            "room_noob_stairs",
            "stone_platform",
            "survival_c26_treebridge",
            "val12_elevine",
            "wintercabin_c19_stage",
            "xmas11_elewood",
            "xmas_c16_wall",
            "xmas_c16_woodtile",
            "xmas_c17_smallpavement",
            "xmas_c18_stage",
            "xmas_c20_stage",
            "xmas_c22_elewoodv2",
            // Down.
            "bc_block_0",
            "bc_block_1",
            "bc_block_small",
            "bc_cylinder",
            "bc_panel",
            "bc_round",
            "bc_standinghalfcylinder",
            "bc_standingtriangularprism",
            "bc_stick",
            "nft_h25_boogieblast_stool",
            "nft_regalblack_c25_blackpillow",
            "nft_regalblack_c25_goldenpillow",
            "regalblack_c25_blackpillow",
            "regalblack_c25_goldenpillow",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            Move(migrationBuilder, DEFAULT_LOGIC, LOGIC);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            Move(migrationBuilder, LOGIC, DEFAULT_LOGIC);

        private static void Move(MigrationBuilder migrationBuilder, string from, string to)
        {
            foreach (var name in NAMES)
                migrationBuilder.Sql(
                    $"UPDATE `furniture_definitions` SET `logic` = '{to}' WHERE {Named(name)} AND `logic` = '{from}';"
                );
        }

        /// <summary>
        /// The definition by its name, or a colour variant of it (<c>name*1</c>): what comes
        /// before its <c>*</c> is the name. <c>SUBSTR</c> rather than <c>LIKE</c>, where the
        /// name's <c>_</c> would match any character.
        /// </summary>
        private static string Named(string name) =>
            $"(`name` = '{name}' OR SUBSTR(`name`, 1, {name.Length + 1}) = '{name}*')";
    }
}
