using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Turbo.Database.Context;

#nullable disable

namespace Turbo.Database.Migrations
{
    /// <summary>
    /// Gives the furni that float on water the logic that floats them, <c>floating</c>: the beach
    /// boats, chairs, lilos and surfboards, the gondolas, rafts, yachts and lilies, by their
    /// custom params (<c>1,&lt;sink&gt;</c>). They were plain furniture, which any rights holder
    /// could switch to its ripples on dry ground and which never floated on water. A definition is
    /// matched by its name or a colour variant of it (<c>name*1</c>). Only one still on the
    /// default logic is changed, so running it again changes nothing and staff choices stand.
    /// <para>
    /// Down puts them back on the default logic. Data only: the model is unchanged, so there is no
    /// designer snapshot.
    /// </para>
    /// </summary>
    [DbContext(typeof(TurboDbContext))]
    [Migration("20261217200000_MapFloatingLogic")]
    public partial class MapFloatingLogic : Migration
    {
        private const string DEFAULT_LOGIC = "default_floor";
        private const string LOGIC = "floating";

        private static readonly string[] NAMES =
        [
            "br_c25_lilies",
            "br_c25_lilies2",
            "br_c25_lilies3",
            "br_c25_lilies4",
            "bw_boat",
            "bw_boat_g",
            "bw_boat_p",
            "bw_chair",
            "bw_chair_g",
            "bw_chair_p",
            "bw_mttrss",
            "bw_mttrss_g",
            "bw_mttrss_p",
            "bw_sboard",
            "bw_sboard_g",
            "bw_sboard_p",
            "bw_sofa",
            "bw_sofa_g",
            "bw_sofa_p",
            "dream_c24_moon",
            "dream_c24_star",
            "dream_c24_sundial",
            "dream_r24_cloudtree",
            "duck_scuba",
            "habbo25_c25_bedfloat1",
            "habbo25_c25_bedfloat2",
            "habbo25_c25_bedfloat3",
            "habbo25_c25_chairfloat1",
            "habbo25_c25_chairfloat2",
            "habbo25_c25_chairfloat3",
            "habbo25_c25_duckfloat1",
            "habbo25_c25_duckfloat2",
            "habbo25_c25_jetski1",
            "habbo25_c25_jetski2",
            "habbo25_c25_paddleboat1",
            "habbo25_c25_paddleboat2",
            "habbo25_c25_paddleboat3",
            "habbo25_c25_palmdecor1",
            "habbo25_c25_palmdecor2",
            "habbo25_c25_pearlchairfloat1",
            "habbo25_c25_pearlchairfloat2",
            "habbo25_c25_sofafloat1",
            "habbo25_c25_sofafloat2",
            "habbo25_c25_sofafloat3",
            "habbo25_c25_surfboard1",
            "habbo25_c25_surfboard2",
            "habbo25_c25_surfboard3",
            "habbo25_c25_yachtback",
            "habbo25_c25_yachtfront",
            "habbo25_c25_yachtmid1",
            "habbo25_c25_yachtmid2",
            "habbo25_c25_yachtmid3",
            "jetset_landhigh",
            "jetset_landlow",
            "jetset_stonejetty",
            "jetset_tent",
            "jetset_yacht_back",
            "jetset_yacht_front",
            "jetset_yacht_mid_1",
            "jetset_yacht_mid_2",
            "jetset_yacht_mid_3",
            "jp_c22_rock",
            "jp_c22_waterfall",
            "js_jetski",
            "js_jetski2",
            "js_r16_boat",
            "jungle_c16_bridgeend",
            "jungle_c16_bridgeend2",
            "jungle_c16_bridgeend3",
            "jungle_r16_raft",
            "nft_h25_robocroc",
            "nft_h25_summerboat",
            "nft_h25_summerduckride",
            "nft_h25_summersofa",
            "nft_h25_summerthrone",
            "nft_pirate_kraken",
            "nft_pirate_poseidon",
            "nft_sc25_dragonlampfloat",
            "nft_sc25_smallpirateboat",
            "nft_sc25_turtlefloat",
            "nft_sc25_unicornfloat",
            "nft_xmas14_octosanta",
            "pirate_kraken",
            "pirate_poseidon",
            "pirate_stage2",
            "pirate_stage2_g",
            "pirate_stage3",
            "pirate_stage3_g",
            "qt_sum11_platfrm",
            "rainbow_r19_flamingofloat",
            "rainbow_r19_peacockfloat",
            "rainbow_r19_pineapplefloat",
            "rainbow_r19_rainbowfloat",
            "santorini_c17_dolphin",
            "santorini_c17_pierend",
            "santorini_c17_rockfloat",
            "seaside_c26_jellyfish",
            "seaside_c26_pufferfish",
            "seaside_c26_trawler",
            "seaside_r26_popsiclefloat",
            "summer_c22_rowboat",
            "summer_c23_donutfloat",
            "summer_r17_fishingboat",
            "thai_c21_boat1",
            "thai_c21_boat2",
            "thai_c21_boat3",
            "thai_c21_mangrovetree",
            "thai_c21_platform",
            "thai_c21_rootedgrass",
            "thai_c21_waterrock",
            "thai_r21_babyele",
            "thai_r21_waterfalltree",
            "val_c18_swan",
            "val13_build_1",
            "val13_build_3",
            "val13_div_1",
            "val13_div_2",
            "val13_div_3",
            "val13_div_3_crnr",
            "val13_gond_back",
            "val13_gond_front",
            "val13_gond_mid1",
            "val13_gond_mid2",
            "val13_gond_post",
            "val15_bridge1",
            "val15_bridge2",
            "val15_lilys",
            "vikings_gondola1",
            "vikings_gondola2a",
            "vikings_gondola2b",
            "vikings_gondola2c",
            "vikings_gondola3",
            "xmas14_octosanta",
            "xmas14_rudolph_ring",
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
