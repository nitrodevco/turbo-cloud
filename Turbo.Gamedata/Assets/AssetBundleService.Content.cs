using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Assets;
using Turbo.Database.Extensions;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Packs;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// What the bundles section (<see cref="AssetBundleContentSection"/>) reads and writes: the
/// bundles a pack may hold, a pack's bundle checked and kept as an upload is, and which bundles
/// the hotel still draws from.
/// </summary>
internal sealed partial class AssetBundleService
{
    /// <summary>The bundles a pack may hold (<see cref="AssetBundleEntityExtensions.HeldAsync"/>).</summary>
    internal async Task<List<AssetBundleEntity>> HeldAsync(
        IReadOnlyCollection<AssetBundleKind> kinds,
        IReadOnlyCollection<(AssetBundleKind Kind, string Name)>? named,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        return await dbCtx.HeldAsync(kinds, named, ids, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Why <paramref name="data"/> can't be kept as a pack's bundle of <paramref name="kind"/>
    /// called <paramref name="name"/>; null when it can. A pack's bundle is a <c>.nitro</c> the
    /// hotel keeps as it is, so the ledger tells it by its bytes: a library still to convert is
    /// uploaded on the Assets page, and the pack made from there.
    /// </summary>
    internal string? PackBundleProblem(AssetBundleKind kind, string name, byte[] data)
    {
        if (!store.IsValidName(kind, name))
            return "Its name can't be a bundle's: use letters, digits, _, - and .";

        try
        {
            CheckFile(data);

            if (LegacyNitroBundle.IsLegacy(data) || !NitroBundle.IsNitro(data))
                return "It is not a .nitro bundle as this server keeps them: upload the library on the Assets page and make the pack from the hotel's.";

            return
                AssetKindDetector.Of(NitroBundle.Read(data).AssetData(name)) is { } found
                && found != kind
                ? $"It is a library of another kind ({found}), not {kind}."
                : null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
        catch (AssetFormatException ex)
        {
            return $"The file can't be taken: {ex.Message}";
        }
    }

    /// <summary>
    /// Keeps a pack's bundle as an upload is kept, over the bundle of its name when there is
    /// one; the id of its row. <paramref name="data"/> is one
    /// <see cref="PackBundleProblem"/> found nothing wrong with.
    /// </summary>
    internal async Task<int> KeepPackBundleAsync(
        AssetBundleKind kind,
        string name,
        byte[] data,
        ContentActor actor,
        CancellationToken ct
    )
    {
        await KeepAsync(kind, name, data, actor.Player, ct).ConfigureAwait(false);

        logger.LogInformation(
            "The asset bundle {Kind} {Name} is the pack {PackKey}'s",
            kind,
            name,
            actor.PackKey
        );

        return (await HeldAsync([kind], [(kind, name)], null, ct).ConfigureAwait(false))
            .Single()
            .Id;
    }
}
