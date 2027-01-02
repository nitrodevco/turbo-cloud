using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Turbo.Database.Entities.Furniture;
using Turbo.Gamedata;
using Turbo.Gamedata.Furniture;
using Turbo.Gamedata.Furniture.Behaviours;
using Turbo.Primitives.Furniture.Enums;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players;
using Turbo.Primitives.Rooms.Enums;

namespace Turbo.Tests.Support;

/// <summary>
/// A hotel whose furni library and packs are the real ones, over one database: a pack's furniture
/// behaviours go through the section into the definitions, the library reads the installed packs
/// from the files the server keeps of them, and a furniture write tells the packs what it made.
/// </summary>
internal sealed class FurnitureBehaviourHotel : IDisposable
{
    public static readonly PlayerId STAFF = PackHarness.STAFF;

    private readonly SqliteDb _db = new();
    private readonly Fakes _fakes = new();
    private readonly PackHarness _packs;

    public FurnitureBehaviourHotel()
    {
        _fakes.RegisterLogics(
            floor: ["default_floor", "crackable", "vending_machine", "crafting", "gate"],
            wall: ["default_wall"]
        );

        var numbers = new ContentNumberReader(_db);

        // The section writes through the furni library, which reads the packs the section is part
        // of: the section is made when it is first asked for, the library by then.
        _packs = new PackHarness(_db, services =>
            services.AddSingleton<IContentSection>(_ => new FurnitureBehaviourContentSection(
                Furniture!,
                numbers
            ))
        );
        Furniture = TestFurniLibrary.Create(
            _db,
            _fakes,
            behaviours: new FurnitureBehaviourLibrary(_packs.Installer, numbers),
            retry: _packs.Installer
        );
    }

    public GamedataFurnitureService Furniture { get; }

    public void Dispose()
    {
        _packs.Dispose();
        _db.Dispose();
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

    /// <summary>
    /// Staff install a pack of one file of furniture behaviours; <paramref name="take"/> names a
    /// furni whose behaviour is the hotel's own that they let the pack replace.
    /// </summary>
    public async Task<PackReport> InstallAsync(
        string key,
        string behaviours,
        string version = "1.0.0",
        string? take = null
    ) =>
        (
            await _packs.InstallAsync(
                PackHarness.Zip(
                    key,
                    version,
                    ($"content/{FurnitureBehaviourContentSection.NAME}.json", behaviours)
                ),
                take is null
                    ? null
                    : PackHarness.Choose(FurnitureBehaviourContentSection.NAME, (take, true))
            )
        ).Report!;

    /// <summary>What the ledger holds of a pack's behaviours: each item's key under what it last became.</summary>
    public async Task<(string Key, PackOutcome Outcome, string Missing)[]> LedgerAsync(
        string key,
        CancellationToken ct
    ) =>
        [
            .. (await _packs.Packs.FindAsync(key, ct))!
                .Value.Ledger.Sections.SelectMany(x => x.Items)
                .Select(x => (x.Key, x.Outcome, string.Join(", ", x.Missing))),
        ];

    /// <summary>The content file of a pack made of the hotel's own behaviours.</summary>
    public async Task<string> ExportAsync(CancellationToken ct)
    {
        var files = await _packs.Installer.ExportAsync(
            [new ContentSelection(FurnitureBehaviourContentSection.NAME, null)],
            ct
        );

        return Encoding.UTF8.GetString(files.Values.Single());
    }
}
