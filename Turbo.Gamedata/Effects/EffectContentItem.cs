namespace Turbo.Gamedata.Effects;

/// <summary>
/// An avatar effect as a pack holds it (<c>content/effects.json</c>): the bundle that draws it,
/// which is what it is named by, what the client calls it, and how many seconds one use lasts,
/// left out for the hotel's usual length. Its number is each hotel's own.
/// </summary>
internal sealed record EffectContentItem
{
    public string? Library { get; init; }

    public string? Name { get; init; }

    public string? Description { get; init; }

    public int? Duration { get; init; }
}
