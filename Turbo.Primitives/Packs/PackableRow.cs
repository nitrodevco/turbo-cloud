namespace Turbo.Primitives.Packs;

/// <summary>One of the hotel's rows that a new pack can take: its key, and what staff are shown of it.</summary>
public sealed record PackableRow(string Key, ContentLabel Label);
