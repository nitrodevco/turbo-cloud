using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Admin.Api.Contracts;
using Turbo.Admin.Configuration;
using Turbo.Primitives.Gamedata;

namespace Turbo.Admin.Assets;

/// <summary>
/// The client's image addresses, read from the external variables the hotel serves it
/// (<see cref="GamedataFiles.EXTERNAL_VARIABLES"/>) so the panel draws the same pictures players
/// see. They are written as the client resolves them: <c>${key}</c> is another key's value, and
/// an address that names no host is under the client's page (<see cref="AdminConfig.ClientLoginUrl"/>);
/// without one, such an address is left out. One starting <c>//</c> names its host, so it is kept. Read again whenever the variables are built anew.
/// The client's pages are read as each request uses them, so a panel change to them applies at once.
/// When the furniture icons name a <c>%revision%</c> (Habbo's own furni host files them under it),
/// each furniture's revision is read from the furnidata the hotel serves, again whenever it is
/// built anew.
/// </summary>
public sealed class ClientAssets(
    IGamedataFileService files,
    IOptionsMonitor<AdminConfig> config,
    ILogger<ClientAssets> logger
)
{
    public const string TEMPLATES = "asset.bundles.templates";

    /// <summary>The placeholder of a furniture's furnidata revision in <see cref="ClientImageVariables.FURNI_ICON"/>.</summary>
    public const string REVISION = "%revision%";

    private const string KEY_OPEN = "${";
    private const char KEY_CLOSE = '}';

    // As many rounds as the client's own `interpolate` makes.
    private const int MAX_KEY_DEPTH = 3;

    private (string Hash, string Page, ClientAssetsResponse Assets) _read = (
        "",
        "",
        ClientAssetsResponse.NONE
    );

    private (string Hash, IReadOnlyDictionary<string, int> Revisions) _revisions = (
        "",
        new Dictionary<string, int>()
    );

    public async Task<ClientAssetsResponse> GetAsync(CancellationToken ct)
    {
        var assets = await AddressesAsync(ct).ConfigureAwait(false);

        return assets.FurniIcon.Contains(REVISION, StringComparison.OrdinalIgnoreCase)
            ? assets with
            {
                FurniRevisions = await RevisionsAsync(ct).ConfigureAwait(false),
            }
            : assets;
    }

    private async Task<ClientAssetsResponse> AddressesAsync(CancellationToken ct)
    {
        var options = config.CurrentValue;

        try
        {
            var current = await files
                .GetCurrentAsync(GamedataFiles.EXTERNAL_VARIABLES, ct)
                .ConfigureAwait(false);
            var read = _read;

            if (current.File.Hash == read.Hash && options.ClientLoginUrl == read.Page)
                return WithSettings(read.Assets, options);

            using var content = new GZipStream(
                new MemoryStream(current.Gzipped),
                CompressionMode.Decompress
            );
            var assets = Read(content, options);

            _read = (current.File.Hash, options.ClientLoginUrl, assets);

            return assets;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Pictures are a convenience: the panel works without them, so keep what was read last.
            logger.LogWarning(ex, "Could not read the client's external variables");

            return WithSettings(_read.Assets, options);
        }
    }

    /// <summary>What was read, with the addresses that are settings of the panel's as they are now.</summary>
    private static ClientAssetsResponse WithSettings(
        ClientAssetsResponse read,
        AdminConfig options
    ) => read with { Imager = options.ImagerUrl.TrimEnd('/'), Preview = PreviewUrl(options) };

    /// <summary>Each furniture's revision by class name, from the furnidata the hotel serves; the last read when it can't be.</summary>
    private async Task<IReadOnlyDictionary<string, int>> RevisionsAsync(CancellationToken ct)
    {
        try
        {
            var current = await files
                .GetCurrentAsync(GamedataFiles.FURNITURE_DATA, ct)
                .ConfigureAwait(false);
            var read = _revisions;

            if (current.File.Hash == read.Hash)
                return read.Revisions;

            using var content = new GZipStream(
                new MemoryStream(current.Gzipped),
                CompressionMode.Decompress
            );
            var revisions = ReadRevisions(content);

            _revisions = (current.File.Hash, revisions);

            return revisions;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Could not read the furniture's revisions from the furnidata");

            return _revisions.Revisions;
        }
    }

    /// <summary>The <c>revision</c> of each <c>roomitemtypes</c> and <c>wallitemtypes</c> furnitype, by its <c>classname</c>.</summary>
    private static Dictionary<string, int> ReadRevisions(Stream content)
    {
        using var document = JsonDocument.Parse(content);
        var revisions = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var kind in (string[])["roomitemtypes", "wallitemtypes"])
        {
            if (
                !document.RootElement.TryGetProperty(kind, out var types)
                || !types.TryGetProperty("furnitype", out var list)
                || list.ValueKind != JsonValueKind.Array
            )
                continue;

            foreach (var item in list.EnumerateArray())
            {
                if (
                    item.TryGetProperty("classname", out var name)
                    && name.ValueKind == JsonValueKind.String
                    && item.TryGetProperty("revision", out var revision)
                    && revision.ValueKind == JsonValueKind.Number
                    && revision.TryGetInt32(out var value)
                )
                    revisions.TryAdd(name.GetString() ?? "", value);
            }
        }

        return revisions;
    }

    private static ClientAssetsResponse Read(Stream content, AdminConfig options)
    {
        using var document = JsonDocument.Parse(content);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var property in document.RootElement.EnumerateObject())
            if (property.Value.ValueKind == JsonValueKind.String)
                values[property.Name] = property.Value.GetString() ?? "";

        var page =
            Uri.TryCreate(options.ClientLoginUrl, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
                ? url
                : null;

        string Value(string key) =>
            values.TryGetValue(key, out var value)
                ? Absolute(page, Interpolate(values, value))
                : "";

        return new ClientAssetsResponse(
            Value(ClientImageVariables.CATALOG_ICON),
            Value(ClientImageVariables.CATALOG_IMAGE),
            Value(ClientImageVariables.FURNI_ICON),
            Value(ClientImageVariables.BADGE),
            Value(ClientImageVariables.IMAGE_LIBRARY),
            Value(TEMPLATES),
            options.ImagerUrl.TrimEnd('/'),
            PreviewUrl(options)
        );
    }

    /// <summary>
    /// The client's preview host: <c>ClientPreviewUrl</c>, else the page of <c>ClientLoginUrl</c>,
    /// its query replaced by <c>?preview</c>; empty when neither is an http(s) address.
    /// </summary>
    private static string PreviewUrl(AdminConfig options) =>
        ClientPage(options) is { } url
            ? new UriBuilder(url) { Query = "preview", Fragment = "" }
                .Uri
                .AbsoluteUri
            : "";

    /// <summary>
    /// The client's page: <c>ClientPreviewUrl</c>, else <c>ClientLoginUrl</c>; null when neither is
    /// an http(s) address.
    /// </summary>
    internal static Uri? ClientPage(AdminConfig options)
    {
        var page = string.IsNullOrWhiteSpace(options.ClientPreviewUrl)
            ? options.ClientLoginUrl
            : options.ClientPreviewUrl;

        return
            Uri.TryCreate(page, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            ? url
            : null;
    }

    /// <summary>Every <c>${key}</c> the config has a value for, replaced, as the client does.</summary>
    internal static string Interpolate(Dictionary<string, string> values, string text)
    {
        for (var round = 0; round < MAX_KEY_DEPTH; round++)
        {
            var replaced = false;
            var start = text.IndexOf(KEY_OPEN, StringComparison.Ordinal);

            while (start >= 0)
            {
                var end = text.IndexOf(KEY_CLOSE, start + KEY_OPEN.Length);

                if (end < 0)
                    break;

                var key = text[(start + KEY_OPEN.Length)..end];

                if (values.TryGetValue(key, out var value))
                {
                    text = string.Concat(text.AsSpan(0, start), value, text.AsSpan(end + 1));
                    replaced = true;
                    start = text.IndexOf(KEY_OPEN, start + value.Length, StringComparison.Ordinal);
                }
                else
                {
                    start = text.IndexOf(KEY_OPEN, end + 1, StringComparison.Ordinal);
                }
            }

            if (!replaced)
                break;
        }

        return text;
    }

    /// <summary>
    /// An address the browser would read beside the client, made one the panel can read: under
    /// the page's scheme when it starts <c>//</c>, its host when it starts <c>/</c>, and its
    /// folder when it names neither. Built by hand, because <see cref="Uri"/> would escape the
    /// <c>%name%</c> placeholders. Without the page, only an address with its own host is kept,
    /// one starting <c>//</c> under https.
    /// </summary>
    private static string Absolute(Uri? source, string address)
    {
        if (address.Length == 0 || address.Contains("://", StringComparison.Ordinal))
            return address;

        if (address.StartsWith("//", StringComparison.Ordinal))
            return $"{source?.Scheme ?? Uri.UriSchemeHttps}:{address}";

        if (source is null)
            return "";

        var origin = source.GetLeftPart(UriPartial.Authority);

        if (address.StartsWith('/'))
            return origin + address;

        var path = source.AbsolutePath;

        return origin + path[..(path.LastIndexOf('/') + 1)] + address;
    }
}
