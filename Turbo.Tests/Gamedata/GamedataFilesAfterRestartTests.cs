using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Files;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Plugins;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Settings;
using Turbo.Tests.Catalog;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// A server started again over the database it ran on: it serves the files it built before while
/// nothing they are made from changed, and builds them again for anything that did, by whatever
/// hand, while it was stopped.
/// </summary>
public sealed class GamedataFilesAfterRestartTests : IDisposable
{
    private const string PLUGIN = "theme";

    private readonly SentCommands _sent = new();
    private readonly CatalogFixture _catalog;
    private readonly LoadedPluginGamedata _plugins = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public GamedataFilesAfterRestartTests()
    {
        _catalog = new CatalogFixture(_sent);
        _catalog.Db.Insert(
            new GamedataProductEntity
            {
                Id = 1,
                Code = "a_sofa",
                Name = "Sofa",
            }
        );
        _catalog.Db.Insert(
            new GamedataTextEntity
            {
                Id = 1,
                Key = "greeting",
                Value = "Hello",
            }
        );
        _catalog.Db.Insert(
            new GamedataFigureEntity
            {
                Id = 1,
                Kind = FigureRecordKind.Color,
                Key = "1/1",
                Group = "1",
                Data = Color("AABBCC"),
            }
        );
    }

    public void Dispose() => _catalog.Dispose();

    /// <summary>Each file made from a whole table, with a column its build reads and an edit of it by hand.</summary>
    public static TheoryData<string, string, string, string, string> Files =>
        new()
        {
            {
                GamedataFiles.FURNITURE_DATA,
                "furniture_definitions",
                "public_name",
                "UPDATE furniture_definitions SET public_name = 'Grand chair' WHERE id = 10",
                "Grand chair"
            },
            {
                GamedataFiles.PRODUCT_DATA,
                "gamedata_products",
                "name",
                "UPDATE gamedata_products SET name = 'Grand sofa'",
                "Grand sofa"
            },
            {
                GamedataFiles.EXTERNAL_TEXTS,
                "gamedata_texts",
                "value",
                "UPDATE gamedata_texts SET value = 'Good day'",
                "greeting=Good day"
            },
            {
                GamedataFiles.FIGURE_DATA,
                "gamedata_figure_records",
                "data",
                "UPDATE gamedata_figure_records SET data = replace(data, 'AABBCC', 'DDEEFF')",
                "DDEEFF"
            },
        };

    [Theory]
    [MemberData(nameof(Files))]
    public async Task a_file_nothing_changed_is_served_without_reading_its_table(
        string file,
        string table,
        string column,
        string edit,
        string edited
    )
    {
        var before = await Started().GetCurrentAsync(file, Ct);
        Built(table, column).Should().BeTrue("there was no build of it");
        _sent.Clear();

        var after = await Started().GetCurrentAsync(file, Ct);

        after.File.Hash.Should().Be(before.File.Hash);
        after.Gzipped.Should().Equal(before.Gzipped);
        Built(table, column).Should().BeFalse("the build there is was made from the same");

        // As someone with a database client does while the server is stopped: no change set says so.
        await RunAsync(edit);

        Text(await Started().GetCurrentAsync(file, Ct)).Should().Contain(edited);
    }

    [Fact]
    public async Task furniture_sold_by_another_offer_since_is_built_again()
    {
        const string file = GamedataFiles.FURNITURE_DATA;

        Text(await Started().GetCurrentAsync(file, Ct))
            .Should()
            .Contain($"\"offerid\":{CatalogFixture.SOLD}");

        await RunAsync($"DELETE FROM catalog_products WHERE offer_id = {CatalogFixture.SOLD}");

        Text(await Started().GetCurrentAsync(file, Ct))
            .Should()
            .NotContain($"\"offerid\":{CatalogFixture.SOLD}");
    }

    [Fact]
    public async Task a_plugins_text_is_there_after_a_restart_only_while_the_plugin_is()
    {
        const string file = GamedataFiles.EXTERNAL_TEXTS;

        _catalog.Db.Insert(
            new GamedataPluginValueEntity
            {
                Id = 1,
                PluginKey = PLUGIN,
                RecordType = GamedataRecordType.Text,
                Key = "greeting",
                Value = "Hello",
            }
        );

        using (_plugins.Add(PLUGIN, () => { }))
            Text(await Started().GetCurrentAsync(file, Ct)).Should().Contain("greeting=Hello");

        Text(await Started().GetCurrentAsync(file, Ct)).Should().NotContain("greeting");

        using (_plugins.Add(PLUGIN, () => { }))
            Text(await Started().GetCurrentAsync(file, Ct)).Should().Contain("greeting=Hello");
    }

    [Fact]
    public async Task a_file_built_again_by_hand_is_the_one_a_restart_finds()
    {
        const string file = GamedataFiles.PRODUCT_DATA;
        // First by hash and by id, so it is the one found while both are under one origin.
        const string wrong = "0";

        var right = await Started().GetCurrentAsync(file, Ct);

        // A build that is not what the table gives, under what the table is now.
        await RunAsync(
            "INSERT INTO gamedata_builds (id, file, hash, content, size, made_from, created_at) "
                + $"SELECT 0, file, '{wrong}', x'00', 1, made_from, created_at FROM gamedata_builds "
                + $"WHERE file = '{file}'"
        );
        await RunAsync($"UPDATE gamedata_builds SET made_from = NULL WHERE hash <> '{wrong}'");
        (await Started().GetCurrentAsync(file, Ct)).File.Hash.Should().Be(wrong);

        (await Started().RebuildAsync(file, Ct)).File.Hash.Should().Be(right.File.Hash);

        (await Started().GetCurrentAsync(file, Ct)).File.Hash.Should().Be(right.File.Hash);
    }

    /// <summary>Whether a query read the column, and not only how many rows there are.</summary>
    private bool Built(string table, string column) =>
        _sent.Reading(table).Any(x => x.Contains($"\"{column}\"", StringComparison.Ordinal));

    /// <summary>The file service of a server that has just started: nothing in memory, the catalog read anew.</summary>
    private GamedataFileService Started() =>
        new(
            _catalog.Db,
            Options.Create(new GamedataConfig()),
            new FurnitureOfferCatalog(_catalog.NormalProvider(), _catalog.BuildersClubProvider()),
            _catalog.Fakes.Create<IServerSettings>(),
            _catalog.Fakes.Create<IAssetBundleStore>(),
            new ManualTimeProvider(),
            _plugins,
            NullLogger<GamedataFileService>.Instance
        );

    private async Task RunAsync(string sql)
    {
        await using var db = await _catalog.Db.CreateDbContextAsync(Ct);

        (await db.Database.ExecuteSqlRawAsync(sql, Ct)).Should().BePositive();
    }

    private static string Text(GamedataFileContent content) =>
        System.Text.Encoding.UTF8.GetString(GamedataBytes.Decompress(content.Gzipped));

    private static string Color(string hex) =>
        $$"""{"palette":1,"id":1,"index":0,"club":0,"selectable":true,"hex":"{{hex}}"}""";
}
