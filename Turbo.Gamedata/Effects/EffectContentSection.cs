using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Database.Entities.Gamedata;
using Turbo.Gamedata.Assets;
using Turbo.Gamedata.Texts;
using Turbo.Primitives.Gamedata;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.Effects;

/// <summary>
/// The names and lengths of the hotel's own avatar effects as pack content
/// (<c>content/effects.json</c>, <c>docs/packs.md</c>), each by the bundle that draws it. The
/// bundle makes the effect and gives it its number; this says what it is called under that
/// number. Habbo's effects come with Habbo's releases.
/// </summary>
internal sealed class EffectContentSection(EffectLibraries effects, GamedataTextService texts)
    : JsonContentSection<EffectContentItem>
{
    public const string NAME = ContentSections.EFFECTS;

    private const string HABBOS =
        "It is Habbo's effect: a pack names effects of its own, and never Habbo's.";
    private const string GONE = "The effect it was is gone.";

    public override string Name => NAME;

    public override string Title => "Effects";

    /// <summary>After the bundles that make them, before everything that names an effect.</summary>
    public override int Order => 35;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override string KeyOf(EffectContentItem item) => item.Library!;

    /// <summary>The bundle that makes it.</summary>
    protected override IEnumerable<ContentUse> Uses(EffectContentItem item) =>
        [ContentUse.Bundle(PackBundles.EFFECTS, item.Library!)];

    protected override ContentLabel LabelOf(EffectContentItem item) => new(item.Name);

    protected override EffectContentItem Normalize(EffectContentItem item)
    {
        if (Said(item.Library) is not { } library)
            throw new ArgumentException("It has no library: the bundle that draws it.");

        // The client divides by it.
        if (item.Duration is < 1)
            throw new ArgumentException($"{library} lasts a second at least.");

        return new EffectContentItem
        {
            Library = library,
            Name = Said(item.Name),
            Description = Said(item.Description),
            Duration = item.Duration,
        };
    }

    /// <summary>An effect as its bundle made it, with nothing anyone said of it.</summary>
    public override bool IsBuiltIn(ContentRow row) =>
        ItemOf(row.Value) is { Name: null, Description: null, Duration: null };

    public override async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        var held = (
            await effects.FindAsync([.. items.Select(x => x.Key)], [], ct).ConfigureAwait(false)
        )
            .Select(x => x.Library)
            .ToHashSet(AssetBundleNumbers.NAMES);

        return items
            .Where(x => !held.Contains(x.Key))
            .ToImmutableDictionary(
                x => x.Key,
                x => ImmutableArray.Create(ContentNames.Effect(x.Key)),
                StringComparer.Ordinal
            );
    }

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    )
    {
        var rows = (
            lookup is null
                ? await effects.OwnAsync(ct).ConfigureAwait(false)
                : await effects
                    .FindAsync(lookup.Keys, [.. lookup.TargetIds.Select(IdOf).OfType<int>()], ct)
                    .ConfigureAwait(false)
        )
            .Where(x => x.HabboId is null)
            .ToList();
        var said = await texts
            .GetValuesAsync(
                [
                    .. rows.SelectMany(x =>
                        new[]
                        {
                            GamedataTextKeys.Effect(x.Id),
                            GamedataTextKeys.EffectDescription(x.Id),
                        }
                    ),
                ],
                ct
            )
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(x =>
                RowOf(
                    new EffectContentItem
                    {
                        Library = x.Library,
                        Name = Said(said.GetValueOrDefault(GamedataTextKeys.Effect(x.Id))),
                        Description = Said(
                            said.GetValueOrDefault(GamedataTextKeys.EffectDescription(x.Id))
                        ),
                        Duration = x.DurationSeconds,
                    },
                    x.Id
                )
            ),
        ];
    }

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var rows = await effects
            .FindAsync(
                [.. batch.Items.Select(x => x.Key)],
                [.. batch.Items.Select(x => IdOf(x.TargetId)).OfType<int>()],
                ct
            )
            .ConfigureAwait(false);
        var answers = ImmutableArray.CreateBuilder<ContentWritten>(batch.Items.Length);
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        var durations = new Dictionary<int, int?>();

        foreach (var write in batch.Items)
        {
            var item = ItemOf(write.Value);

            if (Refusal(write, rows, batch) is { } refusal)
            {
                answers.Add(ContentWritten.Refused(write.Key, refusal));
                continue;
            }

            try
            {
                Check(item.Name);
                Check(item.Description);
            }
            catch (ArgumentException ex)
            {
                answers.Add(ContentWritten.Refused(write.Key, ex.Message));
                continue;
            }

            var id = RowOf(write, rows)!.Id;

            values[GamedataTextKeys.Effect(id)] = item.Name;
            values[GamedataTextKeys.EffectDescription(id)] = item.Description;
            durations[id] = item.Duration;
            answers.Add(ContentWritten.Done(write.Key, id));
        }

        if (batch.DryRun || durations.Count == 0)
            return answers.MoveToImmutable();

        await effects.SetDurationsAsync(durations, ct).ConfigureAwait(false);
        await texts
            .SetAsync(
                values,
                $"{durations.Count} effects from the pack {batch.Actor.PackKey}",
                batch.Actor.Player.Value > 0 ? batch.Actor.Player : null,
                ct
            )
            .ConfigureAwait(false);

        return answers.MoveToImmutable();

        static void Check(string? text)
        {
            if (text is not null)
                GamedataTextService.CheckValue(text);
        }
    }

    private static string? Refusal(
        ContentWrite write,
        IReadOnlyList<AvatarEffectEntity> rows,
        ContentBatch batch
    )
    {
        if (
            batch.IsHotelsOwn(
                PackBundles.SECTION,
                PackBundles.KeyOf(PackBundles.EFFECTS, write.Key)
            )
        )
            return $"The hotel has an effect bundle {write.Key} of its own. Take the pack's to name it.";

        return RowOf(write, rows) switch
        {
            null => GONE,
            { HabboId: not null } => HABBOS,
            _ => null,
        };
    }

    /// <summary>The effect an item is: the ledger's, or the one its library draws.</summary>
    private static AvatarEffectEntity? RowOf(
        ContentWrite write,
        IReadOnlyList<AvatarEffectEntity> rows
    ) =>
        write.TargetId is null
            ? rows.FirstOrDefault(x => AssetBundleNumbers.NAMES.Equals(x.Library, write.Key))
            : rows.FirstOrDefault(x => x.Id == IdOf(write.TargetId));

    private static string? Said(string? text) => text?.Trim() is { Length: > 0 } said ? said : null;
}
