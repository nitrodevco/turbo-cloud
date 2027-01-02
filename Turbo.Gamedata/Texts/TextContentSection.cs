using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Achievements;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Gamedata.Texts;

/// <summary>
/// The hotel's external texts as pack content (<c>content/texts.json</c>), by key: the names and
/// descriptions of what the rest of a pack brings. All of one install are one change set of the
/// texts' history (<see cref="GamedataTextService.WriteContentAsync"/>). A pack may give a text
/// of Habbo's another value, as staff may: the hotel has it already, so it is theirs to choose.
/// </summary>
internal sealed class TextContentSection(GamedataTextService texts)
    : JsonContentSection<TextContentItem>
{
    public const string NAME = ContentSections.TEXTS;

    public override string Name => NAME;

    public override string Title => "Texts";

    /// <summary>First: an achievement waits for its badges' names.</summary>
    public override int Order => 5;

    public override string InstallNode => PermissionNodes.Gamedata.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.GAMEDATA_VIEW;

    protected override string KeyOf(TextContentItem item) => item.Key!;

    protected override ContentLabel LabelOf(TextContentItem item) => new(item.Value);

    protected override TextContentItem Normalize(TextContentItem item) =>
        new()
        {
            Key = item.Key?.Trim() is { Length: > 0 } key
                ? key
                : throw new ArgumentException("It has no key."),
            Value = (item.Value ?? throw new ArgumentException("It has no value.")).Trim(),
        };

    /// <summary>
    /// The text, and for one that names a single level's badge the text that would name them all:
    /// an achievement takes either (<c>AchievementCatalog.LackingAsync</c>), and waits for the second.
    /// </summary>
    protected override IEnumerable<string> Brings(TextContentItem item)
    {
        yield return ContentNames.Text(item.Key!);

        if (item.Key!.StartsWith(AchievementBadgeCodes.NAME_KEY, StringComparison.Ordinal))
            yield return ContentNames.Text(AchievementBadgeCodes.BaseOf(item.Key));
    }

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await texts
                    .HeldAsync(
                        lookup?.Keys,
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(new TextContentItem { Key = x.Key, Value = x.Value }, x.Id)),
        ];

    public override Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    ) =>
        texts.WriteContentAsync(
            [.. batch.Items.Select(x => (x.Key, IdOf(x.TargetId), Value: ItemOf(x.Value).Value!))],
            batch.Actor,
            batch.DryRun,
            ct
        );
}
