using System.Net;
using System.Net.Http;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Gamedata;
using Turbo.Gamedata.Api;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// The client loads the files from its own subdomain, so every response must let any site read
/// it. A build is cached for good, so a copy the browser first loaded without an <c>Origin</c>
/// (opened in a tab) is the one the client's fetch later gets. What it answers with has to lead back to
/// the hotel's public address for the files, which need not end in <c>/gamedata</c>.
/// </summary>
public sealed class GamedataServerTests : IAsyncDisposable
{
    private const string HASH = "5f5e08b7717d531bd2c66587c9fa5ef29a962ec7";

    private readonly Turbo.WebApi.WebApiHost _server;
    private readonly HttpClient _http;
    private readonly Configured _config = new();

    public GamedataServerTests()
    {
        int port;

        port = TestPorts.Free();

        var services = new ServiceCollection()
            .AddSingleton<IGamedataFileService>(new OneBuild())
            .BuildServiceProvider();

        _server = TestWebHost.Build(
            $"http://127.0.0.1:{port}",
            new GamedataRoutes(services, _config)
        );
        _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}"),
        };
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _server.StopAsync(CancellationToken.None);
        await _server.DisposeAsync();
    }

    [Theory]
    [InlineData("/gamedata/furnidata_json/" + HASH)]
    [InlineData("/gamedata/furnidata_json/0")]
    [InlineData("/gamedata/hashes")]
    public async Task ARequestWithoutAnOrigin_IsStillMarkedReadableByAnySite(string path)
    {
        await _server.StartAsync(TestContext.Current.CancellationToken);

        using var response = await _http.GetAsync(path, TestContext.Current.CancellationToken);

        ((int)response.StatusCode).Should().BeLessThan(400);
        response
            .Headers.GetValues("Access-Control-Allow-Origin")
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be("*");
    }

    [Fact]
    public async Task ARequestFromTheClientsSite_GetsOneAllowOrigin()
    {
        await _server.StartAsync(TestContext.Current.CancellationToken);

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "/gamedata/furnidata_json/" + HASH
        );
        request.Headers.Add("Origin", "https://play.example.com");

        using var response = await _http.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal("*");
    }

    /// <summary>
    /// A web server that passes <c>https://gamedata.example.com/</c> on to <c>/gamedata/</c> leaves the
    /// answer as it is, so one naming <c>/gamedata</c> would send the client where nothing is.
    /// </summary>
    [Theory]
    [InlineData("https://gamedata.example.com")]
    [InlineData("https://example.com/gamedata")]
    public async Task TheCurrentBuild_IsBesideTheAddressItWasAskedAt(string root)
    {
        await _server.StartAsync(TestContext.Current.CancellationToken);

        using var response = await _http.GetAsync(
            "/gamedata/furnidata_json/0",
            TestContext.Current.CancellationToken
        );

        response.StatusCode.Should().Be(HttpStatusCode.TemporaryRedirect);
        new Uri(new Uri($"{root}/furnidata_json/0"), response.Headers.Location!)
            .Should()
            .Be($"{root}/furnidata_json/{HASH}");
    }

    [Theory]
    [InlineData("https://gamedata.example.com/", "https://gamedata.example.com")]
    [InlineData("https://example.com/gamedata", "https://example.com/gamedata")]
    [InlineData("", null)]
    public async Task TheHashes_AreAtTheAddressTheHotelGave(string publicUrl, string? root)
    {
        _config.Value = new GamedataConfig { Enabled = true, PublicUrl = publicUrl };
        await _server.StartAsync(TestContext.Current.CancellationToken);

        using var hashes = JsonDocument.Parse(
            await _http.GetStringAsync("/gamedata/hashes", TestContext.Current.CancellationToken)
        );

        hashes
            .RootElement.GetProperty("hashes")[0]
            .GetProperty("url")
            .GetString()
            .Should()
            .Be(
                $"{root ?? $"{_http.BaseAddress}gamedata"}/furnidata_json",
                "without one it is where the request came to"
            );
    }

    private sealed class Configured : IOptions<GamedataConfig>
    {
        public GamedataConfig Value { get; set; } = new() { Enabled = true };
    }

    /// <summary>Every file has the one build, by <see cref="HASH"/>.</summary>
    private sealed class OneBuild : IGamedataFileService
    {
        private static GamedataFileContent Content(string file) =>
            new(
                new GamedataFileSnapshot
                {
                    File = file,
                    Hash = HASH,
                    Size = 2,
                    BuiltAt = DateTime.UtcNow,
                },
                GamedataBytes.Compress("{}"u8.ToArray())
            );

        public Task<GamedataFileContent> GetCurrentAsync(string file, CancellationToken ct) =>
            Task.FromResult(Content(file));

        public Task<GamedataFileContent?> GetAsync(
            string file,
            string hash,
            CancellationToken ct
        ) => Task.FromResult<GamedataFileContent?>(hash == HASH ? Content(file) : null);

        public Task<GamedataFileContent> RebuildAsync(string file, CancellationToken ct) =>
            Task.FromResult(Content(file));

        public void Invalidate(string file) { }
    }
}
