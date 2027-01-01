using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Entities.Furniture;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Plugins;
using Turbo.Plugins.Configuration;
using Turbo.Plugins.Content;
using Turbo.Plugins.Data;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;
using Turbo.Primitives.Rooms.Enums;
using Turbo.Runtime.AssemblyProcessing;

namespace Turbo.Tests.Support;

/// <summary>
/// A hotel whose furni library and plugin system are the real ones, over one database: plugins
/// are installed from packages into a folder of its own, their furniture behaviours go through
/// the section into the definitions, the library reads the installed packs from their folders,
/// and a furniture write tells the content what it made.
/// </summary>
internal sealed class FurnitureBehaviourHotel : IDisposable
{
    public static readonly PlayerId STAFF = new(7);

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "turbo-furniture-behaviours-" + Guid.NewGuid().ToString("N")
    );
    private readonly PluginAdministration _plugins;
    private readonly PluginContent _content;

    public FurnitureBehaviourHotel()
    {
        Directory.CreateDirectory(_folder);
        _fakes.RegisterLogics(
            floor: ["default_floor", "crackable", "vending_machine", "crafting", "gate"],
            wall: ["default_wall"]
        );

        var ledger = new PluginContentLedger(_db);
        // The section writes through the furni library, which reads the content the section is
        // part of: the section is made when the content is first asked for, the library by then.
        var host = new ServiceCollection()
            .AddSingleton<IContentSection>(_ => new FurnitureBehaviourContentSection(Furniture!))
            .AddSingleton(sp => new PluginContent(sp, ledger, NullLogger<PluginContent>.Instance))
            .AddSingleton(sp => new PluginManager(
                sp,
                new AssemblyProcessor([]),
                Options.Create(
                    new PluginConfig { PluginFolderPath = _folder, UploadEnabled = true }
                ),
                NullLogger<PluginManager>.Instance
            ))
            .BuildServiceProvider();
        var tables = new PluginTables(
            _db,
            TestDatabaseDump.Create(),
            NullLogger<PluginTables>.Instance
        );

        _content = host.GetRequiredService<PluginContent>();
        Furniture = TestFurniLibrary.Create(
            _db,
            _fakes,
            behaviours: new FurnitureBehaviourLibrary(_content),
            retry: _content
        );
        _plugins = new PluginAdministration(
            host.GetRequiredService<PluginManager>(),
            tables,
            [
                tables,
                new PluginContentData(_content, ledger, NullLogger<PluginContentData>.Instance),
            ],
            NullLogger<PluginAdministration>.Instance,
            _content
        );
    }

    public GamedataFurnitureService Furniture { get; }

    public void Dispose()
    {
        _db.Dispose();

        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    /// <summary>A floor definition the hotel has, on the logic and with the extra data and usage given.</summary>
    public void Add(
        int id,
        string className,
        string logic = "default_floor",
        string? extraData = null,
        FurnitureUsageType usage = FurnitureUsageType.Controller
    )
    {
        var definition = FurnitureRecords.Blank(ProductType.Floor, id, className, logic);

        definition.Id = id;
        definition.ExtraData = extraData;
        definition.UsagePolicy = usage;
        _db.Insert(definition);
    }

    /// <summary>The hotel's definitions as they are now, by classname.</summary>
    public async Task<Dictionary<string, FurnitureDefinitionEntity>> DefinitionsAsync(
        CancellationToken ct
    )
    {
        await using var db = await _db.CreateDbContextAsync(ct);

        return await db.FurnitureDefinitions.AsNoTracking().ToDictionaryAsync(x => x.Name, ct);
    }

    /// <summary>The summary of each set of changes in the furniture's history, oldest first.</summary>
    public async Task<List<string>> HistoryAsync(CancellationToken ct)
    {
        await using var db = await _db.CreateDbContextAsync(ct);

        return await db
            .GamedataChangeSets.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => x.Summary)
            .ToListAsync(ct);
    }

    /// <summary>Staff install a plugin whose content is one file of furniture behaviours.</summary>
    public async Task<PluginContentReport> InstallAsync(
        string key,
        string behaviours,
        CancellationToken ct,
        string version = "1.0.0",
        bool overwrite = false
    )
    {
        await using var package = new MemoryStream(
            PluginPackages.Zip(
                key,
                version,
                ($"content/{FurnitureBehaviourContentSection.NAME}.json", behaviours)
            )
        );
        var result = await _plugins.InstallAsync(
            package,
            _ => null,
            new PluginContentOptions(STAFF, overwrite),
            ct
        );

        if (!result.Ok || result.Content is null)
            throw new InvalidOperationException(result.Message);

        return result.Content;
    }

    /// <summary>What the ledger holds of a plugin's behaviours: each item's key under what it last became.</summary>
    public async Task<(string Key, PluginContentOutcome Outcome, string Missing)[]> LedgerAsync(
        string key,
        CancellationToken ct
    ) =>
        [
            .. (await _content.LedgerAsync(key, ct))
                .Sections.SelectMany(x => x.Items)
                .Select(x => (x.Key, x.Outcome, string.Join(", ", x.Missing))),
        ];

    /// <summary>Staff uninstall a plugin and delete its data.</summary>
    public async Task UninstallAsync(string key, CancellationToken ct)
    {
        var result = await _plugins.UninstallAsync(key, PluginUninstallMode.DeleteData, STAFF, ct);

        if (result is not { Ok: true })
            throw new InvalidOperationException(result?.Message ?? $"No plugin {key}.");
    }

    /// <summary>The plugin made from the hotel's own behaviours: its content file, as Make a plugin writes it.</summary>
    public async Task<string> ExportAsync(CancellationToken ct)
    {
        var section = _content.Find(FurnitureBehaviourContentSection.NAME)!;
        var files = await section.WritePackAsync(await section.ReadAsync(null, ct), ct);

        return Encoding.UTF8.GetString(files.Values.Single());
    }
}
