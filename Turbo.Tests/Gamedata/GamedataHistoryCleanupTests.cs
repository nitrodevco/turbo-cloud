using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.History;
using Turbo.Primitives.Figures;
using Turbo.Primitives.Furniture.Providers;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Texts;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// A change set past its time loses the rows it changed and stays in the histories that listed it,
/// saying how many there were. It can't be rolled back any more; a newer one still can.
/// </summary>
public sealed class GamedataHistoryCleanupTests : IDisposable
{
    private const int OLD = 1;
    private const int RECENT = 2;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly GamedataWriteLock _writes = new();
    private readonly ManualTimeProvider _time = new(ManualTimeProvider.FixedStart);
    private readonly GamedataHistoryService _history;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public GamedataHistoryCleanupTests()
    {
        _history = new GamedataHistoryService(
            _db,
            Options.Create(new GamedataConfig()),
            _fakes.Create<IFurnitureDefinitionProvider>(),
            _fakes.Create<IGamedataFileService>(),
            _writes,
            _fakes.Create<IHotelTextProvider>(),
            _fakes.Create<IFigureDataProvider>(),
            NullLogger<GamedataHistoryService>.Instance
        );

        InsertSet(OLD, daysAgo: 31, "a", "b");
        InsertSet(RECENT, daysAgo: 29, "c");
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task an_old_set_loses_its_changes_and_stays_in_the_history_that_lists_it()
    {
        (await CleanUpAsync(days: 30)).Should().Be(4);

        var texts = await _history.PageAsync(0, [GamedataRecordType.Text], Ct);

        texts.Total.Should().Be(2);
        texts
            .Sets.Select(x => (x.Id, x.ChangeCount, x.DetailsDeleted))
            .Should()
            .Equal((RECENT, 2, false), (OLD, 4, true));

        // Another kind's history never had it.
        (await _history.PageAsync(0, [GamedataRecordType.Variable], Ct)).Total.Should().Be(0);
        (await _history.GetChangesAsync(OLD, Ct))!.Value.Should().BeEmpty();
        (await _history.GetChangesAsync(RECENT, Ct))!.Value.Should().HaveCount(2);

        // The next day there is nothing left to do.
        (await CleanUpAsync(days: 30)).Should().Be(0);
    }

    [Fact]
    public async Task a_set_without_its_changes_cant_be_rolled_back_and_a_newer_one_can()
    {
        await CleanUpAsync(days: 30);

        var old = () => _history.RollbackAsync(OLD, new PlayerId(7), Ct);

        // Undoing nothing would mark it undone, with everything it changed still there.
        (await old.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*too old*");

        (await _history.RollbackAsync(RECENT, new PlayerId(7), Ct))!.Skipped.Should().BeEmpty();

        await using var dbCtx = await _db.CreateDbContextAsync(Ct);

        (await dbCtx.GamedataTexts.Select(x => x.Key).OrderBy(x => x).ToListAsync(Ct))
            .Should()
            .Equal("a", "b");
    }

    [Fact]
    public async Task zero_days_keeps_every_change()
    {
        (await CleanUpAsync(days: 0)).Should().Be(0);
        (await _history.GetChangesAsync(OLD, Ct))!.Value.Should().HaveCount(4);
    }

    private Task<int> CleanUpAsync(int days) =>
        new GamedataHistoryCleanup(
            _db,
            new TestOptionsMonitor<GamedataConfig>(new GamedataConfig { HistoryDetailDays = days }),
            _writes,
            _time,
            NullLogger<GamedataHistoryCleanup>.Instance
        ).RunAsync(Ct);

    /// <summary>An import that added these texts: the hotel's row and Habbo's of each.</summary>
    private void InsertSet(int id, int daysAgo, params string[] keys)
    {
        using var dbCtx = _db.CreateDbContext();

        foreach (var key in keys)
        {
            dbCtx.Add(new GamedataTextEntity { Key = key, Value = "Hello" });
            dbCtx.Add(
                new HabboTextEntity
                {
                    Key = key,
                    Value = "Hello",
                    HabboTextVersionEntityId = 1,
                }
            );
        }

        dbCtx.Add(
            new GamedataChangeSetEntity
            {
                Id = id,
                Kind = GamedataChangeKind.Import,
                Summary = "Habbo's texts",
                CreatedAt = _time.GetUtcNow().UtcDateTime.AddDays(-daysAgo),
                Changes =
                [
                    .. keys.SelectMany(key =>
                        new[] { GamedataRecordType.Text, GamedataRecordType.HabboText }.Select(
                            type =>
                                GamedataChangeSets.Change(
                                    type,
                                    key,
                                    null,
                                    $$"""{"key":"{{key}}","value":"Hello"}"""
                                )
                        )
                    ),
                ],
            }
        );
        dbCtx.SaveChanges();
    }
}
