using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Admin.Api.Contracts;
using Turbo.Primitives.Players.Enums.Wallet;
using Turbo.Primitives.Players.Wallet;
using Turbo.Primitives.Plugins.Content;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The hotel's currencies as plugin content (<c>content/currencies.json</c>), by what each is
/// (its type, and for activity points their number), saved through
/// <see cref="AdminCurrencyEditor"/>. A hotel has one currency of each kind whatever it is called,
/// so a plugin's duckets are the hotel's duckets under another name, never a second currency.
/// Credits, and a currency players hold or prices are in, are not taken back with a plugin.
/// </summary>
internal sealed class CurrencyContentSection(AdminCurrencyEditor editor)
    : EditorContentSection<CurrencyContentItem, CurrencyRequest>
{
    private static readonly string ACTIVITY_POINTS = CurrencyKeys.NameOf(
        CurrencyType.ActivityPoints
    );

    public override string Name => "currencies";

    public override string Title => "Currencies";

    /// <summary>First: what is priced comes after what it is priced in.</summary>
    public override int Order => 10;

    protected override string KeyOf(CurrencyContentItem item) =>
        item.ActivityPointType is { } number
            ? $"{item.Type}:{number.ToString(CultureInfo.InvariantCulture)}"
            : item.Type!;

    protected override CurrencyContentItem Normalize(CurrencyContentItem item)
    {
        var type = (item.Type ?? string.Empty).Trim().ToLowerInvariant();

        if (type.Length == 0)
            throw new ArgumentException("It has no type.");

        var points = type == ACTIVITY_POINTS;

        if (points && item.ActivityPointType is null)
            throw new ArgumentException("Activity points need their number.");

        return new CurrencyContentItem(
            (item.Name ?? string.Empty).Trim().ToLowerInvariant(),
            type,
            points ? item.ActivityPointType : null,
            item.Enabled ?? true
        );
    }

    /// <summary>What an achievement that pays in it waits for (<c>AchievementCatalog.LackingAsync</c>).</summary>
    protected override IEnumerable<string> Brings(CurrencyContentItem item) =>
        [ContentNames.Currency(KeyOf(item))];

    protected override CurrencyRequest RequestOf(CurrencyContentItem item) =>
        new(item.Name, item.Type, item.ActivityPointType, item.Enabled);

    protected override async Task<IReadOnlyList<(int Id, CurrencyContentItem Item)>> RowsAsync(
        IReadOnlyCollection<string>? keys,
        IReadOnlyCollection<int>? ids,
        CancellationToken ct
    ) =>
        [
            .. (await editor.ListAsync(ct).ConfigureAwait(false)).Items.Select(x =>
                (
                    x.Id,
                    new CurrencyContentItem(
                        x.Name,
                        x.Type,
                        x.Type == ACTIVITY_POINTS ? x.ActivityPointType : null,
                        x.Enabled
                    )
                )
            ),
        ];

    protected override Task<ImmutableArray<BatchSaved>> SaveAsync(
        IReadOnlyList<BatchSave<CurrencyRequest>> items,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.SaveManyAsync(items, actor.Name, dryRun, ct);

    protected override Task<ImmutableArray<BatchSaved>> DeleteAsync(
        IReadOnlyList<int> ids,
        ContentActor actor,
        bool dryRun,
        CancellationToken ct
    ) => editor.DeleteManyAsync(ids, actor.Name, dryRun, ct);
}
