using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Turbo.Primitives.Players;
using Turbo.Primitives.Plugins;
using Turbo.Primitives.Plugins.Content;
using Turbo.Primitives.Plugins.Enums;

namespace Turbo.Plugins.Content;

/// <summary>
/// What a plugin's content gave the hotel, as its data (<see cref="IPluginDataOwner"/>): the
/// dry run lists each section with the rows that would go, and deleting the plugin's data takes
/// back the rows the plugin added that are still as it gave them, through their section. A row
/// staff changed since, one the hotel had already (adopted) and one its section refuses to
/// remove (players hold it, or the hotel stands on it) all stay, as the hotel's own; the ledger
/// then forgets the plugin. Kept data keeps the ledger, so installing the plugin again picks
/// its rows up.
/// </summary>
internal sealed class PluginContentData(
    PluginContent content,
    PluginContentLedger ledger,
    ILogger<PluginContentData> logger
) : IPluginDataOwner
{
    public async Task<ImmutableArray<PluginDataItem>> FindAsync(
        PluginDataScope plugin,
        CancellationToken ct
    ) =>
        [
            .. (await SurveyAsync(plugin.Key, ct).ConfigureAwait(false)).Select(
                x => new PluginDataItem(PluginDataKind.Content, x.Title, x.Goes.Length, x.Stays)
            ),
        ];

    public async Task RemoveAsync(
        PluginDataScope plugin,
        ImmutableArray<PluginDataItem> found,
        PlayerId actor,
        CancellationToken ct
    )
    {
        // In its turn: a retry of what waited must not give the plugin an item meanwhile.
        var failures = await content
            .InTurnAsync(() => TakeBackAsync(plugin, actor, ct), ct)
            .ConfigureAwait(false);

        if (failures.Count > 0)
            throw new InvalidOperationException(string.Join(" ", failures));
    }

    /// <summary>
    /// Removes what the plugin gave that is still as given and forgets the plugin; answers the
    /// sections whose removal failed, each with why.
    /// </summary>
    private async Task<List<string>> TakeBackAsync(
        PluginDataScope plugin,
        PlayerId actor,
        CancellationToken ct
    )
    {
        // Looked at again rather than taken from the dry run: a row staff changed, or players
        // came to hold, since then stays.
        var held = await SurveyAsync(plugin.Key, ct).ConfigureAwait(false);
        var who = new ContentActor(plugin.Key, actor);
        var failures = new List<string>();

        // Last installed, first removed: what stands on another section's rows goes before them.
        foreach (var section in held.Reverse())
        {
            if (section.Section is null || section.Goes.IsEmpty)
                continue;

            try
            {
                var removed = await section
                    .Section.RemoveAsync(section.Goes, who, dryRun: false, ct)
                    .ConfigureAwait(false);

                foreach (var stays in removed.Where(x => x.Refusal is not null))
                    logger.LogInformation(
                        "{Key} of the {Section} the plugin {PluginKey} gave stays: {Reason}",
                        stays.Key,
                        section.Name,
                        plugin.Key,
                        stays.Refusal
                    );
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(
                    ex,
                    "Removing the {Section} the plugin {PluginKey} gave failed",
                    section.Name,
                    plugin.Key
                );
                failures.Add($"{section.Title}: {ex.Message}");
            }
        }

        await ledger.ForgetAsync(plugin.Key, ct).ConfigureAwait(false);

        return failures;
    }

    /// <summary>
    /// Each section the ledger holds items of for the plugin, in install order: the rows that
    /// would go (those the plugin added that are still as it gave them, and that their section
    /// would remove), and in words what stays. The sections are asked last first, as they are
    /// removed, each told the rows of the later ones that go before its own: a bundle is free
    /// to go once the furni drawn from it does.
    /// </summary>
    private async Task<ImmutableArray<Held>> SurveyAsync(string pluginKey, CancellationToken ct)
    {
        var known = await ledger.LoadAsync(pluginKey, ct).ConfigureAwait(false);
        var held = ImmutableArray.CreateBuilder<Held>();
        var leaving = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in content.InOrder(known.Keys).Reverse())
        {
            var items = known[name];
            var adopted = items.Values.Count(x => x.State == PluginContentState.Adopted);
            var given = items
                .Values.Where(x =>
                    x
                        is {
                            State: PluginContentState.Given,
                            TargetId: not null,
                            GivenHash: not null
                        }
                )
                .ToList();

            if (content.Find(name) is not { } section)
            {
                held.Add(
                    new Held(
                        name,
                        name,
                        null,
                        [],
                        given.Count + adopted > 0
                            ? "This server no longer has the section, so its rows stay."
                            : null
                    )
                );
                continue;
            }

            var hashes = given.ToDictionary(
                x => x.TargetId!,
                x => x.GivenHash!,
                StringComparer.Ordinal
            );
            var rows =
                hashes.Count == 0
                    ? []
                    : await section
                        .ReadAsync(new ContentLookup([], [.. hashes.Keys]), ct)
                        .ConfigureAwait(false);
            // A row of a section that never updates is not compared: its section says what stays.
            ImmutableArray<ContentRow> asGiven =
            [
                .. rows.Where(x =>
                    hashes.TryGetValue(x.TargetId, out var hash)
                    && (!section.Updates || PluginContentRules.HashOf(section, x.Value) == hash)
                ),
            ];
            var changed = rows.Count(x => hashes.ContainsKey(x.TargetId)) - asGiven.Length;

            // Asked of the section as a plan, which removes nothing and so has nobody for
            // its actor: what players hold or the hotel stands on stays too.
            var answers = asGiven.IsEmpty
                ? []
                : await section
                    .PlanRemovalAsync(asGiven, new ContentActor(pluginKey, default), leaving, ct)
                    .ConfigureAwait(false);
            ImmutableArray<ContentRow> goes =
            [
                .. asGiven.Zip(answers).Where(x => x.Second.Refusal is null).Select(x => x.First),
            ];
            var inUse = asGiven.Length - goes.Length;

            leaving.UnionWith(goes.Select(x => ContentNames.Row(section.Name, x.TargetId)));

            string?[] stays =
            [
                changed > 0 ? $"{changed} changed since" : null,
                adopted > 0 ? $"{adopted} the hotel had already" : null,
                inUse > 0 ? $"{inUse} in use" : null,
            ];

            held.Add(
                new Held(
                    name,
                    section.Title,
                    section,
                    goes,
                    stays.OfType<string>().ToList() is { Count: > 0 } parts
                        ? $"Stay: {string.Join(", ", parts)}."
                        : null
                )
            );
        }

        held.Reverse();

        return held.ToImmutable();
    }

    /// <summary>What the hotel holds of one section of a plugin's content.</summary>
    private sealed record Held(
        string Name,
        string Title,
        IContentSection? Section,
        ImmutableArray<ContentRow> Goes,
        string? Stays
    );
}
