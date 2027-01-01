using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using Turbo.Database.Entities.ClientReleases;

namespace Turbo.Gamedata.ClientReleases;

/// <summary>
/// A release's zip: what the client's build left in <c>dist</c>. Opening it checks everything a
/// publish relies on, so a build that can't be published is refused as it is packed, with an
/// <see cref="ArgumentException"/> that says why. The live one may still be a zip staff uploaded
/// before the hotel built its own, which can have the build in a folder.
/// </summary>
internal sealed class ClientBuildArchive : IDisposable
{
    public const string RECORD_FILE = "client.json";

    public const string PAGE_FILE = "index.html";

    private const int MAX_FILES = 5000;
    private const long MAX_BYTES = 1024L * 1024 * 1024;

    // A build's leftovers, which no page loads.
    private const string BUILD_INFO = ".tsbuildinfo";

    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _files;

    private ClientBuildArchive(
        ZipArchive zip,
        Dictionary<string, ZipArchiveEntry> files,
        ClientBuildRecord record
    )
    {
        _zip = zip;
        _files = files;
        Record = record;
    }

    public ClientBuildRecord Record { get; }

    /// <summary>The files to publish, by their paths under the site's root.</summary>
    public IReadOnlyCollection<string> Paths => _files.Keys;

    public static ClientBuildArchive Open(string path)
    {
        ZipArchive zip;

        try
        {
            zip = ZipFile.OpenRead(path);
        }
        catch (InvalidDataException ex)
        {
            throw new ArgumentException("That is not a zip file.", ex);
        }

        var opened = false;

        try
        {
            var archive = Read(zip);
            opened = true;

            return archive;
        }
        catch (InvalidDataException ex)
        {
            throw new ArgumentException($"The zip can't be read: {ex.Message}", ex);
        }
        finally
        {
            if (!opened)
                zip.Dispose();
        }
    }

    public byte[] Read(string path) => Read(_files[path]);

    public void Dispose() => _zip.Dispose();

    private static ClientBuildArchive Read(ZipArchive zip)
    {
        // Windows' older zip tools write their own separator.
        var entries = zip
            .Entries.Select(x => (Path: x.FullName.Replace('\\', '/'), Entry: x))
            .Where(x => !x.Path.EndsWith('/'))
            .ToList();

        if (entries.Count > MAX_FILES || entries.Sum(x => x.Entry.Length) > MAX_BYTES)
            throw new ArgumentException("That is too much for a client.");

        var root = RootOf(entries.Select(x => x.Path));
        var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);

        foreach (var (full, entry) in entries)
        {
            if (!full.StartsWith(root, StringComparison.Ordinal))
                continue;

            var path = full[root.Length..];

            if (!IsPath(path))
                throw new ArgumentException($"\"{path}\" can't be a file of a client.");

            if (
                !path.EndsWith(BUILD_INFO, StringComparison.OrdinalIgnoreCase)
                && !files.TryAdd(path, entry)
            )
                throw new ArgumentException($"The zip has {path} twice.");
        }

        var record = RecordOf(files);

        files.Remove(RECORD_FILE);

        if (!files.TryGetValue(PAGE_FILE, out var page))
            throw new ArgumentException($"The build has no {PAGE_FILE}.");

        if (
            !files.ContainsKey(record.Hotel!)
            || Count(Encoding.UTF8.GetString(Read(page)), record.Hotel!) != 1
        )
            throw new ArgumentException(
                $"Its {PAGE_FILE} doesn't load {record.Hotel} once, so the hotel's packet ids can't be put in."
            );

        return new ClientBuildArchive(zip, files, record);
    }

    /// <summary>The folder the build is in within the zip, ending in a slash; empty for its root.</summary>
    private static string RootOf(IEnumerable<string> paths) =>
        paths
            .Where(x => x == RECORD_FILE || x.EndsWith($"/{RECORD_FILE}", StringComparison.Ordinal))
            .OrderBy(x => x.Length)
            .Select(x => x[..^RECORD_FILE.Length])
            .FirstOrDefault()
        ?? throw new ArgumentException(
            $"The build has no {RECORD_FILE}. This version of the client doesn't write one yet: build a newer one."
        );

    private static ClientBuildRecord RecordOf(Dictionary<string, ZipArchiveEntry> files)
    {
        ClientBuildRecord? record;

        try
        {
            record = JsonSerializer.Deserialize<ClientBuildRecord>(
                Read(files[RECORD_FILE]),
                JsonSerializerOptions.Web
            );
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"Its {RECORD_FILE} can't be read: {ex.Message}", ex);
        }

        if (record is { Format: > ClientBuildRecord.FORMAT })
            throw new ArgumentException(
                "That client is for a newer server. Update the server first."
            );

        if (
            record
            is not {
                Format: ClientBuildRecord.FORMAT,
                Build.Length: > 0 and <= ClientReleaseEntity.BUILD_MAX_LENGTH,
                Hotel.Length: > 0,
                Incoming.Count: > 0,
                Outgoing.Count: > 0
            }
        )
            throw new ArgumentException($"Its {RECORD_FILE} is not one a client's build writes.");

        return record;
    }

    /// <summary>Whether it is a path under the site's root and nothing else, on any target.</summary>
    private static bool IsPath(string path) =>
        path.Length is > 0 and <= ClientPublishedFileEntity.PATH_MAX_LENGTH
        && path.Split('/').All(x => x.Length > 0 && x != "." && x != "..")
        && !path.Any(x => char.IsControl(x) || x is ':' or '*' or '?' or '"' or '<' or '>' or '|');

    private static int Count(string text, string part) =>
        (text.Length - text.Replace(part, "", StringComparison.Ordinal).Length) / part.Length;

    private static byte[] Read(ZipArchiveEntry entry)
    {
        var content = new byte[entry.Length];

        using var stream = entry.Open();
        stream.ReadExactly(content);

        return content;
    }
}
