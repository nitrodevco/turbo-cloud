using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Assets;
using Turbo.Assets.Asar;

namespace Turbo.Habbo.Client;

/// <summary>
/// Habbo's HTML client as its hosts serve it. Each environment's
/// <c>https://&lt;host&gt;/gamedata/clienturls</c> gives <c>html-windows-version</c> (the release) and
/// <c>html-windows</c> - a <c>native-release.json</c> listing naming the <c>app.asar</c> beside it
/// with its size and SHA-256, or (older releases) a <c>.zip</c> holding <c>resources/app.asar</c>. A
/// release is checked against its listing and against every file its own
/// <c>release-manifest.json</c> lists. Where releases are kept, and which, is the caller's
/// (<see cref="HabboClientService"/>).
/// </summary>
public sealed partial class HabboClientSource(IHttpClientFactory httpClients)
{
    /// <summary>The HTTP client a release's archive is downloaded with: it is large, so it takes a long timeout.</summary>
    public const string HTTP_CLIENT = "habbo-client";

    /// <summary>The release's archive, as <see cref="DownloadAsync"/> names it.</summary>
    public const string ASAR_FILE = "app.asar";

    public const string MANIFEST = "release-manifest.json";

    private const string BUILD_INFO = "habbo-air/launcher-build-info.json";
    private const string ZIP_ASAR = "resources/app.asar";
    private const long MAX_ASAR = 512L * 1024 * 1024;

    /// <summary>Habbo's environments, in the order they are asked and followed.</summary>
    public static readonly ImmutableArray<(string Name, string Host)> ENVIRONMENTS =
    [
        ("production", "www.habbo.com"),
        ("sandbox", "sandbox.habbo.com"),
    ];

    /// <summary>Asks a host which release it serves. A failure is answered, not thrown.</summary>
    public async Task<HabboClientOffer> AskAsync(string host, CancellationToken ct)
    {
        var url = $"https://{host}/gamedata/clienturls";

        try
        {
            var http = httpClients.CreateClient(HabboGamedataClient.HTTP_CLIENT);
            using var response = await http.GetAsync(url, ct).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                return new(null, null, $"{(int)response.StatusCode}: {url}");

            var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            if (JsonNode.Parse(text) is not JsonObject urls)
                return new(null, null, "clienturls is not an object.");

            string? Read(string key) =>
                urls[key] is JsonValue value && value.TryGetValue<string>(out var s) && s.Length > 0
                    ? s
                    : null;

            var version = Read("html-windows-version");
            var address = Read("html-windows");

            // A version and no address is no client (production's "0").
            if (version is null || address is null)
                return new(null, null, null);

            return IsVersion(version)
                ? new(version, address, null)
                : new(null, null, $"clienturls names a release this server won't keep: {version}");
        }
        catch (Exception ex)
            when (ex is HttpRequestException or JsonException or TaskCanceledException
                && !ct.IsCancellationRequested
            )
        {
            return new(null, null, ex.Message);
        }
    }

    /// <summary>
    /// Downloads the release at an address into a folder, as its <see cref="ASAR_FILE"/>, and checks
    /// it. Throws when it is not what its listing or its manifest says, leaving what came of it in
    /// the folder for the caller to clear.
    /// </summary>
    public async Task<HabboClientDownload> DownloadAsync(
        string url,
        string folder,
        IHabboClientDownloadProgress? progress,
        CancellationToken ct
    )
    {
        var asarPath = Path.Combine(folder, ASAR_FILE);
        HabboClientListing? listing = null;
        var source = url;

        if (new Uri(url).AbsolutePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            listing = await ListingAsync(url, ct).ConfigureAwait(false);
            source = listing.Archive;
            await DownloadToAsync(source, asarPath, listing, progress, ct).ConfigureAwait(false);
        }
        else
        {
            // An older release: a zip of the whole client, the asar inside it.
            var zipPath = Path.Combine(folder, "client.zip");

            await DownloadToAsync(url, zipPath, null, progress, ct).ConfigureAwait(false);

            var zip = await ZipFile.OpenReadAsync(zipPath, ct).ConfigureAwait(false);

            await using (zip.ConfigureAwait(false))
            {
                var entry = zip.Entries.FirstOrDefault(x =>
                    x.FullName.Replace('\\', '/') == ZIP_ASAR
                ) ?? throw new InvalidDataException($"The release's zip has no {ZIP_ASAR}.");

                await entry.ExtractToFileAsync(asarPath, ct).ConfigureAwait(false);
            }

            File.Delete(zipPath);
        }

        var asar = AsarArchive.Open(asarPath);
        var files = Verify(asar, progress, ct, out var releaseId);

        return new HabboClientDownload(
            source,
            listing,
            releaseId,
            BuiltAt(asar),
            files,
            new FileInfo(asarPath).Length
        );
    }

    /// <summary>Whether a release's archive on disk still has the size and SHA-256 its listing gave.</summary>
    public static async Task<bool> MatchesAsync(
        string asarPath,
        long size,
        string sha256,
        CancellationToken ct
    )
    {
        var file = new FileStream(
            asarPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read | FileShare.Delete,
            81920,
            useAsync: true
        );

        await using (file.ConfigureAwait(false))
        {
            return file.Length == size
                && Convert
                    .ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false))
                    .Equals(sha256, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Whether a release's name is one that can be kept as a folder's.</summary>
    public static bool IsVersion(string value) =>
        VersionPattern().IsMatch(value) && !value.StartsWith('.');

    /// <summary>The client's folder inside the asar: <c>client/</c> in a zip-era release, else its root.</summary>
    public static string RootOf(AsarArchive asar) =>
        asar.Has($"client/{MANIFEST}") ? "client/" : "";

    private async Task<HabboClientListing> ListingAsync(string url, CancellationToken ct)
    {
        var http = httpClients.CreateClient(HabboGamedataClient.HTTP_CLIENT);
        var text = await http.GetStringAsync(url, ct).ConfigureAwait(false);
        JsonNode? listing;

        try
        {
            listing = JsonNode.Parse(text);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(
                text.TrimStart().StartsWith('<')
                    ? $"Habbo sent a web page instead of {url} - it may be refusing this server's address."
                    : $"{url} is not JSON.",
                ex
            );
        }

        var asar = listing?["clientAsar"] as JsonObject;
        var archive = asar?["archive"]?.GetValue<string>();
        var size = asar?["size"]?.GetValue<long>() ?? 0;
        var sha256 = asar?["sha256"]?.GetValue<string>()?.ToLowerInvariant();

        // The archive is a plain file name beside the listing: nothing it says leads anywhere else.
        if (archive is null || !IsVersion(archive))
            throw new InvalidDataException($"{url} names no app.asar beside it.");

        if (size <= 0 || size > MAX_ASAR)
            throw new InvalidDataException(
                $"{url} gives the app.asar a size this server won't take ({size})."
            );

        if (sha256 is null || !Sha256Pattern().IsMatch(sha256))
            throw new InvalidDataException($"{url} gives the app.asar no SHA-256.");

        return new HabboClientListing(
            (listing as JsonObject)?["releaseId"] is JsonValue id
            && id.TryGetValue<string>(out var releaseId)
                ? releaseId
                : null,
            new Uri(new Uri(url), archive).ToString(),
            size,
            sha256
        );
    }

    /// <summary>
    /// Streams a file to disk, hashing it as it comes; with a listing, the file must have its size
    /// and hash. Without, it must at least be a zip. A web page in its place says so.
    /// </summary>
    private async Task DownloadToAsync(
        string url,
        string path,
        HabboClientListing? listing,
        IHabboClientDownloadProgress? progress,
        CancellationToken ct
    )
    {
        var http = httpClients.CreateClient(HTTP_CLIENT);
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
        progress?.Downloading(
            url,
            listing,
            listing?.Size ?? response.Content.Headers.ContentLength
        );

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var received = 0L;
        var head = new byte[512];
        var headLength = 0;
        var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

        await using (source.ConfigureAwait(false))
        {
            var file = new FileStream(
                path,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                81920,
                useAsync: true
            );

            await using (file.ConfigureAwait(false))
            {
                var buffer = new byte[81920];
                int read;

                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    received += read;

                    if (listing is not null && received > listing.Size)
                        throw new InvalidDataException($"{url} is larger than its listing says.");

                    if (headLength < head.Length)
                    {
                        var take = Math.Min(read, head.Length - headLength);

                        Array.Copy(buffer, 0, head, headLength, take);
                        headLength += take;
                    }

                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    progress?.Received(received);
                }
            }
        }

        var html =
            response.Content.Headers.ContentType?.MediaType?.Contains(
                "html",
                StringComparison.OrdinalIgnoreCase
            ) == true
            || (headLength > 0 && head[0] == (byte)'<');

        if (html)
            throw new InvalidDataException(
                $"Habbo sent a web page instead of {url} - it may be refusing this server's address."
            );

        if (response.Content.Headers.ContentLength is { } length && length != received)
            throw new InvalidDataException($"{url} was cut short ({received} of {length} bytes).");

        if (
            listing is not null
            && (
                received != listing.Size
                || Convert.ToHexStringLower(hash.GetHashAndReset()) != listing.Sha256
            )
        )
            throw new InvalidDataException(
                $"{url} is not the file its listing names (its size or SHA-256 differs)."
            );

        if (listing is null && (headLength < 2 || head[0] != (byte)'P' || head[1] != (byte)'K'))
            throw new InvalidDataException($"{url} is not a zip.");
    }

    /// <summary>Every file the release's manifest lists, each as large and hashed as it says.</summary>
    private static List<HabboClientReleaseFile> Verify(
        AsarArchive asar,
        IHabboClientDownloadProgress? progress,
        CancellationToken ct,
        out string? releaseId
    )
    {
        var root = RootOf(asar);
        var text = asar.ReadText(root + MANIFEST)
            ?? throw new InvalidDataException($"The release has no {MANIFEST}.");
        var manifest =
            JsonNode.Parse(text) as JsonObject
            ?? throw new InvalidDataException($"{MANIFEST} is not an object.");
        var listed = (manifest["files"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var files = new List<HabboClientReleaseFile>(listed.Count);

        releaseId = manifest["releaseId"]?.GetValue<string>();
        progress?.Checking(listed.Count);

        foreach (var entry in listed)
        {
            ct.ThrowIfCancellationRequested();

            var path = entry["path"]?.GetValue<string>()
                ?? throw new InvalidDataException($"{MANIFEST} lists a file with no path.");
            var size = entry["size"]?.GetValue<long>() ?? -1;
            var sha256 = (entry["sha256"]?.GetValue<string>() ?? "").ToLowerInvariant();
            var data = asar.Read(root + path)
                ?? throw new InvalidDataException($"The release lacks {path}.");

            if (
                data.LongLength != size
                || Convert.ToHexStringLower(SHA256.HashData(data)) != sha256
            )
                throw new InvalidDataException(
                    $"{path} is not the file the release's manifest lists."
                );

            files.Add(new HabboClientReleaseFile(path, size, sha256));
            progress?.Checked();
        }

        return files;
    }

    private static DateTime? BuiltAt(AsarArchive asar)
    {
        try
        {
            return
                asar.ReadText(RootOf(asar) + BUILD_INFO) is { } text
                && JsonNode.Parse(text)?["builtAtMs"] is JsonValue value
                && value.TryGetValue<double>(out var ms)
                ? DateTime.UnixEpoch.AddMilliseconds(ms)
                : null;
        }
        catch (Exception ex)
            when (ex is JsonException or AssetFormatException or InvalidOperationException)
        {
            return null;
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]+$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Pattern();
}
