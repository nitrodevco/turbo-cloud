using System.Collections.Frozen;

namespace Turbo.Database.Migrations;

/// <summary>
/// The emulator's own migrations it shipped and took back (<see cref="IRetiredMigrations"/>). They
/// only wrote rows, which a migration no longer does: what a new hotel starts with is
/// <c>scripts/sql/fresh-start.sql</c>, what an old hotel's rows need is
/// <c>scripts/sql/upgrade-old-rows.sql</c>, and the logic a definition's classname stands for comes
/// from the furni library (<c>StockFurnitureLogics</c>).
/// </summary>
public static class CoreRetiredMigrations
{
    public static readonly FrozenSet<string> Ids = FrozenSet.Create(
        "20260918060000_MapPetFurnitureLogic",
        "20260918130000_SeedPetBreeds",
        "20260920080000_SeedHabboClubOffers",
        "20260923041400_SeedGuildBadgeParts",
        "20260927055600_SeedChatStyles",
        "20260927115500_SeedBonusBag2026",
        "20260928044000_SeedPermissions",
        "20261007072042_MoveBuildersClubFurniIdsIntoClientBand",
        "20261007200000_MapBadgeDisplayLogic",
        "20261008150000_GiveMonsterplantsABody",
        "20261008170000_MapFurnitureBehaviours",
        "20261009090000_GrantGiftCommand",
        "20261009113800_SeedUnlawfulActivityTopics",
        "20261009200000_SeedEvidencedCfhTopics",
        "20261009230000_MapConfigurationFurniLogic",
        "20261009233400_SeedQuestCampaigns",
        "20261009233500_SeedOfficialCfhTopicTree",
        "20261012100000_MapConfigurationControllerLogic",
        "20261012160000_MapRecolorableFurnitureLogic",
        "20261013120000_MapWiredLabelLogic",
        "20261016130000_SeedOfficialCfhTopicNames",
        "20261017233000_MoveStarterRoomPictureAddress",
        "20261018020000_AlignWiredGameFurniUsage",
        "20261018030000_MapOneWayDoorLogic",
        "20261018140000_MapCustomStackHeightLogic",
        "20261018163700_MapRollerSpeedAndWiredDisableLogic",
        "20261018230000_StoreListSettingsWhole",
        "20261021100000_MapRoomBrandingAndTonerLogic",
        "20261021143000_MapWiredLinkLogic",
        "20261101090000_SeedCurrencyTypes",
        "20261122200000_MoveRoomLimitSettingsToRooms",
        "20261129120000_MapHopperAndClubGateLogic",
        "20261212120000_ConsolidateCounterLogics",
        "20261212130000_ConsolidatePushableLogics",
        "20261212140000_MapClothingChangeLogic",
        "20261212150000_ConsolidateGateAndFloorSwitchLogics",
        "20261213120000_MapHourglassCounterLogic",
        "20261216120000_RemoveCanadianBadgeBundles",
        "20261217080000_MapAchievementResolutionLogic",
        "20261217120000_MapGuildGateAndPressurePlateLogics",
        "20261217130000_MapTotemCostumeGateAndVoteCounterLogics",
        "20261217190000_MapMultiHeightLogic",
        "20261217200000_MapFloatingLogic",
        "20261217210000_MapWaterAreaLogic",
        "20261221050345_ReadFurnitureDirectionsFromVisualization"
    );
}
