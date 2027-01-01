using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Turbo.Assets;
using Turbo.Assets.Nitro;
using Turbo.Database.Entities.Assets;
using Turbo.Habbo.Libraries;
using Turbo.Primitives.Gamedata.Enums;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Gamedata.Assets;

/// <summary>
/// What the bundles section (<see cref="AssetBundleContentSection"/>) reads and writes: the
/// bundles a pack may hold, a pack's bundle checked and kept as an upload is, and which bundles
/// the hotel still draws from.
/// </summary>
internal sealed partial class AssetBundleService
{
    /// <summary>
    /// The bundles of <paramref name="kinds"/> a pack may hold: those of one of
    /// <paramref name="named"/> or numbered one of <paramref name="ids"/>, and, when both are
    /// null, the hotel's own: every one staff uploaded. Habbo's libraries are Habbo's releases'
    /// to bring.
    /// </summary>
    internal async Task<List<AssetBundleEntity>> HeldAsync(
        IReadOnlyCollection<AssetBundleKind> kinds,
        IReadOnlyCollection<(AssetBundleKind Kind, string Name)>? named,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    )
    {
        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        var query = dbCtx.AssetBundles.AsNoTracking().Where(x => kinds.Contains(x.Kind));

        if (named is null && ids is null)
            return await query
                .Where(x => x.Source == AssetBundleSource.Upload && x.Hash != null)
                .OrderBy(x => x.Kind)
                .ThenBy(x => x.Name)
                .ToListAsync(ct)
                .ConfigureAwait(false);

        var wanted = (named ?? []).ToHashSet();
        var names = wanted.Select(x => x.Name).Distinct(StringComparer.Ordinal).ToArray();
        var numbered = (ids ?? []).ToHashSet();

        return
        [
            .. (
                await query
                    .Where(x => names.Contains(x.Name) || numbered.Contains(x.Id))
                    .OrderBy(x => x.Id)
                    .ToListAsync(ct)
                    .ConfigureAwait(false)
            )
            // The database's collation folds case; a bundle's name is told apart exactly.
            .Where(x => numbered.Contains(x.Id) || wanted.Contains((x.Kind, x.Name))),
        ];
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
            "The asset bundle {Kind} {Name} is the plugin {PluginKey}'s",
            kind,
            name,
            actor.PluginKey
        );

        return (await HeldAsync([kind], [(kind, name)], null, ct).ConfigureAwait(false))
            .Single()
            .Id;
    }

    /// <summary>
    /// Which of these bundles the hotel names, by their row's id: furniture is drawn from it, a
    /// pet has breeds of it (<see cref="AssetBundleUsage"/>). The furniture definitions numbered
    /// one of <paramref name="leaving"/> are not counted: they go first.
    /// </summary>
    internal async Task<IReadOnlySet<int>> UsedAsync(
        IReadOnlyCollection<AssetBundleEntity> rows,
        IReadOnlyCollection<int> leaving,
        CancellationToken ct
    )
    {
        var used = new HashSet<int>();

        if (rows.Count == 0)
            return used;

        var dbCtx = await dbCtxFactory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using var dbCtxScope = dbCtx.ConfigureAwait(false);

        foreach (var kind in rows.GroupBy(x => x.Kind))
        {
            var usage = await AssetBundleUsage
                .LoadAsync(dbCtx, kind.Key, ct, leaving)
                .ConfigureAwait(false);
            var numbers = await AssetBundleNumbers
                .LoadAsync(dbCtx, kind.Key, ct, [.. kind.Select(x => x.Name)])
                .ConfigureAwait(false);

            used.UnionWith(
                kind.Where(x => usage.IsUsed(x.Kind, x.Name, numbers)).Select(x => x.Id)
            );
        }

        return used;
    }
}
