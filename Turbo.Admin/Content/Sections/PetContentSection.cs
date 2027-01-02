using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Turbo.Primitives.Packs;
using Turbo.Primitives.Players.Permissions;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// The hotel's own pets as pack content (<c>content/pets.json</c>, <c>docs/packs.md</c>), each by
/// the bundle that draws it: what it is called, its palettes and what it says. The bundle makes
/// the pet and gives its type a number; this is saved under that number, through the pet editor.
/// Habbo's pets come with Habbo's releases.
/// </summary>
internal sealed class PetContentSection(AdminPetEditor editor) : JsonContentSection<PetContentItem>
{
    public const string NAME = ContentSections.PETS;

    private const string HABBOS =
        "It is Habbo's pet: a pack brings pets of its own, and never changes Habbo's.";
    private const string GONE = "The pet it was is gone.";

    /// <summary>The colour tag of a palette that has none.</summary>
    private const int NO_TAG = -1;

    public override string Name => NAME;

    public override string Title => "Pets";

    /// <summary>After the bundles that make them, before everything that names a pet.</summary>
    public override int Order => 36;

    public override string InstallNode => PermissionNodes.Content.MANAGE;

    public override string ExportNode => PermissionNodes.Admin.CONTENT_VIEW;

    protected override string KeyOf(PetContentItem item) => item.Library!;

    /// <summary>The bundle that makes it.</summary>
    protected override IEnumerable<ContentUse> Uses(PetContentItem item) =>
        [ContentUse.Bundle(PackBundles.PETS, item.Library!)];

    protected override ContentLabel LabelOf(PetContentItem item) => new(item.Name);

    protected override PetContentItem Normalize(PetContentItem item)
    {
        var library = OneLine(item.Library)
            ?? throw new ArgumentException("It has no library: the bundle that draws it.");
        var names = new Dictionary<int, string>();
        var seen = new HashSet<int>();

        foreach (var breed in item.Breeds ?? [])
        {
            if (breed.Palette is not >= 0 || breed.Breed is not >= 0 || breed.Rarity is < 0)
                throw new ArgumentException(
                    $"A breed of {library} has a palette and a breed, each from 0, and a rarity of 0 or more."
                );

            if (!seen.Add(breed.Palette.Value))
                throw new ArgumentException($"{library} has the palette {breed.Palette} twice.");

            // Palettes may share a breed, and the client has one name for it.
            if (
                OneLine(breed.Name) is { } name
                && !names.TryAdd(breed.Breed.Value, name)
                && names[breed.Breed.Value] != name
            )
                throw new ArgumentException(
                    $"The breed {breed.Breed} of {library} is called {names[breed.Breed.Value]} and {name}."
                );
        }

        var speech = (item.Speech ?? [])
            .Select(x =>
                OneLine(x) is { Length: <= AdminPetEditor.SPEECH_MAX_LENGTH } line
                    ? line
                    : throw new ArgumentException(
                        $"A line {library} says is 1 to {AdminPetEditor.SPEECH_MAX_LENGTH} characters."
                    )
            )
            .ToImmutableArray();

        return new PetContentItem(
            library,
            OneLine(item.Name),
            [
                .. (item.Breeds ?? [])
                    .OrderBy(x => x.Palette)
                    .Select(x => new PetContentBreed(
                        x.Palette,
                        x.Breed,
                        names.GetValueOrDefault(x.Breed!.Value),
                        x.Rarity ?? 0,
                        x.Sellable ?? true,
                        x.Rare ?? false,
                        x.ColorTag ?? NO_TAG
                    )),
            ],
            speech
        );
    }

    /// <summary>A pet as its bundle made it, with nothing anyone said of it.</summary>
    public override bool IsBuiltIn(ContentRow row) =>
        ItemOf(row.Value) is { Name: null, Breeds: [], Speech: [] };

    public override async Task<ImmutableDictionary<string, ImmutableArray<string>>> MissingAsync(
        ImmutableArray<ContentItem> items,
        PackInstallOptions options,
        CancellationToken ct
    )
    {
        var held = (
            await editor.FindTypesAsync([.. items.Select(x => x.Key)], [], ct).ConfigureAwait(false)
        )
            .Select(x => x.Library)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return items
            .Where(x => !held.Contains(x.Key))
            .ToImmutableDictionary(
                x => x.Key,
                x => ImmutableArray.Create(ContentNames.Pet(x.Key)),
                StringComparer.Ordinal
            );
    }

    public override async Task<ImmutableArray<ContentRow>> ReadAsync(
        ContentLookup? lookup,
        CancellationToken ct
    ) =>
        [
            .. (
                await editor
                    .HeldPetsAsync(
                        lookup?.Keys,
                        lookup is null ? null : [.. lookup.TargetIds.Select(IdOf).OfType<int>()],
                        ct
                    )
                    .ConfigureAwait(false)
            ).Select(x => RowOf(Normalize(x.Item), x.Type)),
        ];

    public override async Task<ImmutableArray<ContentWritten>> WriteAsync(
        ContentBatch batch,
        CancellationToken ct
    )
    {
        var types = await editor
            .FindTypesAsync(
                [.. batch.Items.Select(x => x.Key)],
                [.. batch.Items.Select(x => IdOf(x.TargetId)).OfType<int>()],
                ct
            )
            .ConfigureAwait(false);
        var answers = ImmutableArray.CreateBuilder<ContentWritten>(batch.Items.Length);
        var given = new List<(int Type, PetContentItem Item)>();

        foreach (var write in batch.Items)
        {
            var type = write.TargetId is null
                ? types.Find(x =>
                    string.Equals(x.Library, write.Key, StringComparison.OrdinalIgnoreCase)
                )
                : types.Find(x => x.Id == IdOf(write.TargetId));

            if (
                batch.IsHotelsOwn(
                    PackBundles.SECTION,
                    PackBundles.KeyOf(PackBundles.PETS, write.Key)
                )
            )
                answers.Add(
                    ContentWritten.Refused(
                        write.Key,
                        $"The hotel has a pet bundle {write.Key} of its own. Take the pack's to have the pet."
                    )
                );
            else if (type is null)
                answers.Add(ContentWritten.Refused(write.Key, GONE));
            else if (type.HabboId is not null)
                answers.Add(ContentWritten.Refused(write.Key, HABBOS));
            else
            {
                answers.Add(ContentWritten.Done(write.Key, type.Id));
                given.Add((type.Id, ItemOf(write.Value)));
            }
        }

        if (!batch.DryRun && given.Count > 0)
            await editor.GivePetsAsync(given, batch.Actor, ct).ConfigureAwait(false);

        return answers.MoveToImmutable();
    }

    /// <summary>A text as the client's file holds it: one line, trimmed; null for none.</summary>
    private static string? OneLine(string? text) =>
        text?.Trim() is not { Length: > 0 } said ? null
        : said.AsSpan().IndexOfAny('\r', '\n') < 0 ? said
        : throw new ArgumentException($"{said} is more than one line.");
}
