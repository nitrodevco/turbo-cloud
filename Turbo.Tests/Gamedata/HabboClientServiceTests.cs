using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo.Client;
using Turbo.Habbo.Client;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Xunit;

namespace Turbo.Tests.Gamedata;

/// <summary>
/// Habbo's HTML client taken as nitro-studio takes it: each environment's clienturls names a
/// release, which is downloaded once, checked against its listing and its own manifest, kept, and
/// built from when its environment is followed. A release that is not what its listing says is
/// not kept, and says why.
/// </summary>
public sealed class HabboClientServiceTests : IDisposable
{
    private const string LISTING =
        "https://images.habbo.com/habbo-clients/classic-electron/win/prod/95_x/native-release.json";
    private const string ASAR =
        "https://images.habbo.com/habbo-clients/classic-electron/win/prod/95_x/app.asar";

    private readonly SqliteDb _db = new();
    private readonly AssetFolder _folder;
    private readonly Host _habbo = new();
    private readonly TestOptionsMonitor<GamedataConfig> _config = new(new GamedataConfig());

    public HabboClientServiceTests() => _folder = new AssetFolder(_db);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _folder.Dispose();
        _db.Dispose();
    }

    [Fact]
    public async Task A_release_an_environment_serves_is_downloaded_checked_and_followed()
    {
        var hab = "HAB\0 a library"u8.ToArray();
        var asar = TestClientRelease.Asar(
            (
                "release-manifest.json",
                TestClientRelease.Manifest("95_classic-js-x", ("generated/habbo-chat.hab", hab))
            ),
            ("generated/habbo-chat.hab", hab),
            ("habbo-air/launcher-build-info.json", """{"builtAtMs":1760000000000}"""u8.ToArray())
        );

        // Production serves no HTML client ("0" and no address); the sandbox does.
        _habbo.Serve(
            "https://www.habbo.com/gamedata/clienturls",
            """{"html-windows-version":"0"}"""
        );
        _habbo.Serve(
            "https://sandbox.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"95_classic-js-x","html-windows":"{{LISTING}}"}"""
        );
        _habbo.Serve(LISTING, TestClientRelease.Listing(asar));
        _habbo.Serve(ASAR, asar);

        var client = Client();
        var status = await client.CheckAsync(wait: true, Ct);

        status
            .Environments.Select(x => (x.Environment, x.LiveVersion, x.Version, x.Error))
            .Should()
            .Equal(
                ("production", null, null, null),
                ("sandbox", "95_classic-js-x", "95_classic-js-x", null)
            );
        status.Follow.Should().Be("sandbox");

        var release = status.Releases.Should().ContainSingle().Subject;

        release.Libraries.Should().Equal("generated/habbo-chat.hab");
        release.Environments.Should().Equal("sandbox");
        release.BuiltAt.Should().Be(DateTime.UnixEpoch.AddMilliseconds(1760000000000));

        var followed = await client.OpenFollowedAsync(Ct);

        followed!.Read("generated/habbo-chat.hab").Should().Equal(hab);
        followed
            .FileHashes["generated/habbo-chat.hab"]
            .Should()
            .Be(Convert.ToHexStringLower(SHA256.HashData(hab)));

        // Asked again, nothing is downloaded again.
        _habbo.Requests.Clear();
        await client.CheckAsync(wait: true, Ct);
        _habbo.Requests.Should().NotContain(ASAR);
    }

    [Fact]
    public async Task The_environment_built_from_is_the_setting_as_it_reads_now()
    {
        const string OLDER = "94_classic-js-x";
        const string OLDER_FOLDER =
            "https://images.habbo.com/habbo-clients/classic-electron/win/prod/94_x/";

        byte[] Release(string version, byte[] hab) =>
            TestClientRelease.Asar(
                (
                    "release-manifest.json",
                    TestClientRelease.Manifest(version, ("generated/habbo-chat.hab", hab))
                ),
                ("generated/habbo-chat.hab", hab)
            );

        var production = Release(OLDER, "HAB\0 production"u8.ToArray());
        var sandbox = Release(TestClientRelease.VERSION, "HAB\0 sandbox"u8.ToArray());

        _habbo.Serve(
            "https://www.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"{{OLDER}}","html-windows":"{{OLDER_FOLDER}}native-release.json"}"""
        );
        _habbo.Serve(
            OLDER_FOLDER + "native-release.json",
            TestClientRelease.Listing(production, releaseId: OLDER)
        );
        _habbo.Serve(OLDER_FOLDER + "app.asar", production);
        _habbo.Serve(
            "https://sandbox.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"{{TestClientRelease.VERSION}}","html-windows":"{{LISTING}}"}"""
        );
        _habbo.Serve(LISTING, TestClientRelease.Listing(sandbox));
        _habbo.Serve(ASAR, sandbox);

        // One service, as the hotel has one: it never restarts between these.
        var client = Client();

        // auto: production first, as both have a release.
        (await client.CheckAsync(wait: true, Ct)).Follow.Should().Be("production");
        (await client.OpenFollowedAsync(Ct))!.Version.Should().Be(OLDER);

        _config.Set(new GamedataConfig { ClientEnvironment = "sandbox" });

        (await client.GetStatusAsync(Ct)).Follow.Should().Be("sandbox");

        var followed = await client.OpenFollowedAsync(Ct);

        followed!.Version.Should().Be(TestClientRelease.VERSION);
        followed.Environment.Should().Be("sandbox");

        _config.Set(new GamedataConfig { ClientEnvironment = "production" });

        (await client.OpenFollowedAsync(Ct))!.Version.Should().Be(OLDER);
    }

    /// <summary>
    /// Two environments on two releases download side by side, each ending by writing what the
    /// other reads, while the panel reads the status. Windows refuses to replace or rewrite a file
    /// that is open, so without one gate over those files a download could fail there; elsewhere
    /// this passes either way.
    /// </summary>
    [Fact]
    public async Task Two_releases_downloaded_side_by_side_under_status_reads_are_both_kept()
    {
        const string OLDER = "94_classic-js-x";
        const string OLDER_FOLDER =
            "https://images.habbo.com/habbo-clients/classic-electron/win/prod/94_x/";
        const int ROUNDS = 20;

        var production = TestClientRelease.Asar(
            ("release-manifest.json", TestClientRelease.Manifest(OLDER))
        );
        var sandbox = TestClientRelease.Asar(
            ("release-manifest.json", TestClientRelease.Manifest(TestClientRelease.VERSION))
        );

        _habbo.Serve(
            "https://www.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"{{OLDER}}","html-windows":"{{OLDER_FOLDER}}native-release.json"}"""
        );
        _habbo.Serve(
            OLDER_FOLDER + "native-release.json",
            TestClientRelease.Listing(production, releaseId: OLDER)
        );
        _habbo.Serve(OLDER_FOLDER + "app.asar", production);
        _habbo.Serve(
            "https://sandbox.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"{{TestClientRelease.VERSION}}","html-windows":"{{LISTING}}"}"""
        );
        _habbo.Serve(LISTING, TestClientRelease.Listing(sandbox));
        _habbo.Serve(ASAR, sandbox);

        var client = Client();

        for (var round = 0; round < ROUNDS; round++)
        {
            using var reading = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            var reads = Task.Run(
                async () =>
                {
                    while (!reading.IsCancellationRequested)
                        await client.GetStatusAsync(Ct);
                },
                Ct
            );

            var status = await client.CheckAsync(wait: true, Ct);

            await reading.CancelAsync();
            await reads;

            status
                .Environments.Select(x => (x.Environment, x.Version, x.DownloadError))
                .Should()
                .Equal(("production", OLDER, null), ("sandbox", TestClientRelease.VERSION, null));

            (await client.ForgetAsync(OLDER, Ct)).Should().BeTrue();
            (await client.ForgetAsync(TestClientRelease.VERSION, Ct)).Should().BeTrue();
        }
    }

    [Fact]
    public async Task A_release_kept_is_opened_whole_to_download_and_one_not_kept_is_not()
    {
        var asar = TestClientRelease.Asar(
            ("release-manifest.json", TestClientRelease.Manifest(TestClientRelease.VERSION))
        );

        _habbo.Serve(
            "https://sandbox.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"{{TestClientRelease.VERSION}}","html-windows":"{{LISTING}}"}"""
        );
        _habbo.Serve(LISTING, TestClientRelease.Listing(asar));
        _habbo.Serve(ASAR, asar);

        var client = Client();

        await client.CheckAsync(wait: true, Ct);

        using (var file = await client.OpenReleaseAsync(TestClientRelease.VERSION, Ct))
        {
            using var copy = new MemoryStream();

            await file!.CopyToAsync(copy, Ct);
            copy.ToArray().Should().Equal(asar);
        }

        (await client.OpenReleaseAsync("96_classic-js-x", Ct)).Should().BeNull();
        // A name that is no release's is not looked for on disk.
        (await client.OpenReleaseAsync("../environments.json", Ct)).Should().BeNull();

        (await client.ForgetAsync(TestClientRelease.VERSION, Ct)).Should().BeTrue();
        (await client.OpenReleaseAsync(TestClientRelease.VERSION, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task A_release_that_is_not_what_its_listing_says_is_not_kept_and_says_why()
    {
        var asar = TestClientRelease.Asar(
            ("release-manifest.json", TestClientRelease.Manifest("95_classic-js-x"))
        );

        _habbo.Serve(
            "https://sandbox.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"95_classic-js-x","html-windows":"{{LISTING}}"}"""
        );
        // The listing's hash is another file's.
        _habbo.Serve(
            LISTING,
            TestClientRelease.Listing(
                asar,
                sha256: Convert.ToHexStringLower(SHA256.HashData("other"u8.ToArray()))
            )
        );
        _habbo.Serve(ASAR, asar);

        var status = await Client().CheckAsync(wait: true, Ct);

        status.Releases.Should().BeEmpty();
        status.Follow.Should().BeNull();

        var sandbox = status.Environments.Single(x => x.Environment == "sandbox");

        sandbox.Version.Should().BeNull();
        sandbox.DownloadError.Should().Contain("SHA-256");
        // Production did not answer at all: said, and the rest goes on.
        status.Environments.Single(x => x.Environment == "production").Error.Should().NotBeNull();
        Directory
            .EnumerateDirectories(Path.Combine(_folder.Store.Root, ".habbo-client", "releases"))
            .Should()
            .BeEmpty();
    }

    /// <summary>
    /// A download that ends at once is over when the check that waited for it answers, so the next
    /// check tries again. Many times over: one that ended before it was listed as running stayed
    /// listed, now and then and on a machine with few cores.
    /// </summary>
    [Fact]
    public async Task A_download_that_failed_is_tried_again_by_the_next_check()
    {
        const int ROUNDS = 50;

        _habbo.Serve(
            "https://sandbox.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"{{TestClientRelease.VERSION}}","html-windows":"{{LISTING}}"}"""
        );

        var client = Client();

        // Its listing is not there yet.
        for (var round = 1; round <= ROUNDS; round++)
        {
            var failed = Sandbox(await client.CheckAsync(wait: true, Ct));

            (failed.Downloading, failed.Version).Should().Be((false, null));
            failed.DownloadError.Should().NotBeNull();
            _habbo.Requests.Count(x => x == LISTING).Should().Be(round);
        }

        var asar = TestClientRelease.Asar(
            ("release-manifest.json", TestClientRelease.Manifest(TestClientRelease.VERSION))
        );

        _habbo.Serve(LISTING, TestClientRelease.Listing(asar));
        _habbo.Serve(ASAR, asar);

        var kept = Sandbox(await client.CheckAsync(wait: true, Ct));

        (kept.Downloading, kept.Version, kept.DownloadError)
            .Should()
            .Be((false, TestClientRelease.VERSION, null));

        static HabboClientEnvironmentSnapshot Sandbox(HabboClientStatus status) =>
            status.Environments.Single(x => x.Environment == "sandbox");
    }

    /// <summary>
    /// An environment goes back to a release still kept, just as a download for the other one ends
    /// and clears out what nothing uses: the release is kept for it, or is downloaded again. It was
    /// removed after the look at what is in use, and the environment left on a release that is gone.
    /// </summary>
    [Fact]
    public async Task A_release_taken_up_again_as_a_download_clears_out_the_old_ones_is_there()
    {
        const int ROUNDS = 20;

        for (var round = 0; round < ROUNDS; round++)
        {
            var (older, newer) = ($"94_classic-js-{round}", $"96_classic-js-{round}");
            var client = Client();

            // Kept, and no environment is on it any more.
            _config.Set(new GamedataConfig());
            ServeRelease("sandbox", older);
            await client.CheckAsync(wait: true, Ct);
            ServeRelease("sandbox", TestClientRelease.VERSION);
            await client.CheckAsync(wait: true, Ct);

            _config.Set(new GamedataConfig { ClientKeepReleases = 1 });
            ServeRelease("sandbox", newer);

            var ending = client.CheckAsync(wait: true, Ct);

            // The download is in place, and clears out next.
            while (On(await client.GetStatusAsync(Ct), "sandbox") != newer)
                await Task.Yield();

            ServeRelease("production", older);
            await Task.WhenAll(ending, client.CheckAsync(wait: true, Ct));

            var status = await client.GetStatusAsync(Ct);

            On(status, "production").Should().Be(older);
            On(status, "sandbox").Should().Be(newer);
            status.Releases.Select(x => x.Version).Should().Contain([older, newer]);

            _habbo.Serve(
                "https://www.habbo.com/gamedata/clienturls",
                """{"html-windows-version":"0"}"""
            );
            await client.ForgetAsync(older, Ct);
        }
    }

    /// <summary>
    /// A release forgotten while a check takes it up is gone and nobody is on it, or is downloaded
    /// again: never an environment on a release that is not there.
    /// </summary>
    [Fact]
    public async Task No_environment_is_left_on_a_release_forgotten_while_a_check_takes_it_up()
    {
        const int ROUNDS = 40;

        ServeRelease("production", TestClientRelease.VERSION);

        var client = Client();
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        // The panel reading the status: each step of the two waits its turn, so they mix.
        var reads = Enumerable
            .Range(0, 2)
            .Select(_ =>
                Task.Run(
                    async () =>
                    {
                        while (!reading.IsCancellationRequested)
                            await client.GetStatusAsync(Ct);
                    },
                    Ct
                )
            )
            .ToList();

        try
        {
            for (var round = 0; round < ROUNDS; round++)
            {
                await client.CheckAsync(wait: true, Ct);

                var check = client.CheckAsync(wait: true, Ct);

                // One that is not there waits one turn, so the two meet at every step in some round.
                for (var turn = 0; turn < round % 4; turn++)
                    (await client.OpenReleaseAsync("none", Ct)).Should().BeNull();

                await Task.WhenAll(check, client.ForgetAsync(TestClientRelease.VERSION, Ct));

                var status = await client.GetStatusAsync(Ct);

                (On(status, "production") is not null).Should().Be(status.Releases.Length == 1);
            }
        }
        finally
        {
            await reading.CancelAsync();
            await Task.WhenAll(reads);
        }
    }

    /// <summary>
    /// A program that keeps the releases its own way takes one through the source alone: told how
    /// far it is, and able to hold the file to its listing again later.
    /// </summary>
    [Fact]
    public async Task A_release_is_taken_without_the_service_that_keeps_them()
    {
        var hab = "HAB\0 a library"u8.ToArray();
        var asar = TestClientRelease.Asar(
            (
                "release-manifest.json",
                TestClientRelease.Manifest(TestClientRelease.VERSION, ("generated/a.hab", hab))
            ),
            ("generated/a.hab", hab)
        );

        _habbo.Serve(LISTING, TestClientRelease.Listing(asar));
        _habbo.Serve(ASAR, asar);

        var folder = Directory.CreateDirectory(Path.Combine(_folder.Store.Root, "taken")).FullName;
        var progress = new Progress();
        var taken = await new HabboClientSource(_habbo).DownloadAsync(
            LISTING,
            folder,
            progress,
            Ct
        );
        var path = Path.Combine(folder, HabboClientSource.ASAR_FILE);

        taken.Source.Should().Be(ASAR);
        taken.ReleaseId.Should().Be(TestClientRelease.VERSION);
        taken.Files.Should().ContainSingle().Which.Path.Should().Be("generated/a.hab");
        progress.Said.Should().Equal($"from {ASAR}: {asar.Length}", "1 files", "one checked");
        progress.Bytes.Should().Be(asar.Length);

        var listing = taken.Listing!;

        (await HabboClientSource.MatchesAsync(path, listing.Size, listing.Sha256, Ct))
            .Should()
            .BeTrue();

        // The same size, another file.
        asar[^1] ^= 1;
        await File.WriteAllBytesAsync(path, asar, Ct);
        (await HabboClientSource.MatchesAsync(path, listing.Size, listing.Sha256, Ct))
            .Should()
            .BeFalse();
    }

    private sealed class Progress : IHabboClientDownloadProgress
    {
        public List<string> Said { get; } = [];

        public long Bytes { get; private set; }

        public void Downloading(string url, HabboClientListing? listing, long? size) =>
            Said.Add($"from {url}: {size}");

        public void Received(long bytes) => Bytes = bytes;

        public void Checking(int files) => Said.Add($"{files} files");

        public void Checked() => Said.Add("one checked");
    }

    /// <summary>The release an environment is on.</summary>
    private static string? On(HabboClientStatus status, string environment) =>
        status.Environments.Single(x => x.Environment == environment).Version;

    /// <summary>A release of its own folder, which the environment's hotel names from now on.</summary>
    private void ServeRelease(string environment, string version)
    {
        var host = environment == "production" ? "www" : "sandbox";
        var folder = $"https://images.habbo.com/habbo-clients/classic-electron/win/prod/{version}/";
        var asar = TestClientRelease.Asar(
            ("release-manifest.json", TestClientRelease.Manifest(version))
        );

        _habbo.Serve(
            folder + "native-release.json",
            TestClientRelease.Listing(asar, releaseId: version)
        );
        _habbo.Serve(folder + "app.asar", asar);
        _habbo.Serve(
            $"https://{host}.habbo.com/gamedata/clienturls",
            $$"""{"html-windows-version":"{{version}}","html-windows":"{{folder}}native-release.json"}"""
        );
    }

    private HabboClientService Client() =>
        new(
            _habbo,
            _folder.Store.ClientOptions(_config),
            TimeProvider.System,
            NullLogger<HabboClientService>.Instance
        );

    /// <summary>Habbo's hosts: what they serve by address, 404 for the rest.</summary>
    private sealed class Host : HttpMessageHandler, IHttpClientFactory
    {
        private readonly ConcurrentDictionary<string, byte[]> _files = new();

        public ConcurrentQueue<string> Requests { get; } = new();

        public void Serve(string url, string text) => _files[url] = Encoding.UTF8.GetBytes(text);

        public void Serve(string url, byte[] data) => _files[url] = data;

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var url = request.RequestUri!.ToString();

            Requests.Enqueue(url);

            return Task.FromResult(
                _files.TryGetValue(url, out var data)
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(data),
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
        }
    }
}
