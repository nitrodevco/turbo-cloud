using System.Net.Http;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo;
using Turbo.Habbo;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The newest of Habbo's versions, which every gamedata page of the panel waits on: told without
/// reading the file each keeps, megabytes for a line about it.
/// </summary>
public sealed class HabboVersionTests : IDisposable
{
    private static readonly DateTime CHECKED = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    private readonly SentCommands _sent = new();
    private readonly SqliteDb _db;
    private readonly HabboReleaseService _releases;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public HabboVersionTests()
    {
        _db = new SqliteDb(_sent);
        _releases = new HabboReleaseService(
            _db,
            Options.Create(new GamedataConfig()),
            new HabboGamedataClient(
                new Fakes().Create<IHttpClientFactory>(),
                NullLogger<HabboGamedataClient>.Instance
            ),
            TimeProvider.System,
            NullLogger<HabboReleaseService>.Instance
        );
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task the_newest_versions_are_told_without_reading_the_files_they_keep()
    {
        _db.Insert(Release(1, "com", "old"));
        _db.Insert(Release(2, "com", "new"));
        // Another hotel's, found later.
        _db.Insert(Release(3, "de", "other"));
        _db.Insert(
            new HabboTextVersionEntity
            {
                Id = 4,
                Domain = "com",
                Hash = "texts",
                Content = [1],
                TextCount = 40,
                CheckedAt = CHECKED,
            }
        );
        _db.Insert(
            new HabboProductVersionEntity
            {
                Id = 5,
                Domain = "com",
                Hash = "products",
                Content = [1],
                ProductCount = 50,
                CheckedAt = CHECKED,
            }
        );
        _db.Insert(
            new HabboFigureVersionEntity
            {
                Id = 6,
                Domain = "com",
                Hash = "figures",
                Content = [1],
                SetCount = 60,
                ColorCount = 61,
                CheckedAt = CHECKED,
            }
        );
        _db.Insert(
            new HabboVariableVersionEntity
            {
                Id = 7,
                Domain = "com",
                Hash = "variables",
                Content = [1],
                VariableCount = 70,
                CheckedAt = CHECKED,
            }
        );
        _sent.Clear();

        var release = await _releases.GetLatestAsync(Ct);
        var texts = await _releases.GetLatestTextsAsync(Ct);
        var products = await _releases.GetLatestProductsAsync(Ct);
        var figures = await _releases.GetLatestFiguresAsync(Ct);
        var variables = await _releases.GetLatestVariablesAsync(Ct);

        release!.Id.Should().Be(2);
        release.Revision.Should().Be("new");
        release.FurnitureCount.Should().Be(20);
        release.CheckedAt.Should().Be(CHECKED);
        release.ImportedAt.Should().BeNull();
        texts!.TextCount.Should().Be(40);
        products!.ProductCount.Should().Be(50);
        (figures!.SetCount, figures.ColorCount).Should().Be((60, 61));
        variables!.VariableCount.Should().Be(70);

        foreach (
            var (table, file) in new[]
            {
                ("habbo_releases", "furniture_data"),
                ("habbo_text_versions", "content"),
                ("habbo_product_versions", "content"),
                ("habbo_figure_versions", "content"),
                ("habbo_variable_versions", "content"),
            }
        )
            _sent.Reading(table).Should().ContainSingle().Which.Should().NotContain($"\"{file}\"");
    }

    private static HabboReleaseEntity Release(int id, string domain, string revision) =>
        new()
        {
            Id = id,
            Domain = domain,
            Revision = revision,
            FurnitureDataHash = revision,
            FurnitureData = [1],
            FurnitureCount = id * 10,
            CheckedAt = CHECKED,
        };
}
