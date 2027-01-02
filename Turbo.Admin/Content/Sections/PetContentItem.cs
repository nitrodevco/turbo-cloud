using System.Collections.Immutable;

namespace Turbo.Admin.Content.Sections;

/// <summary>
/// A pet as a pack holds it (<c>content/pets.json</c>): the bundle that draws it, which is what
/// it is named by, what the client calls it, the palettes it has and the lines it says. Its
/// type's number is each hotel's own.
/// </summary>
internal sealed record PetContentItem(
    string? Library,
    string? Name,
    ImmutableArray<PetContentBreed>? Breeds,
    ImmutableArray<string>? Speech
);
