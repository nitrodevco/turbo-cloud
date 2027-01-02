using System;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Turbo.Primitives.Packs;

/// <summary>
/// The hotel's content packs (<c>docs/packs.md</c>): a zip of a <c>pack.json</c> and a
/// <c>content/</c> folder, installed into the hotel's own tables when staff say so and never by
/// itself. Installing one the hotel has again, or a newer version of it, brings what the hotel
/// has up to it. There is no going back to an earlier version and no uninstall: what a pack gave
/// is the hotel's, and staff change or delete it where they do any other row.
/// </summary>
public interface IPacks
{
    /// <summary>The largest pack the server takes, packed and unpacked, in bytes.</summary>
    public long MaxUploadBytes { get; }

    /// <summary>The kinds of content this server installs, in install order.</summary>
    public ImmutableArray<ContentSectionInfo> Sections { get; }

    /// <summary>The keys of the hotel's rows of one section; null when the server has no such section.</summary>
    public Task<ImmutableArray<string>?> KeysAsync(string section, CancellationToken ct);

    /// <summary>The packs the hotel has, by name.</summary>
    public Task<ImmutableArray<InstalledPack>> ListAsync(CancellationToken ct);

    /// <summary>
    /// One pack with what the hotel holds of it, each item under what it last became; null when
    /// the hotel has no pack of that key.
    /// </summary>
    public Task<(InstalledPack Pack, PackReport Ledger)?> FindAsync(
        string key,
        CancellationToken ct
    );

    /// <summary>
    /// What <see cref="InstallAsync(Stream, Func{PackContents, string?}, PackInstallOptions, CancellationToken)"/>
    /// would do with the package, item by item, with nothing kept or written.
    /// </summary>
    public Task<PackResult> PlanAsync(
        Stream package,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    );

    /// <summary>
    /// Installs the pack in the zip <paramref name="package"/>, over the version the hotel has of
    /// it. Its files are kept in place of that version's, for the items that wait.
    /// <paramref name="refuse"/> says why the caller may not install what it holds, or null.
    /// </summary>
    public Task<PackResult> InstallAsync(
        Stream package,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    );

    /// <summary>
    /// The plan of installing a pack again from the files the server kept of it; null when the
    /// hotel has no pack of that key.
    /// </summary>
    public Task<PackResult?> PlanAsync(
        string key,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    );

    /// <summary>
    /// Installs a pack again from the files the server kept of it: what was refused, or waits for
    /// something nothing announces, gets another go. Null when the hotel has no pack of that key.
    /// </summary>
    public Task<PackResult?> InstallAsync(
        string key,
        Func<PackContents, string?> refuse,
        PackInstallOptions options,
        CancellationToken ct
    );

    /// <summary>
    /// A new pack of the hotel's own rows, as the zip another hotel installs. Throws
    /// <see cref="ArgumentException"/> for nothing chosen, or a row the hotel has not.
    /// </summary>
    public Task<byte[]> MakeAsync(
        PackManifest manifest,
        ImmutableArray<ContentSelection> selections,
        CancellationToken ct
    );
}
