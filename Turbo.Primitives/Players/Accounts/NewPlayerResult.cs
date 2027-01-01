namespace Turbo.Primitives.Players.Accounts;

/// <summary>The player created, by id; or why not, in words.</summary>
public sealed record NewPlayerResult(PlayerId? Created, string? Error)
{
    /// <summary>Which part of the new player <see cref="Error"/> is about.</summary>
    public NewPlayerRefusal Refusal { get; init; }

    public static NewPlayerResult Done(PlayerId id) => new(id, null);

    public static NewPlayerResult Refused(
        string error,
        NewPlayerRefusal refusal = NewPlayerRefusal.None
    ) => new(null, error) { Refusal = refusal };
}
