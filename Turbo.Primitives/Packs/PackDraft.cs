using System.Collections.Immutable;

namespace Turbo.Primitives.Packs;

/// <summary>
/// What a new pack will hold (<see cref="IPacks.DraftAsync"/>): the rows staff chose and, with
/// them, those of the hotel's own they name, and again what those name.
/// <see cref="Named"/> is what the rows name that stays out of the pack, since the hotel has it
/// from Habbo or as every hotel does (<see cref="ContentNames"/>, by name): the hotel that installs
/// the pack has it too, or its rows wait for it.
/// </summary>
public sealed record PackDraft(
    ImmutableArray<PackDraftSection> Sections,
    ImmutableArray<string> Named
);
