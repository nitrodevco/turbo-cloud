using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// Habbo's furniture files, downloaded and read once per asset and revision, and kept
/// (<see cref="HabboFurnitureFiles"/>).
/// </summary>
public sealed class HabboFurnitureFilesTests : IDisposable
{
    private const string BELL = "sfx_bells";
    private const int REVISION = 61856;

    private readonly SqliteDb _db = new();
    private readonly Host _host = new();
    private readonly HabboFurnitureFiles _files;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public HabboFurnitureFilesTests() =>
        _files = new HabboFurnitureFiles(
            _db,
            Options.Create(new GamedataConfig()),
            new HabboGamedataClient(_host, NullLogger<HabboGamedataClient>.Instance),
            NullLogger<HabboFurnitureFiles>.Instance
        );

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task a_file_read_before_its_directions_were_kept_is_read_again_for_them()
    {
        // The bell's file, read before Turbo kept its directions. Its logic gives 0 and its
        // visualization 0 and 2, and Habbo placed a bell facing 2 (official client capture
        // 2026-12-21): the visualization's are the ones kept.
        _db.Insert(
            new HabboFurnitureAssetEntity
            {
                AssetName = BELL,
                Revision = REVISION,
                States = 1,
            }
        );
        _host.Files[$"https://images.habbo.com/dcr/hof_furni/{REVISION}/{BELL}.swf"] = Bell();

        var item = new JsonObject { ["classname"] = BELL, ["revision"] = REVISION };
        var missing = HabboFurnitureFiles.Missing(
            [HabboFurnitureFiles.FileOf(item)],
            await _files.LoadAsync(Ct)
        );

        missing.Should().Equal((BELL, REVISION));

        await _files.FetchAsync(missing, _ => { }, Ct);

        var known = await _files.LoadAsync(Ct);

        known[(BELL, REVISION)].Directions.Should().Equal(0, 2);
        HabboFurnitureFiles.Missing([HabboFurnitureFiles.FileOf(item)], known).Should().BeEmpty();
    }

    /// <summary>A bundle of the bell as Habbo's converter lays one out.</summary>
    private static byte[] Bell()
    {
        var data = new JsonObject
        {
            ["type"] = BELL,
            ["logicType"] = "furniture_soundblock",
            ["visualizationType"] = "furniture_animated",
            ["logic"] = new JsonObject
            {
                ["model"] = new JsonObject { ["directions"] = new JsonArray(0) },
            },
            ["visualizations"] = new JsonArray(
                new JsonObject { ["size"] = 1, ["layerCount"] = 1 },
                new JsonObject
                {
                    ["size"] = 64,
                    ["layerCount"] = 1,
                    ["directions"] = new JsonArray(
                        new JsonObject { ["id"] = 0 },
                        new JsonObject { ["id"] = 2 }
                    ),
                }
            ),
        };
        var file = new MemoryStream();

        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = zip.CreateEntry($"{BELL}.json").Open())
            JsonSerializer.Serialize(entry, data);

        return file.ToArray();
    }

    /// <summary>Habbo's hosts: what they serve by address, 404 for the rest.</summary>
    private sealed class Host : HttpMessageHandler, IHttpClientFactory
    {
        public System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> Files { get; } =
            new();

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                Files.TryGetValue(request.RequestUri!.ToString(), out var data)
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(data),
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
    }
}
