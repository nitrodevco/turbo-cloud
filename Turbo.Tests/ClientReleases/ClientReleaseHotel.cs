using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Crypto;
using Turbo.Crypto.Configuration;
using Turbo.Database.Entities.ClientReleases;
using Turbo.Gamedata.ClientReleases;
using Turbo.Gamedata.ClientReleases.Building;
using Turbo.Gamedata.ClientReleases.Imager;
using Turbo.Gamedata.Configuration;
using Turbo.Primitives.ClientReleases.Enums;
using Turbo.Primitives.ClientReleases.Snapshots;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Networking;
using Turbo.Primitives.Networking.Protocol;
using Turbo.Primitives.Players;
using Turbo.Primitives.Settings;
using Turbo.Primitives.Texts;
using Turbo.Protocol;
using Turbo.Runtime.Jobs;
using Turbo.Tests.Assets;
using Turbo.Tests.Support;
using Turbo.WebApi.Configuration;

namespace Turbo.Tests.ClientReleases;

/// <summary>
/// A hotel that publishes its client, as the server builds it: the real service, protocol, key
/// pairs and publish connections over a SQLite database and a temp folder. Each target is a folder
/// that <see cref="Web"/> serves at an address of its own; one player is online. Given a
/// <see cref="ClientGitHost"/>, it has the programs to build the client from there.
/// </summary>
internal sealed class ClientReleaseHotel : IDisposable
{
    public const int PLAYER = 20;
    public const string GAMEDATA = "https://hotel.test/gamedata";

    /// <summary>Where the hotel's web host listens: on every address the machine has.</summary>
    public const string WEB_HOST = "http://0.0.0.0:8090";

    /// <summary>The file a build has for a hotel's ids, before it is any hotel's.</summary>
    public const string BUILT_HOTEL_FILE = "assets/hotel-0000000000000000.js";

    public static readonly PlayerId STAFF = new(7);

    private readonly string _temp = Directory.CreateTempSubdirectory("turbo-client-").FullName;
    private readonly AssetPublishHotel _assets = new();
    private readonly BuildCommands _commands;
    private CancellationTokenSource _stopping = new();

    public ClientReleaseHotel(ClientGitHost? git = null)
    {
        _commands = git?.Commands ?? new BuildCommands([], new Dictionary<string, string>());
        Fakes.Handlers["CreateClient"] = _ => new HttpClient(Web, disposeHandler: false);
        Fakes.Handlers["get_PublicUrl"] = _ => GAMEDATA;
        Fakes.Handlers["GetTextAsync"] = _ => Task.FromResult<string?>(null);
        Fakes.Handlers["GetOnlinePlayerIds"] = _ =>
            (IReadOnlyCollection<PlayerId>)new List<PlayerId> { new(PLAYER) };
        Fakes.Handlers["GetSessions"] = _ =>
            (IReadOnlyCollection<ISessionContext>)
                new List<ISessionContext> { Fakes.Create<ISessionContext>("open") };

        Protocol = PacketHarness.NewProtocol(Manifests, crypto: Crypto);
        Service = NewService();
    }

    public Fakes Fakes { get; } = new();

    public SqliteDb Db { get; } = new();

    public MemoryPacketManifestStore Manifests { get; } = new();

    public TestOptionsMonitor<CryptoConfig> Crypto { get; } = new(new CryptoConfig());

    /// <summary>Players are not warned and the ids stay, unless a test says so (<see cref="Shuffles"/>).</summary>
    public TestOptionsMonitor<ClientUpdateConfig> Config { get; } = new(ConfigOf(shuffle: false));

    public ManualTimeProvider? Clock { get; init; }

    public IPacketProtocol Protocol { get; private set; }

    public ClientReleaseService Service { get; private set; }

    private ClientReleaseStore Store { get; set; } = null!;

    public Site Web { get; } = new();

    /// <summary>The folder the releases, and the client's code, are in.</summary>
    public string ReleaseFolder => Path.Combine(_temp, "releases");

    /// <summary>The releases whose files are here, by id.</summary>
    public int[] Stored =>
        [
            .. Directory
                .EnumerateFiles(ReleaseFolder, "*.zip")
                .Select(x => int.Parse(Path.GetFileNameWithoutExtension(x)))
                .Order(),
        ];

    /// <summary>What the one connection was sent and told, by method.</summary>
    public string[] SessionCalls =>
        [.. Fakes.Log.Calls.Where(x => x.Key is "open").Select(x => x.Method)];

    /// <summary>The server started again, with the ids it has stored.</summary>
    public async Task RestartAsync(CancellationToken ct)
    {
        await _stopping.CancelAsync();
        await Service.StopAsync(ct);
        Service.Dispose();
        _stopping = new CancellationTokenSource();
        Protocol = PacketHarness.NewProtocol(Manifests, crypto: Crypto);
        await Protocol.ReloadAsync(ct);
        Service = NewService();
    }

    /// <summary>A folder target served at <c>https://&lt;name&gt;.test</c>, and the folder.</summary>
    public async Task<string> AddTargetAsync(string name, CancellationToken ct)
    {
        var folder = Path.Combine(_temp, "sites", name);

        Directory.CreateDirectory(folder);
        Web.Folders[$"{name}.test"] = folder;
        await Service.CreateTargetAsync(EditOf(name, folder), ct);

        return folder;
    }

    public static PublishTargetEdit EditOf(string name, string folder) =>
        new()
        {
            Name = name,
            Protocol = PublishProtocol.Folder,
            RemotePath = folder,
            PublicUrl = $"https://{name}.test",
        };

    public static ClientUpdateConfig ConfigOf(bool shuffle, int notice = 0) =>
        new()
        {
            ShuffleOnRelease = shuffle,
            ReloadNoticeSeconds = notice,
            PageCheckSeconds = 0,
        };

    /// <summary>Whether every client goes live with new packet ids.</summary>
    public void Shuffles(bool shuffle) => Config.Set(ConfigOf(shuffle));

    /// <summary>A build that is made but not live, which a deploy has next.</summary>
    public async Task<ClientReleaseEntity> AddReleaseAsync(
        IReadOnlyDictionary<string, string> files,
        CancellationToken ct
    )
    {
        var folder = Directory.CreateDirectory(Path.Combine(_temp, "dist")).FullName;

        foreach (var (path, content) in files)
        {
            var file = Path.Combine(folder, path);

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, content, ct);
        }

        try
        {
            return await Service.KeepAsync(
                await Store.PackAsync(folder, ct),
                STAFF,
                "main",
                "A commit",
                ct
            );
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Deploys a build as the job that made it does: what it ended with, or why it failed.</summary>
    public async Task<Deployed> DeployAsync(string build, CancellationToken ct) =>
        await DeployAsync(Files(build), ct);

    public async Task<Deployed> DeployAsync(
        IReadOnlyDictionary<string, string> files,
        CancellationToken ct
    )
    {
        var release = await AddReleaseAsync(files, ct);
        var progress = new Progress();

        try
        {
            var result = await Service.DeployBuiltAsync(release, progress, ct);

            return new Deployed(release.Id, result, null, progress.Lines);
        }
        catch (InvalidOperationException ex)
        {
            return new Deployed(release.Id, null, ex.Message, progress.Lines);
        }
    }

    /// <summary>The server started again, asked to publish the live release as it does: the job once it has ended.</summary>
    public async Task<ClientJobSnapshot> PublishAgainAsync(CancellationToken ct)
    {
        await Service.PublishAgainAtStartAsync(ct);
        await RestartAsync(ct);
        await Service.RepublishStaleAsync(ct);

        return await JobAsync(ct);
    }

    /// <summary>The job once it has ended.</summary>
    public async Task<ClientJobSnapshot> JobAsync(CancellationToken ct) =>
        await JobAsync(x => x.Status != ClientJobStatus.Running, ct);

    public async Task<ClientJobSnapshot> JobAsync(
        Func<ClientJobSnapshot, bool> reached,
        CancellationToken ct
    )
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        while (true)
        {
            if (Service.GetStatus().Job is { } job && reached(job))
                return job;

            await Task.Delay(5, timeout.Token);
        }
    }

    /// <summary>What a build leaves in <c>dist</c>, for a client with these packets more than the server's own.</summary>
    public static Dictionary<string, string> Files(string build, params string[] morePackets)
    {
        var stock = PacketIdMap.Default.ToManifest();

        return new()
        {
            ["index.html"] =
                $"<html><script defer src=\"/{BUILT_HOTEL_FILE}\"></script><script src=\"/assets/index-{build}.js\"></script></html>",
            [BUILT_HOTEL_FILE] = "globalThis.NitroPackets={};",
            [$"assets/index-{build}.js"] = $"client('{build}')",
            ["assets/vendor-1.js"] = "vendor",
            ["config/nitro-config.json"] = $$"""{"of":"{{build}}"}""",
            ["tsconfig.tsbuildinfo"] = "a leftover",
            ["client.json"] = JsonSerializer.Serialize(
                new
                {
                    format = 1,
                    build,
                    hotel = BUILT_HOTEL_FILE,
                    incoming = stock.Incoming.Keys.Concat(morePackets),
                    outgoing = stock.Outgoing.Keys,
                }
            ),
        };
    }

    /// <summary>What the page in a folder gives the client: the hotel's file it names, as JSON.</summary>
    public static JsonElement PacketsOf(string folder) =>
        JsonDocument
            .Parse(
                File.ReadLines(Path.Combine(folder, HotelFileOf(folder)))
                    .First()["globalThis.NitroPackets=".Length..]
                    .TrimEnd(';')
            )
            .RootElement;

    /// <summary>A published file's text.</summary>
    public static string Read(string folder, string path = "index.html") =>
        File.ReadAllText(Path.Combine(folder, path));

    /// <summary>The hotel's file the page in a folder names.</summary>
    public static string HotelFileOf(string folder)
    {
        var page = Read(folder);
        var from = page.IndexOf("assets/hotel-", StringComparison.Ordinal);

        return page[from..page.IndexOf('"', from)];
    }

    public static string? RevisionOf(string folder) =>
        PacketsOf(folder).GetProperty("revision").GetString();

    public void Dispose()
    {
        Service.Dispose();
        _stopping.Dispose();
        _assets.Dispose();
        Db.Dispose();
        // The client's code is in it, as git fetched it.
        ClientGitHost.DeleteFolder(_temp);
    }

    private ClientReleaseService NewService()
    {
        var time = Clock ?? TimeProvider.System;
        var http = Fakes.Create<IHttpClientFactory>();
        var keyPairs = new RsaKeyPairs(Crypto);
        var lifetime = new Fakes();
        var stopping = _stopping.Token;
        var options = Options.Create(new ClientUpdateConfig { Directory = ReleaseFolder });
        var store = Store = new ClientReleaseStore(
            options,
            new AssetPublishHotel.TestEnvironment(_temp),
            NullLogger<ClientReleaseStore>.Instance
        );
        var access = new Turbo.Gamedata.Assets.Publishing.PublishTargetAccess(
            Db,
            _assets.Sealer,
            _assets.Connections,
            _assets.Purger,
            NullLogger<Turbo.Gamedata.Assets.Publishing.PublishTargetAccess>.Instance
        );
        var git = new ClientGit(_commands, time);
        var imager = new ClientImager(
            store,
            Config,
            new ImagerSettings(
                Db,
                Options.Create(new GamedataConfig { Enabled = true, PublicUrl = GAMEDATA }),
                Options.Create(new WebApiConfig { Url = WEB_HOST })
            ),
            time,
            NullLogger<ClientImager>.Instance
        );

        lifetime.Handlers["get_ApplicationStopping"] = _ => stopping;
        // Whoever starts the service has a server that is up.
        lifetime.Handlers["get_ApplicationStarted"] = _ => new CancellationToken(canceled: true);

        return new ClientReleaseService(
            Db,
            Protocol,
            keyPairs,
            store,
            access,
            new ClientDeployRun(
                Db,
                Protocol,
                Fakes.Create<IGamedataHost>(),
                store,
                access,
                new ClientPageCheck(Config, http, time),
                new ClientReload(
                    Fakes.Create<ISessionGateway>(),
                    Fakes.Create<IGrainFactory>(),
                    Fakes.Create<IHotelTextProvider>(),
                    NullLogger<ClientReload>.Instance
                ),
                Config,
                time,
                NullLogger<ClientDeployRun>.Instance
            ),
            new ClientRepositories(
                Db,
                git,
                new ClientRepositorySealer(
                    options,
                    store,
                    NullLogger<ClientRepositorySealer>.Instance
                ),
                time,
                NullLogger<ClientRepositories>.Instance
            ),
            new ClientSourceBuild(
                _commands,
                git,
                store,
                imager,
                Config,
                time,
                NullLogger<ClientSourceBuild>.Instance
            ),
            imager,
            _assets.Store,
            Fakes.Create<IServerSettings>(),
            Config,
            lifetime.Create<IHostApplicationLifetime>(),
            time,
            NullLogger<ClientReleaseService>.Instance
        );
    }

    /// <summary>What became of a build that was deployed.</summary>
    internal sealed record Deployed(
        int ReleaseId,
        string? Result,
        string? Error,
        IReadOnlyList<string> Log
    );

    private sealed class Progress : IHostJobProgress
    {
        public List<string> Lines { get; } = [];

        public void Step(string phase, int total) { }

        public void Phase(string phase) { }

        public void Advance(bool failed = false) { }

        public void Log(string line) => Lines.Add(line);
    }

    /// <summary>The web servers of the targets.</summary>
    internal sealed class Site : HttpMessageHandler
    {
        /// <summary>The folder each host serves.</summary>
        public Dictionary<string, string> Folders { get; } = [];

        /// <summary>Hosts whose cache goes on giving this page, whatever is in the folder.</summary>
        public Dictionary<string, string> Cached { get; } = [];

        /// <summary>Told of each address the hotel asks for.</summary>
        public Action<Uri> Asked { get; set; } = _ => { };

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var address = request.RequestUri!;

            Asked(address);

            if (address.AbsolutePath == "/" && Cached.TryGetValue(address.Host, out var page))
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page) }
                );

            var folder = Folders.GetValueOrDefault(address.Host, "nowhere");
            var path = address.AbsolutePath == "/" ? "index.html" : address.AbsolutePath[1..];

            return Task.FromResult(
                File.Exists(Path.Combine(folder, path))
                    ? new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(Read(folder, path)),
                    }
                    : new HttpResponseMessage(HttpStatusCode.NotFound)
            );
        }
    }
}
