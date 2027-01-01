using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Turbo.Database.Context;
using Turbo.Gamedata.Assets.Publishing;
using Turbo.Gamedata.Configuration;
using Turbo.Gamedata.Variables;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Players;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// <see cref="IImageLibraryCopies"/>. The addresses come from whoever made the file that names
/// them, so they are asked over https alone, and only what reads as a picture is kept.
/// </summary>
internal sealed class ImageLibraryCopies(
    IDbContextFactory<TurboDbContext> dbCtxFactory,
    IHttpClientFactory httpClients,
    IOptions<AssetBundleConfig> config,
    AssetBundleService bundles,
    ILogger<IImageLibraryCopies> logger
) : IImageLibraryCopies
{
    public const string HTTP_CLIENT = "image-library-copies";

    /// <summary>How much of the picture's own name its copy's keeps; a row's name has room for no more than 128 in all.</summary>
    private const int NAME_LENGTH = 64;

    private const int HASH_LENGTH = 12;

    /// <summary>The name of a picture whose address has none.</summary>
    private const string UNNAMED = "picture";

    public async Task<string?> GetAddressAsync(CancellationToken ct)
    {
        var variables = PublishedAddresses.ADDRESSES.Select(x => x.Variable).ToList();
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var values = await dbCtx
            .GamedataVariables.AsNoTracking()
            .Where(x => variables.Contains(x.Key))
            .ToDictionaryAsync(x => x.Key, x => ExternalVariablesFile.TextOf(x.Value), ct)
            .ConfigureAwait(false);
        var targets = await dbCtx
            .AssetPublishTargets.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => x.PublicUrl)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return PublishedAddresses.LibraryOf(targets, values);
    }

    public async Task<ImmutableDictionary<string, string>> CopyAsync(
        string folder,
        IReadOnlyCollection<string> addresses,
        PlayerId player,
        CancellationToken ct
    )
    {
        var copies = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        var atOnce = Math.Max(1, config.Value.DownloadConcurrency);

        // Kept one at a time: two addresses may have the same picture, which is one file and row.
        foreach (var batch in addresses.Distinct(StringComparer.Ordinal).Chunk(atOnce))
        {
            var pictures = await Task.WhenAll(batch.Select(x => DownloadAsync(x, ct)))
                .ConfigureAwait(false);

            foreach (var (address, picture) in batch.Zip(pictures))
            {
                if (picture is not { } found)
                    continue;

                var name = $"{folder}/{found.Name}";

                await bundles
                    .KeepAsync(AssetBundleKind.LibraryImage, name, found.Data, player, ct)
                    .ConfigureAwait(false);
                copies[address] = name;
            }
        }

        return copies.ToImmutable();
    }

    /// <summary>The picture at the address and the name its copy gets; null, and why in the log, when there is none.</summary>
    private async Task<(string Name, byte[] Data)?> DownloadAsync(
        string address,
        CancellationToken ct
    )
    {
        if (HttpsAddress.Of(address) is not { } url)
        {
            logger.LogWarning("The picture {Address} has no web address to copy it from", address);

            return null;
        }

        try
        {
            var data = await httpClients
                .CreateClient(HTTP_CLIENT)
                .GetByteArrayAsync(url, ct)
                .ConfigureAwait(false);

            if (MediaImageSize.TypeOf(data) is { } type)
                return (NameOf(url, type, data), data);

            logger.LogWarning("What {Url} answered is not a PNG, GIF, JPEG or WebP", url);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "The picture {Url} could not be copied", url);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // HttpClient's own timeout, not the caller giving up.
            logger.LogWarning(ex, "The picture {Url} did not come in time", url);
        }

        return null;
    }

    /// <summary>
    /// <c>cg24_armchair-1f0c2a9b7d3e.png</c>: its own name, in what a file's may hold and in lower
    /// case as a host may tell cases apart and the rows do not, then its content's hash, as two
    /// hosts may each have a <c>bg.png</c>.
    /// </summary>
    private static string NameOf(string url, string type, byte[] data)
    {
        var own = Path.GetFileNameWithoutExtension(
            Uri.UnescapeDataString(new Uri(url).Segments[^1])
        );
        var name = string.Concat(
            own.Take(NAME_LENGTH)
                .Select(x =>
                    char.IsAsciiLetterOrDigit(x) || x == '-' ? char.ToLowerInvariant(x) : '_'
                )
        );
        var hash = Convert.ToHexStringLower(SHA256.HashData(data))[..HASH_LENGTH];

        return $"{(name.Trim('_').Length == 0 ? UNNAMED : name)}-{hash}.{(type == "jpeg" ? "jpg" : type)}";
    }
}
