using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO.Enumeration;
using System.Linq;
using System.Text;
using Turbo.Primitives.Furniture;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Sound;

namespace Turbo.Database.Furniture;

/// <summary>
/// The logics the server knows Habbo's stock furni by where nothing the client gives names one: a
/// furni whose classname is not its logic's name and whose asset file names no client logic the
/// server has. The pet products, the wired chests and contracts, the badge displays, the effect
/// furni, the game furni and highscore boards, the counters, the balls and pucks, the plates
/// pressed by standing on them, the furni that rise with their state, float or are water, the
/// configuration furni, the room branding, the jukeboxes and the recolorable blocks are known by the SQL <c>LIKE</c> patterns below (<c>%</c> any run, <c>_</c>
/// any one character, <c>\_</c> an underscore); the crackables and vending machines by Sulake's
/// furni data (<see cref="FurnitureBehaviours"/>); a building block that lowers by its custom
/// params; a clothing furni and a song disk by their special type. A colour variant (<c>petfood1*2</c>) is matched
/// by its name, then by the name before its <c>*</c>. The furni library gives a definition it
/// imports from Habbo its logic from here (<c>FurnitureDrafts.LogicOf</c> in Turbo.Gamedata),
/// and so does the Morningstar import; one already on the default whose logic is known here is
/// tagged wrong logic in the furni library, whose fix gives it this one. A room runs the logic
/// its definition's column names, and nothing else.
/// </summary>
public static class StockFurnitureLogics
{
    /// <summary>Logics by name, the first that matches given: a name matching one of <c>Like</c> and none of <c>NotLike</c>.</summary>
    private static readonly (string Logic, string[] Like, string[] NotLike)[] NAMED =
    [
        // The effect furni, the Banzai teleporter and the Black Hole of Sulake's furni data, by
        // class (FurnitureBehaviours has the crackables and vending machines of that data).
        (
            "effect_box",
            [
                "fxbox\\_fx116",
                "fxbox\\_fx123",
                "fxbox\\_fx125",
                "fxbox\\_fx126",
                "fxbox\\_fx127",
                "fxbox\\_fx14",
                "fxbox\\_fx143",
                "fxbox\\_fx147",
                "fxbox\\_fx152",
                "fxbox\\_fx153",
                "fxbox\\_fx16",
                "fxbox\\_fx183",
                "fxbox\\_fx192",
                "fxbox\\_fx238",
                "fxbox\\_fx239",
                "fxbox\\_fx240",
                "fxbox\\_fx241",
                "fxbox\\_fx92",
                "wildwest\\_tarbucket",
            ],
            []
        ),
        (
            "effect_provider",
            [
                "cpunk15\\_gunvender",
                "hblooza14\\_shotgall",
                "hween\\_c23\\_cursedcatdoll",
                "nft\\_ff23\\_scooter",
                "nft\\_ff23\\_scooter2",
                "nft\\_ff23\\_scooter3",
                "pirate\\_gunrack",
                "pirate\\_swordrack",
                "skorea\\_c22\\_lightstick1",
                "skorea\\_c22\\_lightstick2",
                "skorea\\_c22\\_lightstick3",
                "tiki\\_c15\\_leigiver",
                "vikings\\_weapon",
            ],
            []
        ),
        (
            "effect_area",
            [
                "bc\\_block\\_water",
                "greek\\_r19\\_tiledbath",
                "hblooza14\\_dance",
                "hotel\\_c18\\_pool",
                "hs\\_dnctile\\_1",
                "hs\\_marswalk",
                "hween\\_r20\\_hourglass",
                "mushroom\\_c21\\_bouncymushroom",
                "nft\\_greek\\_r19\\_tiledbath",
                "nft\\_h25\\_monkeybzn\\_pond",
                "nft\\_h26\\_discobed",
                "nft\\_val15\\_hottub",
                "olympics\\_c16\\_trampoline",
                "room\\_noob\\_pool",
                "smiley\\_c23\\_trampoline1",
                "smiley\\_c23\\_trampoline2",
                "smiley\\_c23\\_trampoline3",
                "smiley\\_c23\\_trampoline4",
                "val15\\_hottub",
                "xmas\\_c18\\_bounceycastle",
                "xmas\\_c24\\_pogoball",
            ],
            []
        ),
        (
            "effect_area_directional",
            ["olympics\\_c16\\_crosstrainer", "olympics\\_c16\\_treadmill"],
            []
        ),
        // The clown car is an effect tile in Habbo's furni data but gives a time to hold in its
        // custom params, as only the traps do, and works as one (official client capture
        // 2026-12-23).
        (
            "effect_trap",
            [
                "attic15\\_mousetrap",
                "circus\\_c24\\_clowncar",
                "cland\\_c15\\_goofloor",
                "hween13\\_gutsfloor",
                "hween14\\_rare2",
                "hween\\_c17\\_handstrap",
                "hween\\_c17\\_spiketrap",
                "hween\\_c20\\_floortrap",
                "hween\\_c21\\_stonetrap",
                "hween\\_c22\\_pitofsouls",
                "hween\\_c23\\_floorspiketrap",
                "hween\\_c23\\_groundspiketrap",
                "jungle\\_c16\\_watertrap",
                "lt\\_c26\\_junglehole",
                "pirate\\_sandtrap",
                "xmas\\_c24\\_brokenbaubles",
                "xmas\\_c24\\_snowtrap",
            ],
            []
        ),
        (
            "effect_tile",
            [
                "ads\\_clearasil\\_tile1",
                "ads\\_nick\\_faketile",
                "bazaar\\_c17\\_flycarpet",
                "celestial\\_c19\\_starshower",
                "circus\\_r24\\_clownmirror",
                "coralking\\_r18\\_turtleride",
                "easter14\\_effectgiver",
                "effect\\_faketile",
                "hblooza14\\_planepadb",
                "hblooza14\\_planepadr",
                "hween12\\_guillotine",
                "hween\\_c17\\_bonfire",
                "hween\\_c17\\_fallingrocks",
                "hween\\_c23\\_cursedeye",
                "js\\_r16\\_shark",
                "lt\\_c26\\_trunkswing",
                "matic\\_sanitizer",
                "mystics\\_btile1",
                "mystics\\_gtile1",
                "room\\_noob\\_fx1",
                "room\\_noob\\_fx2",
                "room\\_noob\\_fx3",
                "room\\_noob\\_fx4",
                "room\\_noob\\_fxremove",
                "uni\\_wobench",
                "xmas\\_c24\\_baubletrap",
                "xmas\\_c24\\_presentrap",
            ],
            []
        ),
        (
            "random_teleport",
            ["bb\\_rnd\\_tele", "hween13\\_tile1", "hween13\\_tile2", "room\\_gh15\\_rtele"],
            []
        ),
        ("floor_hole", ["hole", "hole1x1", "hole2", "hole3"], []),
        // Habbo's recolorable furni, the 2026-10 building and alphabet blocks, by their class.
        ("recolorable", ["%\\_recolorable"], []),
        // The room games' furni, by the classnames of Habbo's furnidata: Banzai, Freeze, tag,
        // football and the team gates and scoreboards (GameFurniture in Turbo.Rooms reads their
        // teams). A tag field's custom params there are its game's effects and number (val11_floor
        // "55,56,57,58,2", roller skating), a pole's the number.
        ("battlebanzai_tile", ["bb\\_patch1"], []),
        ("battlebanzai_pyramid", ["bb\\_pyramid", "es\\_geysir"], []),
        (
            "battlebanzai_sphere",
            ["bb\\_apparatus", "bb\\_apparatus\\_rc1", "nft\\_bb\\_apparatus\\_rc1"],
            []
        ),
        (
            "game_team_gate",
            [
                "bb\\_gate\\_r",
                "bb\\_gate\\_g",
                "bb\\_gate\\_b",
                "bb\\_gate\\_y",
                "es\\_gate\\_r",
                "es\\_gate\\_g",
                "es\\_gate\\_b",
                "es\\_gate\\_y",
            ],
            []
        ),
        (
            "game_team_score",
            [
                "bb\\_score\\_r",
                "bb\\_score\\_g",
                "bb\\_score\\_b",
                "bb\\_score\\_y",
                "es\\_score\\_r",
                "es\\_score\\_g",
                "es\\_score\\_b",
                "es\\_score\\_y",
            ],
            []
        ),
        ("freeze_tile", ["es\\_tile"], []),
        ("freeze_block", ["es\\_box"], []),
        ("freeze_exit", ["es\\_exit"], []),
        ("tag_field", ["es\\_skating\\_ice", "val11\\_floor", "easter11\\_grasspatch"], []),
        ("tag_pole", ["es\\_tagging", "easter11\\_tag"], []),
        (
            "football_goal",
            ["fball\\_goal\\_r", "fball\\_goal\\_g", "fball\\_goal\\_b", "fball\\_goal\\_y"],
            []
        ),
        (
            "football_score",
            ["fball\\_score\\_r", "fball\\_score\\_g", "fball\\_score\\_b", "fball\\_score\\_y"],
            []
        ),
        // The highscore boards, by kind (HighscoreBoards in Turbo.Rooms: highscore_perteam*2...).
        (
            "highscore",
            [
                "highscore\\_perteam",
                "highscore\\_mostwin",
                "highscore\\_classic",
                "highscore\\_fastesttime",
                "highscore\\_longesttime",
            ],
            []
        ),
        // Habbo's stock furni whose logic has another name than their class.
        ("pet_food", ["petfood%", "goodie%", "pet_food_corn", "horse_hay"], []),
        ("pet_drink", ["waterbowl%", "pet_waterbottle", "horse_trough"], []),
        ("pet_toy", ["toy1%", "toy2", "pet_toy_%", "pet_puppy_toy", "pet_ufo_toy"], []),
        (
            "pet_nest",
            ["nest", "nest_%", "pet_basket_%", "pet_blanket_%", "horse_hayfloor"],
            ["nest_with_%"]
        ),
        ("pet_breeding_nest", ["pet_breeding_%"], []),
        ("pet_saddle", ["horse_saddle%"], []),
        ("pet_dye", ["horse_dye_%"], []),
        ("pet_custom_part", ["horse_hairdye_%", "horse_hairstyle_%"], []),
        ("monsterplant_seed", ["mnstr_seed%"], []),
        ("pet_revive", ["mnstr_revival%"], []),
        ("pet_fertilizer", ["mnstr_fert%"], []),
        ("pet_package", ["petbox%"], []),
        ("pet_rebreed", ["mnstr\\_rebreed%"], []),
        ("wired_chest_furni", ["wf_storage_furni%"], []),
        ("wired_chest_coins", ["wf_storage_coins%"], []),
        ("wired_contract_payment", ["wf_contract_payment"], []),
        ("wired_contract_trade", ["wf_contract_trade"], []),
        ("wired_contract_reward", ["wf_contract_reward"], []),
        ("badge_display", ["badge_display%"], []),
        // The New Year's Resolution and Lunar Challenge statues, all
        // furniture_achievement_resolution to the client.
        (
            "achievement_resolution",
            [
                "ny2013\\_res",
                "ny2013\\_extrares",
                "ach\\_resolution\\_test",
                "china\\_c24\\_resolution1",
                "china\\_c24\\_resolution2",
            ],
            []
        ),
        ("wf_trg_at_given_time", ["wf_proto_trg_at_given_time"], []),
        ("wf_cnd_trggrer_on_frn", ["wf_proto_cnd_trggrer_on_frn"], []),
        ("wf_act_toggle_state", ["wf_ltdproto_act_toggle_state"], []),
        // The counters with digits, one furniture_counter_clock to the client, and the hourglass,
        // which has none.
        ("up_counter", ["wf\\_upcounter1"], []),
        ("hourglass_counter", ["wf\\_upcounter2"], []),
        (
            "game_up_counter",
            [
                "wf\\_game\\_upcounter1",
                "wf\\_game\\_upcounter2",
                "fball\\_c26\\_counterup",
                "fball\\_c26\\_standlesscounterup",
            ],
            []
        ),
        (
            "game_timer",
            ["bb\\_counter", "es\\_counter", "fball\\_counter", "fball\\_c26\\_standlesscounter"],
            []
        ),
        // The Glass Door and the Wall Of Flame are gates, and the two floor switches one switch.
        ("gate", ["wf\\_glassdoor", "wf\\_firegate"], []),
        ("wf_floor_switch", ["wf\\_floor\\_switch1", "wf\\_floor\\_switch2"], []),
        // The plates pressed by standing on them.
        (
            "pressure_plate",
            ["wf\\_pressureplate", "wf\\_ringplate", "wf\\_arrowplate", "wf\\_arrowplate\\_8dir"],
            []
        ),
        // The Jungle Totem is the 2009 totem's three pieces again, and the Vote Counter's logic has
        // the client's name for it. The Costume Gate's is
        // its classname; Morningstar has no interaction for it, so one it brings is plain furniture.
        ("totem_leg", ["lt\\_r26\\_totem1"], []),
        ("totem_head", ["lt\\_r26\\_totem2"], []),
        ("totem_planet", ["lt\\_r26\\_totem3"], []),
        ("vote_counter", ["vote\\_count\\_add"], []),
        ("costume_gate", ["costume\\_gate"], []),
        // The furni whose height follows their state, by the step in their custom params
        // (MultiHeightFurniture): first those that rise, the client's furniture_multiheight, then
        // the ones it knows only as multistate, whose art is drawn that step higher in each state;
        // last the building blocks that go down. Any other that goes down is known by its negative
        // step (LogicOf with its custom params).
        (
            "furniture_multiheight",
            [
                "anc\\_ele\\_grass",
                "anc\\_ele\\_rock",
                "classic3\\_pillar2",
                "classic3\\_pillar3",
                "dino\\_c15\\_blocks",
                "easter\\_c20\\_mountainflats",
                "easter\\_c20\\_mountainslopes",
                "easter\\_c22\\_rockerydark",
                "easter\\_c22\\_rockerylight",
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
                "newbie\\_eleblock1",
                "newbie\\_eleblock5",
                "nft\\_regalblack\\_c25\\_pedestal",
                "olympics\\_c16\\_pommel",
                "olympus\\_c25\\_pillar",
                "pirate\\_stage",
                "pirate\\_stage\\_g",
                "pura\\_c16\\_eleblock10",
                "purablk\\_c16\\_eleblock",
                "ranch\\_c26\\_wheelbarrow",
                "regalblack\\_c25\\_pedestal",
                "room\\_thr15\\_ramp",
                "room\\_thr15\\_stair",
                "santorini\\_c17\\_rocks",
                "school\\_platform",
                "snowb\\_slope",
                "track12\\_ele\\_podium1",
                "track12\\_ele\\_podium2",
                "xmas\\_c22\\_skislope",
                "bazaar\\_c17\\_displaytable",
                "cine\\_platform",
                "cine\\_r18\\_camera",
                "cpunk\\_c15\\_stage1",
                "crystal\\_c26\\_plinth",
                "dessertcafe\\_c17\\_shelf",
                "fball\\_audbench",
                "fball\\_audbench2",
                "gothiccafe\\_c20\\_shelf",
                "hs\\_balcony",
                "hs\\_stage\\_black",
                "hs\\_stage\\_blue",
                "hs\\_stage\\_long\\_black",
                "hs\\_stage\\_long\\_blue",
                "hs\\_stage\\_long\\_pink",
                "hs\\_stage\\_pink",
                "hs\\_stairs\\_black",
                "hs\\_stairs\\_blue",
                "hs\\_stairs\\_pink",
                "hween\\_c17\\_cavefloor",
                "hween\\_r17\\_lichthrone",
                "jungle\\_c16\\_stairs",
                "jungle\\_c16\\_stairs2",
                "jungle\\_c16\\_stairs3",
                "jungle\\_c16\\_treestage",
                "jungle\\_c16\\_treestage2",
                "jungle\\_c16\\_treestage3",
                "newbie\\_stairs\\_black",
                "newbie\\_stairs\\_pink",
                "nft\\_cm1\\_platform",
                "nft\\_cm2\\_rocky",
                "nft\\_h23\\_xmas\\_cakestand",
                "nft\\_h24\\_cefalu\\_pillar",
                "nft\\_h25\\_collpillar",
                "room\\_noob\\_stairs",
                "stone\\_platform",
                "survival\\_c26\\_treebridge",
                "val12\\_elevine",
                "wintercabin\\_c19\\_stage",
                "xmas11\\_elewood",
                "xmas\\_c16\\_wall",
                "xmas\\_c16\\_woodtile",
                "xmas\\_c17\\_smallpavement",
                "xmas\\_c18\\_stage",
                "xmas\\_c20\\_stage",
                "xmas\\_c22\\_elewoodv2",
                "bc\\_block\\_0",
                "bc\\_block\\_1",
                "bc\\_block\\_small",
                "bc\\_cylinder",
                "bc\\_panel",
                "bc\\_round",
                "bc\\_standinghalfcylinder",
                "bc\\_standingtriangularprism",
                "bc\\_stick",
                "nft\\_h25\\_boogieblast\\_stool",
                "nft\\_regalblack\\_c25\\_blackpillow",
                "nft\\_regalblack\\_c25\\_goldenpillow",
                "regalblack\\_c25\\_blackpillow",
                "regalblack\\_c25\\_goldenpillow",
            ],
            []
        ),
        // The furni that float on water, as their custom params (1,<sink>) and the art of their
        // state 1 say (FloatingFurniture); the client knows them only as
        // multistate.
        (
            "floating",
            [
                "br\\_c25\\_lilies",
                "br\\_c25\\_lilies2",
                "br\\_c25\\_lilies3",
                "br\\_c25\\_lilies4",
                "bw\\_boat",
                "bw\\_boat\\_g",
                "bw\\_boat\\_p",
                "bw\\_chair",
                "bw\\_chair\\_g",
                "bw\\_chair\\_p",
                "bw\\_mttrss",
                "bw\\_mttrss\\_g",
                "bw\\_mttrss\\_p",
                "bw\\_sboard",
                "bw\\_sboard\\_g",
                "bw\\_sboard\\_p",
                "bw\\_sofa",
                "bw\\_sofa\\_g",
                "bw\\_sofa\\_p",
                "dream\\_c24\\_moon",
                "dream\\_c24\\_star",
                "dream\\_c24\\_sundial",
                "dream\\_r24\\_cloudtree",
                "duck\\_scuba",
                "habbo25\\_c25\\_bedfloat1",
                "habbo25\\_c25\\_bedfloat2",
                "habbo25\\_c25\\_bedfloat3",
                "habbo25\\_c25\\_chairfloat1",
                "habbo25\\_c25\\_chairfloat2",
                "habbo25\\_c25\\_chairfloat3",
                "habbo25\\_c25\\_duckfloat1",
                "habbo25\\_c25\\_duckfloat2",
                "habbo25\\_c25\\_jetski1",
                "habbo25\\_c25\\_jetski2",
                "habbo25\\_c25\\_paddleboat1",
                "habbo25\\_c25\\_paddleboat2",
                "habbo25\\_c25\\_paddleboat3",
                "habbo25\\_c25\\_palmdecor1",
                "habbo25\\_c25\\_palmdecor2",
                "habbo25\\_c25\\_pearlchairfloat1",
                "habbo25\\_c25\\_pearlchairfloat2",
                "habbo25\\_c25\\_sofafloat1",
                "habbo25\\_c25\\_sofafloat2",
                "habbo25\\_c25\\_sofafloat3",
                "habbo25\\_c25\\_surfboard1",
                "habbo25\\_c25\\_surfboard2",
                "habbo25\\_c25\\_surfboard3",
                "habbo25\\_c25\\_yachtback",
                "habbo25\\_c25\\_yachtfront",
                "habbo25\\_c25\\_yachtmid1",
                "habbo25\\_c25\\_yachtmid2",
                "habbo25\\_c25\\_yachtmid3",
                "jetset\\_landhigh",
                "jetset\\_landlow",
                "jetset\\_stonejetty",
                "jetset\\_tent",
                "jetset\\_yacht\\_back",
                "jetset\\_yacht\\_front",
                "jetset\\_yacht\\_mid\\_1",
                "jetset\\_yacht\\_mid\\_2",
                "jetset\\_yacht\\_mid\\_3",
                "jp\\_c22\\_rock",
                "jp\\_c22\\_waterfall",
                "js\\_jetski",
                "js\\_jetski2",
                "js\\_r16\\_boat",
                "jungle\\_c16\\_bridgeend",
                "jungle\\_c16\\_bridgeend2",
                "jungle\\_c16\\_bridgeend3",
                "jungle\\_r16\\_raft",
                "nft\\_h25\\_robocroc",
                "nft\\_h25\\_summerboat",
                "nft\\_h25\\_summerduckride",
                "nft\\_h25\\_summersofa",
                "nft\\_h25\\_summerthrone",
                "nft\\_pirate\\_kraken",
                "nft\\_pirate\\_poseidon",
                "nft\\_sc25\\_dragonlampfloat",
                "nft\\_sc25\\_smallpirateboat",
                "nft\\_sc25\\_turtlefloat",
                "nft\\_sc25\\_unicornfloat",
                "nft\\_xmas14\\_octosanta",
                "pirate\\_kraken",
                "pirate\\_poseidon",
                "pirate\\_stage2",
                "pirate\\_stage2\\_g",
                "pirate\\_stage3",
                "pirate\\_stage3\\_g",
                "qt\\_sum11\\_platfrm",
                "rainbow\\_r19\\_flamingofloat",
                "rainbow\\_r19\\_peacockfloat",
                "rainbow\\_r19\\_pineapplefloat",
                "rainbow\\_r19\\_rainbowfloat",
                "santorini\\_c17\\_dolphin",
                "santorini\\_c17\\_pierend",
                "santorini\\_c17\\_rockfloat",
                "seaside\\_c26\\_jellyfish",
                "seaside\\_c26\\_pufferfish",
                "seaside\\_c26\\_trawler",
                "seaside\\_r26\\_popsiclefloat",
                "summer\\_c22\\_rowboat",
                "summer\\_c23\\_donutfloat",
                "summer\\_r17\\_fishingboat",
                "thai\\_c21\\_boat1",
                "thai\\_c21\\_boat2",
                "thai\\_c21\\_boat3",
                "thai\\_c21\\_mangrovetree",
                "thai\\_c21\\_platform",
                "thai\\_c21\\_rootedgrass",
                "thai\\_c21\\_waterrock",
                "thai\\_r21\\_babyele",
                "thai\\_r21\\_waterfalltree",
                "val\\_c18\\_swan",
                "val13\\_build\\_1",
                "val13\\_build\\_3",
                "val13\\_div\\_1",
                "val13\\_div\\_2",
                "val13\\_div\\_3",
                "val13\\_div\\_3\\_crnr",
                "val13\\_gond\\_back",
                "val13\\_gond\\_front",
                "val13\\_gond\\_mid1",
                "val13\\_gond\\_mid2",
                "val13\\_gond\\_post",
                "val15\\_bridge1",
                "val15\\_bridge2",
                "val15\\_lilys",
                "vikings\\_gondola1",
                "vikings\\_gondola2a",
                "vikings\\_gondola2b",
                "vikings\\_gondola2c",
                "vikings\\_gondola3",
                "xmas14\\_octosanta",
                "xmas14\\_rudolph\\_ring",
            ],
            []
        ),
        // The water furni: every one whose visualization is furniture_water_area, which joins its
        // neighbours' shores and floats the furni on it; multistate to the client.
        (
            "furniture_water_area",
            [
                "bw\\_nt\\_water\\_2",
                "bw\\_water\\_1",
                "bw\\_water\\_2",
                "dream\\_c24\\_waterfloor",
                "hween10\\_pond",
                "hween\\_c15\\_sdwater",
                "jp\\_c22\\_water",
                "jungle\\_c16\\_watertile",
                "seaside\\_c26\\_rainbowwater",
                "stackable\\_water",
                "stellar\\_c23\\_galaxywater",
                "sunsetcafe\\_c20\\_shallow",
                "thai\\_c21\\_crystalwater",
                "val13\\_water",
                "val15\\_water",
            ],
            []
        ),
        // The configuration furni, each a logic of its own the client has no name for.
        ("area_hide", ["conf\\_area\\_hide"], []),
        ("invisible_furni_control", ["conf\\_invis\\_control"], []),
        ("handitem_block", ["conf\\_handitem\\_block"], []),
        ("chooser_disable", ["conf\\_chooser\\_disable"], []),
        ("roller_speed_control", ["conf\\_queue\\_speed"], []),
        ("wired_disable", ["conf\\_wired\\_disable"], []),
        ("pet_movement_disable", ["conf\\_pet\\_movement\\_disable"], []),
        ("camera_disable", ["conf\\_camera\\_disable"], []),
        // The room branding furni (furniture_bg and furniture_bb to the client) and the room
        // background toners (furniture_background_color).
        (
            "room_branding",
            ["ads\\_background", "ads\\_mpu\\_160", "ads\\_mpu\\_300", "ads\\_mpu\\_720"],
            []
        ),
        ("background_toner", ["roombg\\_color", "room\\_info15\\_bg"], []),
        // The jukeboxes and the trax machines; a song disk is known by its special type.
        ("jukebox", ["%jukebox%"], []),
        ("sound_machine", ["sound\\_machine%", "nouvelle\\_trax", "ads\\_idol\\_trax"], []),
        // The magic stack and walk tiles, the rose gold one-way door and the football gate.
        ("custom_stack_height", ["tile\\_stackmagic%", "tile\\_walkmagic%"], []),
        ("one_way_door", ["onewaydoor\\_c22\\_rosegold"], []),
        ("clothing_change", ["fball\\_gate"], []),
        // The furni a kick rolls, one furniture_pushable to the client.
        (
            "pushable",
            [
                "fball\\_ball",
                "fball\\_ball2",
                "fball\\_ball3",
                "fball\\_ball4",
                "fball\\_ball5",
                "fball\\_ball6",
                "es\\_puck",
                "bb\\_puck",
                "bw\\_bball",
                "yarn",
                "wildwest\\_weed",
                "xmas\\_c18\\_snowfootball",
                "wisp\\_c23\\_lilwisp",
                "disco\\_c26\\_glitterball",
            ],
            []
        ),
    ];

    /// <summary>
    /// The Banzai puck's extra data: what Habbo's own was seen to do (a step every 150 ms)
    /// where a pushable is otherwise played as a football.
    /// </summary>
    public const string BANZAI_PUCK = """{"pushable":{"PlaysBanzai":true,"StepMs":150}}""";

    /// <summary>
    /// The extra data a definition starts with when it has none, by name: the rare seed and the
    /// rebreed products reach only some rarities, and the Banzai puck is the pushable that plays
    /// Banzai.
    /// </summary>
    private static readonly (string Name, string ExtraData)[] EXTRA_DATA =
    [
        ("mnstr_seed_rare", """{"monsterplant_seed":{"MinRarityLevel":1}}"""),
        ("mnstr_rebreed", """{"pet_rebreed":{"MaxRarityLevel":5}}"""),
        ("mnstr_rebreed_2", """{"pet_rebreed":{"MinRarityLevel":6,"MaxRarityLevel":8}}"""),
        ("mnstr_rebreed_3", """{"pet_rebreed":{"MinRarityLevel":9}}"""),
        ("bb_puck", BANZAI_PUCK),
    ];

    // The library asks for every definition the hotel has, so a name is looked up, and only the
    // patterns with a wildcard (one in five) are tried one by one.
    private static readonly FrozenDictionary<string, ImmutableArray<int>> ROWS_BY_NAME = NAMED
        .SelectMany(
            (x, row) => x.Like.Where(like => !HasWildcard(like)).Select(like => (like, row))
        )
        .GroupBy(
            x => x.like.Replace("\\", string.Empty),
            x => x.row,
            StringComparer.OrdinalIgnoreCase
        )
        .ToFrozenDictionary(
            g => g.Key,
            g => g.Order().ToImmutableArray(),
            StringComparer.OrdinalIgnoreCase
        );

    /// <summary>The patterns with a wildcard and the row of each, in the table's order.</summary>
    private static readonly ImmutableArray<(int Row, string Pattern)> ROWS_BY_PATTERN =
    [
        .. NAMED.SelectMany(
            (x, row) => x.Like.Where(HasWildcard).Select(like => (row, PatternOf(like)))
        ),
    ];

    private static readonly ImmutableArray<ImmutableArray<string>> NOT_LIKE =
    [
        .. NAMED.Select(x => x.NotLike.Select(PatternOf).ToImmutableArray()),
    ];

    private static readonly FrozenDictionary<string, string> EXTRA_DATA_BY_NAME =
        EXTRA_DATA.ToFrozenDictionary(
            x => x.Name,
            x => x.ExtraData,
            StringComparer.OrdinalIgnoreCase
        );

    /// <summary>
    /// The logic the server knows a definition by, or null when it knows none: by its classname,
    /// else a building block's that lowers by its custom params, else a clothing furni's or a song
    /// disk's by its special type, which hotels set without a logic of their own.
    /// </summary>
    public static string? LogicOf(
        string className,
        FurnitureCategory category,
        int totalStates,
        string? customParams
    ) =>
        LogicOf(className)
        ?? (
            MultiHeightFurniture.LowersByState(totalStates, customParams)
                ? MultiHeightFurniture.LOGIC_NAME
                : null
        )
        ?? category switch
        {
            FurnitureCategory.FigurePurchasableSet => PurchasableClothing.LOGIC_NAME,
            FurnitureCategory.TraxSong => SongDisks.LOGIC,
            _ => null,
        };

    /// <summary>
    /// The logic a classname stands for here, or null for one it names none: a crackable or a
    /// vending machine of Sulake's furni data, else the first of the table that matches it.
    /// </summary>
    public static string? LogicOf(string className) =>
        FurnitureBehaviours.LogicOf(className)
        ?? Match(className)
        ?? (
            FurnitureBehaviours.BaseName(className) is var name && name != className
                ? Match(name)
                : null
        );

    /// <summary>The extra data a definition of this classname starts with when it has none, or null.</summary>
    public static string? ExtraDataOf(string className) =>
        EXTRA_DATA_BY_NAME.GetValueOrDefault(className)
        ?? EXTRA_DATA_BY_NAME.GetValueOrDefault(FurnitureBehaviours.BaseName(className));

    /// <summary>The logic of the first row a name matches.</summary>
    private static string? Match(string name)
    {
        var first = ROWS_BY_NAME.TryGetValue(name, out var rows)
            ? rows.FirstOrDefault(row => !IsExcluded(row, name), NAMED.Length)
            : NAMED.Length;

        foreach (var (row, pattern) in ROWS_BY_PATTERN)
        {
            if (row >= first)
                break;

            if (IsLike(name, pattern) && !IsExcluded(row, name))
                return NAMED[row].Logic;
        }

        return first < NAMED.Length ? NAMED[first].Logic : null;
    }

    private static bool IsExcluded(int row, string name)
    {
        foreach (var pattern in NOT_LIKE[row])
            if (IsLike(name, pattern))
                return true;

        return false;
    }

    /// <summary>Whether a whole name matches, case aside as MySQL's collation compares.</summary>
    private static bool IsLike(string name, string pattern) =>
        FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true);

    /// <summary>Whether a SQL <c>LIKE</c> pattern has a <c>%</c> or a <c>_</c> that is not an underscore's own.</summary>
    private static bool HasWildcard(string like) =>
        like.Contains('%', StringComparison.Ordinal)
        || like.Replace("\\_", string.Empty, StringComparison.Ordinal)
            .Contains('_', StringComparison.Ordinal);

    /// <summary>A SQL <c>LIKE</c> pattern as .NET's own: <c>*</c> any run, <c>?</c> any one character.</summary>
    private static string PatternOf(string like)
    {
        var text = new StringBuilder(like.Length);

        for (var i = 0; i < like.Length; i++)
        {
            var c = like[i];

            if (c == '\\' && i + 1 < like.Length)
                c = like[++i];
            else if (c is '%' or '_')
            {
                text.Append(c == '%' ? '*' : '?');

                continue;
            }

            if (c is '*' or '?' or '\\')
                text.Append('\\');

            text.Append(c);
        }

        return text.ToString();
    }
}
