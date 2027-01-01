using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans;
using Turbo.Crypto;
using Turbo.Crypto.Configuration;
using Turbo.Gamedata.ClientReleases;
using Turbo.Gamedata.ClientReleases.Building;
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
using Turbo.Tests.Assets;
using Turbo.Tests.Support;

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
    public const string HOOK = "https://builder.test/hook";
    public const string GAMEDATA = "https://hotel.test/gamedata";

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

    public TestOptionsMonitor<ClientUpdateConfig> Config { get; } =
        new(new ClientUpdateConfig { ReloadNoticeSeconds = 0, PageCheckSeconds = 0 });

    public ManualTimeProvider? Clock { get; init; }

    public IPacketProtocol Protocol { get; private set; }

    public ClientReleaseService Service { get; private set; }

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

    public async Task<ClientReleaseSnapshot> AddReleaseAsync(string build, CancellationToken ct) =>
        await AddReleaseAsync(Zip(Files(build)), ct);

    public Task<ClientReleaseSnapshot> AddReleaseAsync(byte[] zip, CancellationToken ct) =>
        Service.AddReleaseAsync(new MemoryStream(zip), ct);

    /// <summary>Deploys and waits for the job to end.</summary>
    public async Task<ClientJobSnapshot> DeployAsync(
        int? releaseId,
        bool shuffle,
        CancellationToken ct
    )
    {
        await Service.DeployAsync(releaseId, shuffle, STAFF, ct);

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
            if ((await Service.GetStatusAsync(timeout.Token)).Job is { } job && reached(job))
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

    public static byte[] Zip(IEnumerable<KeyValuePair<string, string>> files)
    {
        using var memory = new MemoryStream();

        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(path).Open());
                writer.Write(content);
            }
        }

        return memory.ToArray();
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
        Directory.Delete(_temp, recursive: true);
    }

    private ClientReleaseService NewService()
    {
        var time = Clock ?? TimeProvider.System;
        var http = Fakes.Create<IHttpClientFactory>();
        var keyPairs = new RsaKeyPairs(Crypto);
        var lifetime = new Fakes();
        var stopping = _stopping.Token;
        var options = Options.Create(new ClientUpdateConfig { Directory = ReleaseFolder });
        var store = new ClientReleaseStore(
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
        var hook = new ClientBuildHook(Config, http, NullLogger<ClientBuildHook>.Instance);
        var git = new ClientGit(_commands, time);

        lifetime.Handlers["get_ApplicationStopping"] = _ => stopping;

        return new ClientReleaseService(
            Db,
            Protocol,
            keyPairs,
            store,
            access,
            hook,
            new ClientDeployRun(
                Db,
                Protocol,
                Fakes.Create<IGamedataHost>(),
                store,
                access,
                new ClientPageCheck(Config, http, time),
                hook,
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
                Config,
                time,
                NullLogger<ClientSourceBuild>.Instance
            ),
            _assets.Store,
            Fakes.Create<IServerSettings>(),
            Config,
            lifetime.Create<IHostApplicationLifetime>(),
            time,
            NullLogger<ClientReleaseService>.Instance
        );
    }

    /// <summary>The web servers of the targets, and the builder's hook.</summary>
    internal sealed class Site : HttpMessageHandler
    {
        /// <summary>The folder each host serves.</summary>
        public Dictionary<string, string> Folders { get; } = [];

        /// <summary>Hosts whose cache goes on giving this page, whatever is in the folder.</summary>
        public Dictionary<string, string> Cached { get; } = [];

        public int HookCalls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var address = request.RequestUri!;

            if (address.ToString() == HOOK)
            {
                HookCalls++;

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            }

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
