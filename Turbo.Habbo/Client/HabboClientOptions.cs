namespace Turbo.Habbo.Client;

/// <summary>
/// Where <see cref="HabboClientService"/> keeps Habbo's HTML client and which it follows. Asked for
/// each time it is needed, so a setting changed while the server runs applies to the next build.
/// </summary>
public sealed record HabboClientOptions
{
    /// <summary>The folder the releases are kept under, in <see cref="HabboClientService.FOLDER"/>.</summary>
    public required string Root { get; init; }

    /// <summary><c>production</c>, <c>sandbox</c>, or <c>auto</c>: the first of those with a release.</summary>
    public string Environment { get; init; } = "auto";

    /// <summary>Releases kept, newest first, besides any an environment is on.</summary>
    public int KeepReleases { get; init; } = 5;
}
