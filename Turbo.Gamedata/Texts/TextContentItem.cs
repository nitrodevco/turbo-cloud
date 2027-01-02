namespace Turbo.Gamedata.Texts;

/// <summary>One of the hotel's texts as a pack holds it: its key and its value, as the client's file writes them.</summary>
public sealed record TextContentItem
{
    public string? Key { get; init; }

    public string? Value { get; init; }
}
