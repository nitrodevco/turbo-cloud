using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Turbo.Database.Furniture;

/// <summary>
/// The logics Habbo's stock furni are known by from their classnames, where the name is not the
/// logic's own: the pet products (<c>MapPetFurnitureLogic</c>, <c>AddPetHasBred</c>), the wired
/// chests and contracts (<c>AddWiredChests</c>) and the badge displays
/// (<c>MapBadgeDisplayLogic</c>), the achievement resolutions
/// (<c>MapAchievementResolutionLogic</c>), the counters (<c>ConsolidateCounterLogics</c>,
/// <c>MapHourglassCounterLogic</c>), the furni a
/// kick rolls (<c>ConsolidatePushableLogics</c>), the wired doors and floor switches
/// (<c>ConsolidateGateAndFloorSwitchLogics</c>), the plates pressed by standing on them
/// (<c>MapGuildGateAndPressurePlateLogics</c>), the Jungle Totem and the Vote Counter
/// (<c>MapTotemCostumeGateAndVoteCounterLogics</c>), each by the SQL <c>LIKE</c> patterns its migration matched
/// (<c>%</c> any run, <c>_</c> any one character, <c>\_</c> an underscore), and the Ancient boxes,
/// LTD copies of a wired box, by the box's. Those migrations gave the logic to the definitions a
/// hotel had when they ran, which on a new hotel is none: its furniture is imported from Habbo
/// after. So the import gives a definition it makes its logic from here
/// (<c>FurnitureBehaviourApplier</c> in Turbo.Gamedata), and a room gives it to a definition still
/// on the default logic (<c>RoomObjectLogics.Resolve</c> in Turbo.Rooms), so one imported before
/// has it too. A colour variant (<c>petfood1*2</c>) is matched by its name, then by the name before
/// its <c>*</c>.
/// </summary>
public static class StockFurnitureLogics
{
    /// <summary>Logics by name, the first that matches given: a name matching one of <c>Like</c> and none of <c>NotLike</c>.</summary>
    private static readonly (string Logic, string[] Like, string[] NotLike)[] NAMED =
    [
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
        // furniture_achievement_resolution to the client (MapAchievementResolutionLogic).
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
        // The counters with digits, one furniture_counter_clock to the client
        // (ConsolidateCounterLogics), and the hourglass, which has none (MapHourglassCounterLogic).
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
        // The Glass Door and the Wall Of Flame are gates, and the two floor switches one switch
        // (ConsolidateGateAndFloorSwitchLogics).
        ("gate", ["wf\\_glassdoor", "wf\\_firegate"], []),
        ("wf_floor_switch", ["wf\\_floor\\_switch1", "wf\\_floor\\_switch2"], []),
        // The plates pressed by standing on them (MapGuildGateAndPressurePlateLogics).
        (
            "pressure_plate",
            ["wf\\_pressureplate", "wf\\_ringplate", "wf\\_arrowplate", "wf\\_arrowplate\\_8dir"],
            []
        ),
        // The Jungle Totem is the 2009 totem's three pieces again, and the Vote Counter's logic has
        // the client's name for it (MapTotemCostumeGateAndVoteCounterLogics). The Costume Gate's is
        // its classname; Morningstar has no interaction for it, so one it brings is plain furniture.
        ("totem_leg", ["lt\\_r26\\_totem1"], []),
        ("totem_head", ["lt\\_r26\\_totem2"], []),
        ("totem_planet", ["lt\\_r26\\_totem3"], []),
        ("vote_counter", ["vote\\_count\\_add"], []),
        ("costume_gate", ["costume\\_gate"], []),
        // The furni a kick rolls, one furniture_pushable to the client (ConsolidatePushableLogics).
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
    /// The extra data a definition starts with when it has none, by name: the rare seed and the
    /// rebreed products reach only some rarities (<c>MapPetFurnitureLogic</c>, <c>AddPetHasBred</c>),
    /// and the Banzai puck is the pushable that plays Banzai (<c>ConsolidatePushableLogics</c>).
    /// </summary>
    /// <summary>
    /// The Banzai puck's extra data: what Habbo's own was seen to do (a step every 150 ms)
    /// where a pushable is otherwise played as a football.
    /// </summary>
    public const string BANZAI_PUCK = """{"pushable":{"PlaysBanzai":true,"StepMs":150}}""";

    private static readonly (string Name, string ExtraData)[] EXTRA_DATA =
    [
        ("mnstr_seed_rare", """{"monsterplant_seed":{"MinRarityLevel":1}}"""),
        ("mnstr_rebreed", """{"pet_rebreed":{"MaxRarityLevel":5}}"""),
        ("mnstr_rebreed_2", """{"pet_rebreed":{"MinRarityLevel":6,"MaxRarityLevel":8}}"""),
        ("mnstr_rebreed_3", """{"pet_rebreed":{"MinRarityLevel":9}}"""),
        ("bb_puck", BANZAI_PUCK),
    ];

    private static readonly (string Logic, Regex[] Like, Regex[] NotLike)[] PATTERNS =
    [
        .. NAMED.Select(x =>
            (x.Logic, x.Like.Select(LikeOf).ToArray(), x.NotLike.Select(LikeOf).ToArray())
        ),
    ];

    private static readonly FrozenDictionary<string, string> EXTRA_DATA_BY_NAME =
        EXTRA_DATA.ToFrozenDictionary(
            x => x.Name,
            x => x.ExtraData,
            StringComparer.OrdinalIgnoreCase
        );

    /// <summary>The logic a classname stands for here, or null for one it names none.</summary>
    public static string? LogicOf(string className) =>
        Match(className) ?? Match(FurnitureBehaviours.BaseName(className));

    /// <summary>The extra data a definition of this classname starts with when it has none, or null.</summary>
    public static string? ExtraDataOf(string className) =>
        EXTRA_DATA_BY_NAME.GetValueOrDefault(className);

    private static string? Match(string name)
    {
        foreach (var (logic, like, notLike) in PATTERNS)
        {
            if (like.Any(x => x.IsMatch(name)) && !notLike.Any(x => x.IsMatch(name)))
                return logic;
        }

        return null;
    }

    /// <summary>A SQL <c>LIKE</c> pattern as a whole-name match, case aside as MySQL's collation compares.</summary>
    private static Regex LikeOf(string pattern)
    {
        var text = new StringBuilder("^");

        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];

            if (c == '\\' && i + 1 < pattern.Length)
                text.Append(Regex.Escape(pattern[++i].ToString()));
            else if (c == '%')
                text.Append(".*");
            else if (c == '_')
                text.Append('.');
            else
                text.Append(Regex.Escape(c.ToString()));
        }

        return new Regex(
            text.Append('$').ToString(),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline
        );
    }
}
