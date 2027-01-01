namespace Turbo.Primitives.ClientReleases.Enums;

/// <summary>How a build of the client reached the hotel.</summary>
public enum ClientReleaseSource
{
    /// <summary>Staff uploaded it in the panel, which takes none any more: only a release from before is.</summary>
    Upload = 0,

    /// <summary>A build sent it, with the hotel's build token.</summary>
    Build = 1,

    /// <summary>The server built it from the hotel's repository.</summary>
    Repository = 2,
}
