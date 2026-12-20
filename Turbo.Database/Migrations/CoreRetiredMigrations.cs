using System.Collections.Frozen;

namespace Turbo.Database.Migrations;

/// <summary>
/// The emulator's own migrations it shipped and took back (<see cref="IRetiredMigrations"/>).
/// All but one only gave the definitions a hotel had the logic their classname stands for, which
/// the furni library now gives them (<c>StockFurnitureLogics</c>: on import, and its fix for furni
/// tagged wrong logic). <c>SeedCurrencyTypes</c> gave a hotel credits, duckets and diamonds: a
/// hotel's default data is content staff install now (the <c>starter</c> pack,
/// <c>docs/packs.md</c>), and a new hotel starts empty.
/// </summary>
public static class CoreRetiredMigrations
{
    public static readonly FrozenSet<string> Ids = FrozenSet.Create(
        "20260918060000_MapPetFurnitureLogic",
        "20261007200000_MapBadgeDisplayLogic",
        "20261008170000_MapFurnitureBehaviours",
        "20261009230000_MapConfigurationFurniLogic",
        "20261012100000_MapConfigurationControllerLogic",
        "20261012160000_MapRecolorableFurnitureLogic",
        "20261013120000_MapWiredLabelLogic",
        "20261018030000_MapOneWayDoorLogic",
        "20261018140000_MapCustomStackHeightLogic",
        "20261018163700_MapRollerSpeedAndWiredDisableLogic",
        "20261021143000_MapWiredLinkLogic",
        "20261101090000_SeedCurrencyTypes",
        "20261129120000_MapHopperAndClubGateLogic",
        "20261212120000_ConsolidateCounterLogics",
        "20261212130000_ConsolidatePushableLogics",
        "20261212140000_MapClothingChangeLogic",
        "20261212150000_ConsolidateGateAndFloorSwitchLogics",
        "20261213120000_MapHourglassCounterLogic",
        "20261217080000_MapAchievementResolutionLogic",
        "20261217120000_MapGuildGateAndPressurePlateLogics",
        "20261217130000_MapTotemCostumeGateAndVoteCounterLogics",
        "20261217190000_MapMultiHeightLogic",
        "20261217200000_MapFloatingLogic",
        "20261217210000_MapWaterAreaLogic"
    );
}
