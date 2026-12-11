namespace Turbo.Catalog.Configuration;

/// <summary>
/// The prize table a hotel that configures none gets: the "Eco" furni line, with the odds 1:5,
/// 1:40, 1:200 and 1:2000 above the first level. The client has no table of its own - it draws
/// whatever <c>RecyclerPrizes</c> carries - so this is a starting point, not a record of Habbo's.
/// </summary>
internal static class RecyclerPrizeDefaults
{
    public static RecyclerPrizeLevelConfig[] Levels { get; } =
    [
        new()
        {
            Level = 1,
            Odds = 1,
            Furni = ["eco_fruits1", "eco_fruits2", "eco_fruits3", "eco_mushroom1", "eco_mushroom2"],
        },
        new()
        {
            Level = 2,
            Odds = 5,
            Furni =
            [
                "eco_chair1",
                "eco_chair2",
                "eco_chair3",
                "eco_lamp1",
                "eco_lamp2",
                "eco_lamp3",
                "eco_light1",
                "eco_light2",
                "eco_light3",
            ],
        },
        new()
        {
            Level = 3,
            Odds = 40,
            Furni =
            [
                "eco_table1",
                "eco_table2",
                "eco_table3",
                "eco_curtains1",
                "eco_curtains2",
                "eco_curtains3",
            ],
        },
        new()
        {
            Level = 4,
            Odds = 200,
            Furni = ["eco_sofa1", "eco_sofa2", "eco_sofa3"],
        },
        new()
        {
            Level = 5,
            Odds = 2000,
            Furni = ["eco_tree1", "eco_tree2"],
        },
    ];
}
