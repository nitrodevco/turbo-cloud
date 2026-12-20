using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Catalog;
using Turbo.Admin.Content;
using Turbo.Catalog.Providers;
using Turbo.Primitives.Catalog.Providers;
using Turbo.Tests.Catalog;
using Xunit;

namespace Turbo.Tests.Admin;

/// <summary>
/// The recycler's prize table as the panel manages it: levels with their odds and the furni of
/// each, the server's table reloaded with each change, and refused, with why, when a level is
/// none the client can show or is there already, or a prize is one of its level twice. A prize
/// is kept whether or not the table has its level and the hotel its furni, and given once both
/// are there. The hotel's furni are the fixture's: a chair, a poster and a pet item.
/// </summary>
public sealed class AdminRecyclerEditorTests : IDisposable
{
    private const string ACTOR = "panel:tester";

    private readonly CatalogFixture _catalog = new();
    private readonly RecyclerPrizeProvider _prizes;
    private readonly AdminRecyclerEditor _editor;

    public AdminRecyclerEditorTests()
    {
        _prizes = new RecyclerPrizeProvider(
            _catalog.Db,
            _catalog.Definitions,
            NullLogger<IRecyclerPrizeProvider>.Instance
        );
        _editor = new AdminRecyclerEditor(
            _catalog.Db,
            _prizes,
            _catalog.Definitions,
            NullLogger<AdminRecyclerEditor>.Instance
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _catalog.Dispose();

    /// <summary>The table as staff see it: each level with its odds and its furni.</summary>
    private async Task<(int Level, int Odds, string Furni)[]> TableAsync() =>
        [
            .. (await _editor.ListAsync(Ct)).Levels.Select(x =>
                (x.Level, x.Odds, string.Join(",", x.Prizes.Select(p => p.Furni)))
            ),
        ];

    /// <summary>What a recycle can give, as the server reads the table.</summary>
    private (int Level, int Odds, string Furni)[] Given() =>
        [
            .. _prizes
                .GetPrizeLevels()
                .Select(x =>
                    (x.Level, x.Odds, string.Join(",", x.Prizes.Select(p => p.ProductCode)))
                ),
        ];

    private Task<int> LevelAsync(int level, int odds) =>
        _editor.SaveLevelAsync(0, new RecyclerLevelRequest(level, odds), ACTOR, Ct);

    private Task<int> PrizeAsync(int level, string furni) =>
        _editor.SavePrizeAsync(0, new RecyclerPrizeRequest(level, furni), ACTOR, Ct);

    [Fact]
    public async Task The_table_is_its_levels_lowest_first_and_the_server_gives_what_the_hotel_has()
    {
        await LevelAsync(2, 40);
        await LevelAsync(1, 1);
        await PrizeAsync(2, "pet5");
        await PrizeAsync(2, "nothing");
        await PrizeAsync(1, "chair");
        await LevelAsync(3, 200);
        await PrizeAsync(3, "nothing");
        await PrizeAsync(5, "poster");

        (await TableAsync())
            .Should()
            .Equal((1, 1, "chair"), (2, 40, "pet5,nothing"), (3, 200, "nothing"));

        var table = await _editor.ListAsync(Ct);

        // A furni the hotel lacks is kept on the list, marked, and left out of what is given;
        // a level left with none is not offered, and neither is a prize of a level without odds.
        table
            .Levels.SelectMany(x => x.Prizes)
            .Select(x => (x.Furni, x.Known, x.Name))
            .Should()
            .Equal(
                ("chair", true, "chair"),
                ("pet5", true, "pet5"),
                ("nothing", false, null),
                ("nothing", false, null)
            );
        table.Unlevelled.Select(x => (x.Level, x.Furni)).Should().Equal((5, "poster"));
        Given().Should().Equal((1, 1, "chair"), (2, 40, "pet5"));

        // Once the table has the level, its prize is given.
        await LevelAsync(5, 900);

        (await _editor.ListAsync(Ct)).Unlevelled.Should().BeEmpty();
        Given().Should().Equal((1, 1, "chair"), (2, 40, "pet5"), (5, 900, "poster"));
    }

    [Fact]
    public async Task A_levels_odds_change_and_its_number_does_not()
    {
        var id = await LevelAsync(2, 40);

        await PrizeAsync(2, "pet5");
        await _editor.SaveLevelAsync(id, new RecyclerLevelRequest(2, 25), ACTOR, Ct);

        Given().Should().Equal((2, 25, "pet5"));

        var renumber = () => _editor.SaveLevelAsync(id, new RecyclerLevelRequest(3, 25), ACTOR, Ct);

        (await renumber.Should().ThrowAsync<ArgumentException>()).WithMessage(
            "Level 2 keeps its number; add level 3 instead."
        );
        (await TableAsync()).Should().Equal((2, 25, "pet5"));
    }

    [Theory]
    [InlineData(0, 5, "A level is numbered 1 to 8*")]
    [InlineData(9, 5, "A level is numbered 1 to 8*")]
    [InlineData(null, 5, "A level is numbered 1 to 8*")]
    [InlineData(3, 0, "A level's odds are one recycle in how many*")]
    [InlineData(3, null, "A level's odds are one recycle in how many*")]
    [InlineData(1, 5, "There is a level 1 already.")]
    public async Task A_level_the_table_cannot_hold_is_refused(int? level, int? odds, string why)
    {
        await LevelAsync(1, 1);

        var save = () =>
            _editor.SaveLevelAsync(0, new RecyclerLevelRequest(level, odds), ACTOR, Ct);

        (await save.Should().ThrowAsync<ArgumentException>()).WithMessage(why);
        (await TableAsync()).Should().Equal((1, 1, ""));
    }

    [Theory]
    [InlineData(0, "poster", "A prize is of a level numbered 1 to 8.")]
    [InlineData(9, "poster", "A prize is of a level numbered 1 to 8.")]
    [InlineData(null, "poster", "A prize is of a level numbered 1 to 8.")]
    [InlineData(1, " ", "A prize is a furni's classname*")]
    [InlineData(1, "CHAIR", "CHAIR is a prize of level 1 already.")]
    public async Task A_prize_of_no_level_or_that_its_level_has_is_refused(
        int? level,
        string furni,
        string why
    )
    {
        await LevelAsync(1, 1);
        await PrizeAsync(1, "chair");

        var save = () =>
            _editor.SavePrizeAsync(0, new RecyclerPrizeRequest(level, furni), ACTOR, Ct);

        (await save.Should().ThrowAsync<ArgumentException>()).WithMessage(why);
        (await TableAsync()).Should().Equal((1, 1, "chair"));
    }

    [Fact]
    public async Task Several_saved_at_once_leave_out_the_refused_and_a_dry_run_saves_none()
    {
        await LevelAsync(1, 1);

        BatchSave<RecyclerPrizeRequest>[] batch =
        [
            new(0, new RecyclerPrizeRequest(1, "chair")),
            new(0, new RecyclerPrizeRequest(9, "pet5")),
            new(0, new RecyclerPrizeRequest(1, "poster")),
        ];

        var planned = await _editor.SavePrizesAsync(batch, ACTOR, dryRun: true, Ct);

        planned
            .Select(x => x.Refusal)
            .Should()
            .Equal(null, "A prize is of a level numbered 1 to 8.", null);
        (await TableAsync()).Should().Equal((1, 1, ""));

        var saved = await _editor.SavePrizesAsync(batch, ACTOR, dryRun: false, Ct);

        saved.Select(x => x.Done).Should().Equal(true, false, true);
        Given().Should().Equal((1, 1, "chair,poster"));
    }

    [Fact]
    public async Task A_level_staff_delete_goes_with_its_prizes_and_one_a_plugin_takes_back_leaves_them()
    {
        var first = await LevelAsync(1, 1);
        var second = await LevelAsync(2, 40);

        await PrizeAsync(1, "chair");
        await PrizeAsync(1, "poster");
        await PrizeAsync(2, "pet5");

        // A plugin takes back the level it gave: the prizes under it are not its to take, and
        // wait under the level's number.
        var planned = await _editor.DeleteLevelsAsync(
            [first, 999],
            ACTOR,
            withPrizes: false,
            dryRun: true,
            Ct
        );

        planned.Select(x => (x.Done, x.Gone)).Should().Equal((true, false), (false, true));
        (await TableAsync()).Should().Equal((1, 1, "chair,poster"), (2, 40, "pet5"));

        await _editor.DeleteLevelsAsync([first], ACTOR, withPrizes: false, dryRun: false, Ct);

        (await TableAsync()).Should().Equal((2, 40, "pet5"));
        (await _editor.ListAsync(Ct))
            .Unlevelled.Select(x => x.Furni)
            .Should()
            .Equal("chair", "poster");
        Given().Should().Equal((2, 40, "pet5"));

        // The level entered again has them still.
        await LevelAsync(1, 3);
        Given().Should().Equal((1, 3, "chair,poster"), (2, 40, "pet5"));

        // Staff delete one: its prizes go with it, and nobody else's.
        (await _editor.DeleteLevelAsync(second, ACTOR, Ct)).Should().BeTrue();
        (await _editor.DeleteLevelAsync(second, ACTOR, Ct)).Should().BeFalse("it is gone already");
        (await TableAsync()).Should().Equal((1, 3, "chair,poster"));
        (await _editor.ListAsync(Ct)).Unlevelled.Should().BeEmpty();
    }
}
