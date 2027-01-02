using System.Collections.Immutable;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Packs.Configuration;
using Turbo.Packs.Installing;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Packs.Enums;
using Turbo.Primitives.Players;
using Turbo.Tests.Assets;
using Xunit;

namespace Turbo.Tests.Support;

/// <summary>
/// A hotel's content packs as they are (<see cref="IPacks"/>): the real installer, ledger and
/// store, over the sections a test gives, its database and a packs folder of its own. Packs are
/// installed from zips, as staff upload them.
/// </summary>
internal sealed class PackHarness : IDisposable
{
    /// <summary>The key of the pack a test installs unless it names another.</summary>
    public const string KEY = "pack";

    public static readonly PlayerId STAFF = new(7);

    private readonly ServiceProvider _host;

    /// <param name="sections">Registers the sections: one that stands on this harness is made when it is first asked for.</param>
    public PackHarness(
        IDbContextFactory<TurboDbContext> db,
        Action<IServiceCollection> sections,
        long maxUploadBytes = 1024 * 1024
    )
    {
        var config = Options.Create(
            new PackConfig { Directory = Folder, MaxUploadBytes = maxUploadBytes }
        );
        var services = new ServiceCollection();

        sections(services);
        _host = services.BuildServiceProvider();

        var ledger = new PackLedger(db, TimeProvider.System);
        var store = new PackStore(
            config,
            new AssetPublishHotel.TestEnvironment(Folder),
            NullLogger<PackStore>.Instance
        );

        Installer = new PackInstaller(_host, ledger, store, NullLogger<PackInstaller>.Instance);
        Packs = new PackService(Installer, ledger, store, config, NullLogger<PackService>.Instance);
    }

    public PackHarness(IDbContextFactory<TurboDbContext> db, params IContentSection[] sections)
        : this(db, services =>
        {
            foreach (var section in sections)
                services.AddSingleton(section);
        }) { }

    /// <summary>The folder the packs' files are kept in.</summary>
    public string Folder { get; } =
        Path.Combine(Path.GetTempPath(), "turbo-packs-" + Guid.NewGuid().ToString("N"));

    public PackInstaller Installer { get; }

    public IPacks Packs { get; }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _host.Dispose();

        if (Directory.Exists(Folder))
            Directory.Delete(Folder, recursive: true);
    }

    /// <summary>A pack as staff upload it: a zip of its <c>pack.json</c> and its files, each by its path in the pack.</summary>
    public static byte[] Zip(
        string key,
        string version,
        params (string Name, string Content)[] files
    ) => Zip(key, version, [.. files.Select(x => (x.Name, Encoding.UTF8.GetBytes(x.Content)))]);

    /// <inheritdoc cref="Zip(string, string, ValueTuple{string, string}[])"/>
    public static byte[] Zip(
        string key,
        string version,
        params (string Name, byte[] Data)[] files
    ) =>
        ZipOf([
            (
                PackManifest.FILE,
                JsonSerializer.SerializeToUtf8Bytes(
                    new
                    {
                        key,
                        name = key,
                        version,
                        author = "Staff",
                    }
                )
            ),
            .. files,
        ]);

    /// <summary>A zip of exactly these files.</summary>
    public static byte[] ZipOf(params (string Name, byte[] Data)[] files)
    {
        using var memory = new MemoryStream();

        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, data) in files)
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(data);
            }

        return memory.ToArray();
    }

    /// <summary>The options of an install where staff chose the pack's value (true) or the hotel's (false) of these items.</summary>
    public static PackInstallOptions Choose(
        string section,
        params (string Key, bool TakePack)[] choices
    ) => Choose([.. choices.Select(x => (section, x.Key, x.TakePack))]);

    /// <inheritdoc cref="Choose(string, ValueTuple{string, bool}[])"/>
    public static PackInstallOptions Choose(
        params (string Section, string Key, bool TakePack)[] choices
    ) =>
        new(STAFF)
        {
            Choices = choices
                .GroupBy(x => x.Section)
                .ToImmutableDictionary(
                    x => x.Key,
                    x => x.ToImmutableDictionary(item => item.Key, item => item.TakePack)
                ),
        };

    /// <summary>Staff install an uploaded pack; fails the test when it is refused.</summary>
    public async Task<PackResult> InstallAsync(byte[] package, PackInstallOptions? options = null)
    {
        using var stream = new MemoryStream(package);

        return Done(
            await Packs.InstallAsync(
                stream,
                _ => null,
                options ?? new PackInstallOptions(STAFF),
                Ct
            )
        );
    }

    /// <summary>What installing the uploaded pack would do.</summary>
    public async Task<PackResult> PlanAsync(byte[] package, PackInstallOptions? options = null)
    {
        using var stream = new MemoryStream(package);

        return Done(
            await Packs.PlanAsync(stream, _ => null, options ?? new PackInstallOptions(STAFF), Ct)
        );
    }

    /// <summary>Staff install a pack the hotel has again, from the files the server keeps.</summary>
    public async Task<PackResult> InstallAgainAsync(
        PackInstallOptions? options = null,
        string key = KEY
    ) =>
        Done(
            await Packs.InstallAsync(key, _ => null, options ?? new PackInstallOptions(STAFF), Ct)
        );

    /// <summary>What installing a pack the hotel has again would do.</summary>
    public async Task<PackResult> PlanAgainAsync(
        PackInstallOptions? options = null,
        string key = KEY
    ) => Done(await Packs.PlanAsync(key, _ => null, options ?? new PackInstallOptions(STAFF), Ct));

    /// <summary>The files of a new pack of these rows and what they use, as another hotel's install takes them.</summary>
    public async Task<IReadOnlyDictionary<string, byte[]>> ExportAsync(
        params ContentSelection[] selections
    ) => await Installer.ExportAsync(await Installer.DraftAsync([.. selections], Ct), Ct);

    /// <summary>
    /// What a new pack of one row holds: each row's section and key, in install order, and what the
    /// pack only names.
    /// </summary>
    public async Task<(string[] Rows, string[] Named)> DraftAsync(string section, string key)
    {
        var draft = await Packs.DraftAsync([new ContentSelection(section, [key])], Ct);

        return (
            [
                .. draft.Sections.SelectMany(x =>
                    x.Rows.Select(row => $"{x.Section.Name} {row.Row.Key}")
                ),
            ],
            [.. draft.Named]
        );
    }

    /// <summary>The keys of the hotel's rows of a section, as staff who make a pack are given them.</summary>
    public async Task<string[]?> KeysAsync(string section) =>
        (await Packs.PackableRowsAsync(section, Ct)) is { } rows
            ? [.. rows.Select(x => x.Key)]
            : null;

    /// <summary>What the hotel holds of a pack, each item of its one section under what it last became.</summary>
    public async Task<(string Key, PackOutcome Outcome)[]> LedgerAsync(string key = KEY) =>
        Outcomes((await Packs.FindAsync(key, Ct))!.Value.Ledger);

    /// <summary>What became of each item of the report's one section.</summary>
    public static (string Key, PackOutcome Outcome)[] Outcomes(PackResult result) =>
        Outcomes(result.Report!);

    /// <inheritdoc cref="Outcomes(PackResult)"/>
    public static (string Key, PackOutcome Outcome)[] Outcomes(PackReport report) =>
        [.. report.Sections.Single().Items.Select(x => (x.Key, x.Outcome))];

    private static PackResult Done(PackResult? result)
    {
        result.Should().NotBeNull("the hotel has the pack");
        result.Ok.Should().BeTrue(result.Message);

        return result;
    }
}
