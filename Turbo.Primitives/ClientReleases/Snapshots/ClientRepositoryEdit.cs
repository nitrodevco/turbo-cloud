namespace Turbo.Primitives.ClientReleases.Snapshots;

/// <summary>
/// The repository as staff enter it. <see cref="Token"/> null keeps the saved one while the address
/// stays on the same host, and empty removes it.
/// </summary>
public sealed record ClientRepositoryEdit
{
    public required string Url { get; init; }

    public string Branch { get; init; } = "";

    /// <summary>The user name sent with the token; empty for the one most hosts take.</summary>
    public string User { get; init; } = "";

    public string? Token { get; init; }
}
