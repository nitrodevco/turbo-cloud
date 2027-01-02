using System;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Packs.Configuration;
using Turbo.Primitives.Packs;
using Turbo.Runtime.Packages;

namespace Turbo.Packs.Installing;

/// <summary>
/// <see cref="IPacks"/>: reads a package staff upload, or the files the server keeps of a pack,
/// and has <see cref="PackInstaller"/> plan or install it; and writes the hotel's own rows out as
/// a new pack.
/// </summary>
internal sealed class PackService(
    PackInstaller installer,
    PackLedger ledger,
    PackStore store,
    IOptions<PackConfig> config,
    ILogger<PackService> logger
) : IPacks
{
    /// <summary>The file that makes a zip a plugin, and what staff who upload one as a pack are told.</summary>
    private const string PLUGIN = "manifest.json";
    private const string IS_A_PLUGIN =
        "This is a plugin, not a content pack: install it on the Plugins page.";

    public long MaxUploadBytes => config.Value.MaxUploadBytes;

    public ImmutableArray<ContentSectionInfo> Sections => installer.Sections;

    public async Task<ImmutableArray<PackableRow>?> PackableRowsAsync(
        string section,
        CancellationToken ct
    ) =>
        installer.Find(section) is { } found
            ?
            [
                .. (await found.ReadAsync(null, ct).ConfigureAwait(false)).Select(
                    x => new PackableRow(x.Key, found.LabelOf(x))
                ),
            ]
            : null;

    public async Task<ImmutableArray<InstalledPack>> ListAsync(CancellationToken ct) =>
        [
            .. (await ledger.PacksAsync(null, ct).ConfigureAwait(false)).Select(
                x => new InstalledPack(
                    x.Manifest,
                    x.InstalledVersion,
                    store.FolderOf(x.Manifest.Key) is not null,
                    x.Counts,
                    x.InstalledAt
                )
            ),
        ];

    public async Task<(InstalledPack Pack, PackReport Ledger)?> FindAsync(
        string key,
        CancellationToken ct
    )
    {
        var packs = await ledger.PacksAsync(key, ct).ConfigureAwait(false);

        if (packs.Count == 0)
            return null;

        var pack = packs[0];

        return (
            new InstalledPack(
                pack.Manifest,
                pack.InstalledVersion,
                store.FolderOf(pack.Manifest.Key) is not null,
                pack.Counts,
                pack.InstalledAt
            ),
            new PackReport(
                pack.Manifest.Key,
                pack.InstalledVersion,
                await installer.LedgerAsync(pack.Manifest.Key, ct).ConfigureAwait(false)
            )
            {
                RoomOwner = pack.RoomOwner,
            }
        );
    }

    public Task<PackResult> PlanAsync(
        Stream package,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    ) => UnpackedAsync(package, refuse, options, dryRun: true, ct);

    public Task<PackResult> InstallAsync(
        Stream package,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    ) => UnpackedAsync(package, refuse, options, dryRun: false, ct);

    public Task<PackResult?> PlanAsync(
        string key,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    ) => KeptAsync(key, refuse, options, dryRun: true, ct);

    public Task<PackResult?> InstallAsync(
        string key,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    ) => KeptAsync(key, refuse, options, dryRun: false, ct);

    public Task<PackDraft> DraftAsync(
        ImmutableArray<ContentSelection> selections,
        CancellationToken ct
    ) => installer.DraftAsync(selections, ct);

    public async Task<byte[]> MakeAsync(
        PackManifest manifest,
        PackDraft draft,
        CancellationToken ct
    )
    {
        var files = await installer.ExportAsync(draft, ct).ConfigureAwait(false);

        if (files.Count == 0)
            throw new ArgumentException("Choose what of the hotel the pack holds.");

        using var package = new MemoryStream();

        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            await WriteAsync(zip, PackManifest.FILE, PackStore.WriteManifest(manifest), ct)
                .ConfigureAwait(false);

            foreach (var (path, bytes) in files)
                await WriteAsync(zip, path, bytes, ct).ConfigureAwait(false);
        }

        return package.ToArray();
    }

    private static async Task WriteAsync(
        ZipArchive zip,
        string path,
        byte[] bytes,
        CancellationToken ct
    )
    {
        var stream = await zip.CreateEntry(path).OpenAsync(ct).ConfigureAwait(false);
        await using var scope = stream.ConfigureAwait(false);

        await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    /// <summary>Plans or installs the pack in an uploaded zip, unpacked into a folder of its own that goes afterwards.</summary>
    private async Task<PackResult> UnpackedAsync(
        Stream package,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        bool dryRun,
        CancellationToken ct
    )
    {
        var staging = Path.Combine(
            Path.GetTempPath(),
            "turbo-pack-" + Guid.NewGuid().ToString("N")
        );

        try
        {
            if (
                await new PackageArchive(PackManifest.FILE, MaxUploadBytes, (PLUGIN, IS_A_PLUGIN))
                    .UnpackAsync(package, staging, ct)
                    .ConfigureAwait(false) is
                { } refusal
            )
                return new PackResult(false, refusal);

            return await RunAsync(staging, arriving: true, refuse, options, dryRun, ct)
                .ConfigureAwait(false);
        }
        finally
        {
            try
            {
                if (Directory.Exists(staging))
                    Directory.Delete(staging, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Could not remove the staging folder {Folder}", staging);
            }
        }
    }

    /// <summary>Plans or installs a pack from the files the server keeps of it; null for no such pack.</summary>
    private async Task<PackResult?> KeptAsync(
        string key,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        bool dryRun,
        CancellationToken ct
    )
    {
        var packs = await ledger.PacksAsync(key, ct).ConfigureAwait(false);

        if (packs.Count == 0)
            return null;

        var manifest = packs[0].Manifest;

        return store.FolderOf(manifest.Key) is { } folder
            ? await RunAsync(folder, arriving: false, refuse, options, dryRun, ct)
                .ConfigureAwait(false)
            : new PackResult(
                false,
                $"The server has no files of {manifest.Name} any more: upload it again.",
                manifest
            );
    }

    private async Task<PackResult> RunAsync(
        string folder,
        bool arriving,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        bool dryRun,
        CancellationToken ct
    )
    {
        PackManifest manifest;

        try
        {
            manifest = PackStore.ReadManifest(folder);
        }
        catch (ArgumentException ex)
        {
            return new PackResult(false, ex.Message);
        }

        var contents = new PackContents(
            manifest,
            PackInstaller.SectionsIn(folder),
            installer.NeedsOf(folder)
        );

        if (refuse(contents) is { } refused)
            return new PackResult(false, refused, manifest);

        if (contents.Sections.IsEmpty)
            return new PackResult(
                false,
                $"{manifest.Name} has nothing in its {PackStore.CONTENT} folder.",
                manifest
            );

        var had = (await ledger.PacksAsync(manifest.Key, ct).ConfigureAwait(false))
            .Select(x => x.Manifest.Version)
            .FirstOrDefault();

        if (dryRun)
        {
            var plan = await installer
                .PlanAsync(manifest, folder, options, ct)
                .ConfigureAwait(false);

            return new PackResult(
                true,
                $"{manifest.Name} {manifest.Version} can be installed{(had is null ? "" : $" over {had}")}.{Note(plan)}",
                manifest,
                had,
                plan
            );
        }

        var report = await installer
            .InstallAsync(manifest, arriving ? folder : null, options, ct)
            .ConfigureAwait(false);

        logger.LogInformation(
            "Pack {Name} {Version} ({Key}) installed by player {PlayerId}: {Summary}",
            manifest.Name,
            manifest.Version,
            manifest.Key,
            options.Actor.Value,
            report.Summary()
        );

        return new PackResult(
            true,
            $"Installed {manifest.Name} {manifest.Version}.{Note(report)}",
            manifest,
            had,
            report
        );
    }

    /// <summary>" 3 added, 1 updated." for a report that says anything.</summary>
    private static string Note(PackReport report) =>
        report.Summary() is { Length: > 0 } summary
            ? $" {char.ToUpperInvariant(summary[0])}{summary[1..]}."
            : " The hotel has it as it is.";
}
