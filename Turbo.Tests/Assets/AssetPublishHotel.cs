using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Net.Http;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Habbo;
using Turbo.Gamedata.Pets;
using Turbo.Habbo;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Gamedata.Snapshots;
using Turbo.Primitives.Pets.Providers;
using Turbo.Primitives.Players;
using Turbo.Tests.Support;

namespace Turbo.Tests.Assets;

/// <summary>
/// A hotel's bundle store and publishing as the server builds them, in a temp folder over a SQLite
/// database: the real store, jobs, sealer, connections and publish service. Bundles are written to
/// the store with their rows; <see cref="TargetFolder"/> is an empty folder to publish to.
/// </summary>
internal sealed class AssetPublishHotel : IDisposable
{
    public static readonly PlayerId STAFF = new(7);

    /// <summary>Where the fake Cloudflare answers; nothing here reaches the real one.</summary>
    public const string CLOUDFLARE_API = "http://cloudflare.test/client/v4";

    private readonly string _temp = Directory
        .CreateTempSubdirectory("turbo-asset-publish-")
        .FullName;

    public AssetPublishHotel(int concurrency = 2)
    {
        Directory.CreateDirectory(TargetFolder);

        var config = Options.Create(
            new AssetBundleConfig
            {
                Directory = Path.Combine(_temp, "store"),
                PublishConcurrency = concurrency,
                PublishTimeoutSeconds = 5,
                CloudflareApiUrl = CLOUDFLARE_API,
            }
        );

        Store = new AssetBundleStore(Db, config, new TestEnvironment(_temp));
        Pets = new PetLibraries(Db, NullLogger<PetLibraries>.Instance);

        Fakes.Handlers["CreateClient"] = call =>
            (string)call.Args[0]! == CloudflarePurge.HTTP_CLIENT
                ? new HttpClient(Cloudflare, disposeHandler: false)
                : new HttpClient(new HabboHost(Habbo), disposeHandler: true);

        // A variable saved is kept in the database, as the variable service keeps it.
        Fakes.Handlers[nameof(IGamedataVariableService.SaveAsync)] = call =>
        {
            using var dbCtx = Db.CreateDbContext();
            var key = (string)call.Args[0]!;
            var row = dbCtx.GamedataVariables.SingleOrDefault(x => x.Key == key);

            if (row is null)
                dbCtx.GamedataVariables.Add(
                    new GamedataVariableEntity { Key = key, Value = (string)call.Args[1]! }
                );
            else
                row.Value = (string)call.Args[1]!;

            dbCtx.SaveChanges();

            return Task.FromResult<VariableEntrySnapshot>(null!);
        };
        // The ones given that it has none of, as the variable service seeds them.
        Fakes.Handlers[nameof(IGamedataVariableService.SeedAsync)] = call =>
        {
            using var dbCtx = Db.CreateDbContext();
            var had = dbCtx.GamedataVariables.Select(x => x.Key).ToHashSet();
            var added = ((IReadOnlyDictionary<string, string>)call.Args[0]!)
                .Where(x => !had.Contains(x.Key))
                .Select(x => new GamedataVariableEntity { Key = x.Key, Value = x.Value })
                .ToList();

            dbCtx.GamedataVariables.AddRange(added);
            dbCtx.SaveChanges();

            return Task.FromResult<GamedataChangeSetSnapshot?>(
                added.Count == 0
                    ? null
                    : new GamedataChangeSetSnapshot
                    {
                        Id = 2,
                        Kind = GamedataChangeKind.Edit,
                        Summary = (string)call.Args[1]!,
                        PlayerId = null,
                        ChangeCount = added.Count,
                        CreatedAt = DateTime.UtcNow,
                    }
            );
        };
        Fakes.Handlers[nameof(IAssetSyncService.PreviewAsync)] = _ =>
            Task.FromResult(
                new AssetSyncPreview
                {
                    Domain = "com",
                    Revision = "r",
                    ListedAt = DateTime.UtcNow,
                    Kinds =
                    [
                        .. new[]
                        {
                            AssetBundleKind.Furniture,
                            AssetBundleKind.Figure,
                            AssetBundleKind.Effect,
                            AssetBundleKind.Pet,
                            AssetBundleKind.CatalogImage,
                            AssetBundleKind.LibraryImage,
                        }.Select(kind => new AssetSyncKindPreview
                        {
                            Kind = kind,
                            Listed = true,
                            HabboLibraries = 2,
                            UpToDate = Whole.Contains(kind) ? 2 : 1,
                            Uploads = 0,
                            New = Whole.Contains(kind) ? 0 : 1,
                            Updated = 0,
                            Items = ImmutableArray<AssetSyncPendingItem>.Empty,
                            Truncated = false,
                        }),
                    ],
                }
            );
        Fakes.Handlers[nameof(IGamedataVariableService.SetAsync)] = call =>
        {
            using var dbCtx = Db.CreateDbContext();
            var changed = 0;

            foreach (var (key, value) in (IReadOnlyDictionary<string, string>)call.Args[0]!)
            {
                var row = dbCtx.GamedataVariables.SingleOrDefault(x => x.Key == key);

                if (row?.Value == value)
                    continue;

                if (row is null)
                    dbCtx.GamedataVariables.Add(
                        new GamedataVariableEntity { Key = key, Value = value }
                    );
                else
                    row.Value = value;

                changed++;
            }

            dbCtx.SaveChanges();

            // As the service answers: the change set made, none when every one held its value.
            return Task.FromResult<GamedataChangeSetSnapshot?>(
                changed == 0
                    ? null
                    : new GamedataChangeSetSnapshot
                    {
                        Id = 1,
                        Kind = GamedataChangeKind.Edit,
                        Summary = (string)call.Args[1]!,
                        PlayerId = ((PlayerId)call.Args[2]!).Value,
                        ChangeCount = changed,
                        CreatedAt = DateTime.UtcNow,
                    }
            );
        };
        Jobs = new AssetJobs(
            config,
            new Fakes().Create<IHostApplicationLifetime>(),
            TimeProvider.System,
            NullLogger<IAssetJobs>.Instance
        );
        Sealer = new AssetPasswordSealer(config, Store, NullLogger<AssetPasswordSealer>.Instance);
        Connections = new PublishConnections(config, NullLogger<PublishConnections>.Instance);
        Purger = new CloudflarePurge(
            Fakes.Create<IHttpClientFactory>(),
            config,
            NullLogger<CloudflarePurge>.Instance
        );
        Publishing = new AssetPublishService(
            Db,
            Store,
            Jobs,
            new PublishTargetAccess(
                Db,
                Sealer,
                Connections,
                Purger,
                NullLogger<PublishTargetAccess>.Instance
            ),
            new PublishedPets(
                Db,
                Store,
                Fakes.Create<IGamedataVariableService>(),
                Fakes.Create<IPetBreedProvider>(),
                Pets,
                NullLogger<PublishedPets>.Instance
            ),
            new PublishedFurnitureIcons(
                Db,
                Store,
                new HabboGamedataClient(
                    Fakes.Create<IHttpClientFactory>(),
                    NullLogger<HabboGamedataClient>.Instance
                ),
                config,
                Options.Create(new GamedataConfig()),
                NullLogger<PublishedFurnitureIcons>.Instance
            ),
            new PublishedAddresses(
                Db,
                Fakes.Create<IGamedataVariableService>(),
                Fakes.Create<IAssetSyncService>(),
                config
            ),
            config,
            TimeProvider.System,
            NullLogger<AssetPublishService>.Instance
        );
    }

    /// <summary>A local stand-in for Cloudflare's API: what it was asked, and what it answers.</summary>
    public FakeCloudflare Cloudflare { get; } = new();

    public SqliteDb Db { get; } = new();

    /// <summary>
    /// The variable service and pet breed provider the publish tells of its pets and its picture
    /// addresses: a variable saved or set is kept in the database.
    /// </summary>
    public Fakes Fakes { get; } = new();

    /// <summary>The kinds a sync has taken all of Habbo's of; the others lack one.</summary>
    public HashSet<AssetBundleKind> Whole { get; } = [];

    /// <summary>What Habbo's hosts serve, by address; 404 for the rest.</summary>
    public ConcurrentDictionary<string, byte[]> Habbo { get; } = new();

    public AssetBundleStore Store { get; }

    /// <summary>The pet libraries' types, which a sync and an upload give them.</summary>
    public PetLibraries Pets { get; }

    public AssetPasswordSealer Sealer { get; }

    public PublishConnections Connections { get; }

    public CloudflarePurge Purger { get; }

    public AssetJobs Jobs { get; }

    public AssetPublishService Publishing { get; }

    public string TargetFolder => Path.Combine(_temp, "web");

    public string TargetFileOf(string name) =>
        Path.Combine(TargetFolder, "bundled", "furniture", $"{name}.nitro");

    /// <summary>Writes a bundle (a furniture's, unless said) to the store and saves its row, or replaces both.</summary>
    public async Task PutBundleAsync(
        string name,
        byte[] bundle,
        CancellationToken ct,
        string? revision = null,
        AssetBundleKind kind = AssetBundleKind.Furniture
    )
    {
        var hash = await Store.WriteAsync(kind, name, bundle, ct);

        await using var dbCtx = await Db.CreateDbContextAsync(ct);

        var row = await dbCtx.AssetBundles.SingleOrDefaultAsync(
            x => x.Kind == kind && x.Name == name,
            ct
        );

        if (row is null)
            dbCtx.AssetBundles.Add(
                row = new AssetBundleEntity
                {
                    Kind = kind,
                    Name = name,
                    Source = AssetBundleSource.Habbo,
                }
            );

        row.Hash = hash;
        row.Size = bundle.Length;
        row.Revision = revision ?? row.Revision;
        row.UpdatedAt = DateTime.UtcNow;

        await dbCtx.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Writes a pet bundle to the store and saves its row, as a sync keeps one of Habbo's (the
    /// places Habbo lists it at) and an upload one of the hotel's own (no place of Habbo's).
    /// </summary>
    public async Task PutPetAsync(
        string name,
        byte[] bundle,
        int[]? habboTypes,
        CancellationToken ct
    )
    {
        if (habboTypes is not null)
            await Pets.ListHabboAsync([.. habboTypes.Select(x => (x, name))], ct);

        var hash = await Store.WriteAsync(AssetBundleKind.Pet, name, bundle, ct);

        await using (var dbCtx = await Db.CreateDbContextAsync(ct))
        {
            dbCtx.AssetBundles.Add(
                new AssetBundleEntity
                {
                    Kind = AssetBundleKind.Pet,
                    Name = name,
                    Source = habboTypes is null
                        ? AssetBundleSource.Upload
                        : AssetBundleSource.Habbo,
                    Hash = hash,
                    Size = bundle.Length,
                    UpdatedAt = DateTime.UtcNow,
                }
            );

            await dbCtx.SaveChangesAsync(ct);
        }

        if (habboTypes is null)
            await Pets.KeepUploadAsync(name, ct);
    }

    /// <summary>
    /// Removes a bundle (a furniture's, unless said) from the store, its file and its row, as
    /// deleting it in the panel does.
    /// </summary>
    public async Task DropBundleAsync(
        string name,
        CancellationToken ct,
        AssetBundleKind kind = AssetBundleKind.Furniture
    )
    {
        Store.Delete(kind, name);

        await using var dbCtx = await Db.CreateDbContextAsync(ct);

        await dbCtx
            .AssetBundles.Where(x => x.Kind == kind && x.Name == name)
            .ExecuteDeleteAsync(ct);
    }

    public Task<AssetPublishTargetSnapshot> AddFolderTargetAsync(
        CancellationToken ct,
        string? folder = null
    ) =>
        Publishing.CreateTargetAsync(
            new PublishTargetEdit
            {
                Name = "Web root",
                Protocol = PublishProtocol.Folder,
                RemotePath = folder ?? TargetFolder,
            },
            ct
        );

    /// <summary>Publishes to the target and waits for the job to end.</summary>
    public async Task<AssetJobSnapshot> PublishAsync(
        int targetId,
        CancellationToken ct,
        bool dryRun = false,
        bool deleteRemoved = false
    )
    {
        var started = await Publishing.PublishAsync(targetId, dryRun, deleteRemoved, STAFF, ct);

        started.Should().NotBeNull();

        return await EndOfJobAsync(ct);
    }

    public async Task<AssetJobSnapshot> EndOfJobAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);

        limit.CancelAfter(TimeSpan.FromSeconds(30));

        while (Jobs.Running)
            await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);

        return Jobs.Current!;
    }

    /// <summary>The target as the panel's list of them has it.</summary>
    public async Task<AssetPublishTargetSnapshot> TargetAsync(int targetId, CancellationToken ct) =>
        (await Publishing.ListTargetsAsync(ct)).Single(x => x.Id == targetId);

    public async Task<Dictionary<string, string>> RecordedAsync(int targetId, CancellationToken ct)
    {
        await using var dbCtx = await Db.CreateDbContextAsync(ct);

        return await dbCtx
            .AssetPublishedFiles.Where(x => x.TargetEntityId == targetId)
            .ToDictionaryAsync(x => x.Path, x => x.Hash, ct);
    }

    public void Dispose()
    {
        Db.Dispose();

        try
        {
            Directory.Delete(_temp, recursive: true);
        }
        catch (IOException)
        {
            // A file still held open by the OS for a moment; the temp folder is the OS's to clear.
        }
    }

    /// <summary>
    /// Cloudflare's purge endpoint as a test sees it: each request's address, token and files, and
    /// an answer of <see cref="Status"/> with <see cref="Error"/> (none: success).
    /// </summary>
    internal sealed class FakeCloudflare : HttpMessageHandler
    {
        public ConcurrentQueue<(
            string Url,
            string? Authorization,
            string[] Files
        )> Requests { get; } = new();

        public System.Net.HttpStatusCode Status { get; set; } = System.Net.HttpStatusCode.OK;

        public string? Error { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            using var body = System.Text.Json.JsonDocument.Parse(
                await request.Content!.ReadAsStringAsync(cancellationToken)
            );

            Requests.Enqueue(
                (
                    request.RequestUri!.ToString(),
                    request.Headers.Authorization?.ToString(),
                    [
                        .. body
                            .RootElement.GetProperty("files")
                            .EnumerateArray()
                            .Select(x => x.GetString()!),
                    ]
                )
            );

            var answer = Error is null
                ? """{"success":true,"errors":[],"messages":[],"result":{"id":"zone"}}"""
                : $$"""{"success":false,"errors":[{"code":10000,"message":"{{Error}}"}],"messages":[],"result":null}""";

            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class HabboHost(ConcurrentDictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                files.TryGetValue(request.RequestUri!.ToString(), out var data)
                    ? new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                    {
                        Content = new ByteArrayContent(data),
                    }
                    : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            );
    }

    internal sealed class TestEnvironment(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Turbo.Tests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
