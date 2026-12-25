using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Figures;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The figure data every change of looks is checked against: read whole once, compared with the
/// database now and then, and read again only when its records changed.
/// </summary>
public sealed class FigureDataProviderTests : IDisposable
{
    private const string TABLE = "gamedata_figure_records";

    private readonly SentCommands _sent = new();
    private readonly ManualTimeProvider _time = new();
    private readonly GamedataConfig _config = new();
    private readonly SqliteDb _db;
    private readonly FigureDataProvider _figures;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public FigureDataProviderTests()
    {
        _db = new SqliteDb(_sent);
        _figures = new FigureDataProvider(
            _db,
            Options.Create(_config),
            _time,
            NullLogger<FigureDataProvider>.Instance
        );
        _db.Insert(ChangeSet(5));
        _db.Insert(
            new GamedataFigureEntity
            {
                Id = 1,
                Kind = FigureRecordKind.Color,
                Key = "1/1",
                Group = "1",
                Data = Color(club: 0),
            }
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task records_that_did_not_change_are_not_read_again()
    {
        var first = await _figures.GetAsync(Ct);

        _sent.Clear();
        (await _figures.GetAsync(Ct)).Should().BeSameAs(first);
        _sent.Reading(TABLE).Should().BeEmpty();

        for (var i = 0; i < 2; i++)
        {
            Pass();
            (await _figures.GetAsync(Ct)).Should().BeSameAs(first);
        }

        // Asked how many there are and which is the newest, and never for the records.
        _sent.Reading(TABLE).Should().NotBeEmpty().And.NotContain(x => x.Contains("\"data\""));
    }

    [Fact]
    public async Task another_servers_edit_is_read_within_the_interval()
    {
        (await ClubAsync()).Should().Be(0);

        await EditElsewhereAsync(club: 2, changeSet: 6);

        // Not looked at yet.
        (await ClubAsync()).Should().Be(0);
        Pass();
        (await ClubAsync()).Should().Be(2);

        // Two servers at once: the edit numbered first is committed last.
        await EditElsewhereAsync(club: 1, changeSet: 4);
        Pass();
        (await ClubAsync()).Should().Be(1);
    }

    [Fact]
    public async Task an_edit_here_is_read_at_once()
    {
        (await ClubAsync()).Should().Be(0);

        await EditElsewhereAsync(club: 2, changeSet: 6);
        _figures.Invalidate();

        (await ClubAsync()).Should().Be(2);
    }

    private async Task<int> ClubAsync() => (await _figures.GetAsync(Ct)).Palettes[1].Colors[1].Club;

    private void Pass() => _time.Advance(TimeSpan.FromSeconds(_config.FigureCacheSeconds + 1));

    /// <summary>What an edit writes on another server: the record, and the change set it is kept as.</summary>
    private async Task EditElsewhereAsync(int club, int changeSet)
    {
        await using var ctx = await _db.CreateDbContextAsync(Ct);

        (await ctx.GamedataFigures.SingleAsync(Ct)).Data = Color(club);
        await ctx.SaveChangesAsync(Ct);
        _db.Insert(ChangeSet(changeSet));
    }

    private static GamedataChangeSetEntity ChangeSet(int id) =>
        new()
        {
            Id = id,
            Kind = GamedataChangeKind.Edit,
            Summary = "",
        };

    private static string Color(int club) =>
        $$"""{"palette":1,"id":1,"index":0,"club":{{club}},"selectable":true,"hex":"FFCB98"}""";
}
