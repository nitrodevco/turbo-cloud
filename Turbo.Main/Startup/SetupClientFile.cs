namespace Turbo.Main.Startup;

/// <summary>
/// What the hotel's client is built from and where it goes, as <c>Turbo.Main setup --client</c> reads
/// it (<c>docs/installation.md</c>). The panel has each of them afterwards.
/// </summary>
internal sealed record SetupClientFile
{
    /// <summary>The web address of its git repository.</summary>
    public required string Repository { get; init; }

    public required string Branch { get; init; }

    /// <summary>The folder of this server it is published to, which a web server serves.</summary>
    public required string Folder { get; init; }

    /// <summary>Whether each push to the branch is built and published by itself.</summary>
    public bool DeployOnPush { get; init; }

    /// <summary>
    /// Whether its imager is built with it, for the service that runs it here. Given the first time
    /// only: afterwards the panel turns it on and off.
    /// </summary>
    public bool Imager { get; init; }
}
