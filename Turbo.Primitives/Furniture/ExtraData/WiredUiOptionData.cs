namespace Turbo.Primitives.Furniture.ExtraData;

/// <summary>One choice of a cutscene window as it is stored (<see cref="WiredUiData.Options"/>).</summary>
public sealed record WiredUiOptionData
{
    /// <summary>Empty for the choice's place in the list, counted from 1.</summary>
    public string OptionId { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;
}
